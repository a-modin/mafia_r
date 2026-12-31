using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent]
    public sealed partial class VehicleDamage : MonoBehaviour
    {
        [SerializeField] bool useW140Panels;
        [SerializeField] bool preservePanelCreases;
        public float dentRadius=1.55f;
        public float maximumDent=0.30f;
        public float detachSpeed=9f;
        [Min(1f)] public float wheelBreakSpeed = 12f;
        [Range(0f, 1f)] public float wheelBreakChance = .65f;
        public Material brokenLampMaterial;
        [SerializeField] bool separateHeadlightGlass, separateRearGlass;
        bool rearEngine, cruiser, zj, audi80;
        // A one-piece shell has no separate fender mesh to support the reflectors.
        bool BodyMountedHeadlights => rearEngine || cruiser || zj || audi80;
        VehicleVisuals wheelViews;
        VehicleSnowCover snowCover;
        [System.Serializable]
        sealed class WheelMount
        {
            public WheelCollider wheel;
            public Transform visual;
            public Vector3 rest;
            public GameObject loose;
        }
        List<WheelMount> mounts = new();
        [System.Serializable]
        class Lamp
        {
            public Renderer lens;
            public Material intact;
            public bool initiallyVisible, broken;
            [SerializeReference] public Panel support;
            public int mountVertex;
            public Light beam;
            public Vector3 lensRest, beamRest;
            public int horizontalMount, verticalMount;
            public Quaternion lensRotation, beamRotation;
            public bool beamEnabled;
        }
        List<Lamp> lamps=new List<Lamp>();
        [System.Serializable] struct BlastHousing { public Renderer housing; public bool visible; }
        List<BlastHousing> blastHousings = new();
        [System.Serializable]
        class Indicator { public Renderer lens; public Light light; public bool lensEnabled,lightEnabled,broken; }
        List<Indicator> indicators=new List<Indicator>();
        public bool IsLampBroken(Renderer lens) { foreach(var lamp in lamps) if(lamp.lens==lens) return lamp.broken; return false; }
        // Only immutable imported sources qualify. Each car still has its own
        // runtime mesh, editable vertex array and (possibly torn) topology.
        static readonly Dictionary<(Mesh, bool), (Vector3[] points, Vector3[] normals)> restGeometry = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearRestGeometry() => restGeometry.Clear();

        static (Vector3[] points, Vector3[] normals) RestGeometry(Mesh source, Mesh instance, bool preserve)
        {
            bool reuse = Application.isPlaying && VehicleLod.IsCatalogMesh(source);
            if (reuse && restGeometry.TryGetValue((source, preserve), out var cached)) return cached;
            var points = instance.vertices;
            var normals = preserve ? instance.normals : new Vector3[points.Length];
            if (!preserve) VehicleMeshNormals.Calculate(points, instance, normals);
            if (reuse) restGeometry.Add((source, preserve), (points, normals));
            return (points, normals);
        }

        internal enum PanelPart { None, Hood, Fender, Grille, Body, Trunk, RearLamp, TrunkLiner }
        [System.Serializable]
        class Panel
        {
            public bool preserveCreases, deformed, normalsPending;
            public PanelPart part;
            public MeshFilter filter;
            public Mesh mesh,original;
            public Vector3[] rest,vertices,restNormals;
            public Transform fitting;
            public Vector3 fittingRest;
            public int fittingMount;
            [SerializeReference] public GuardMount guard;

            public void BindFitting(Transform view, Vector3 bolt)
            {
                fitting = view;
                fittingRest = view.localPosition;
                fittingMount = ClosestVertex(this, bolt);
            }
        }
        [System.Serializable]
        class Part { public Transform view, parent; [SerializeReference] public Panel support; public int mountVertex; public bool small; public Vector3 position,scale; public Quaternion rotation; public bool detached; }
        // Preserve shared panel identities and nullable lid bindings across an Editor hot reload.
        // The private runtime state is excluded from prefab cloning and scene saves.
        [System.Serializable]
        sealed class PanelState
        {
            public bool prepared;
            [SerializeReference] public List<Panel> panels = new();
            [SerializeReference] public Panel frontSupport, hoodPanel, bayRear, bayFront;
            [SerializeReference] public DamagedLid damagedHood, damagedTrunk;
        }
        PanelState panelState = new();
        bool hasPendingNormals;
        List<Part> parts=new List<Part>();
        int leftHingeVertex, rightHingeVertex;
        int antennaVertex = -1;
        void FixedUpdate()
        {
            if (!WorldAtmosphere.PhysicsOff) panelState.damagedHood?.ApplyAirflow();
        }
        Vector3 hoodVentPosition;
        int bayRearVertex, bayFrontVertex;
        internal float EngineHalfLength { get; private set; } = .35f;
        // A torn hood can still rest inside the chassis collider until it slides off.
        internal BoxCollider PhysicalHood => panelState.damagedHood?.Shape;
        internal bool IsEngineHull(Collider col) => col.transform == transform || (rearEngine ? panelState.damagedTrunk : panelState.damagedHood)?.Shape == col;
        enum EngineStage { Clear, Wisp, Smoking, BlackSmoke, IgnitionPending, Burning }
        EngineStage engineStage;
        internal float FireExplosionTime { get; private set; } = float.PositiveInfinity;
        internal bool HasExploded { get; private set; }
        readonly VehicleChainReaction chainReaction = new();

        FireVolume engineFlames;
        float previewFireLevel;

        internal void SetPreviewFireLevel(float percent)
        {
            if (percent <= 0f && previewFireLevel > 0f && engineStage != EngineStage.Burning)
                foreach (var window in glass) window.heat = 0f;
            previewFireLevel = percent;
            TrackFireLevel();
        }

        internal float BurningPercent
        {
            get
            {
                if (engineFlames && engineFlames.isActiveAndEnabled)
                    return Mathf.Max(previewFireLevel, engineFlames.BurningPercent);
                if (engineStage == EngineStage.Burning && !HasExploded)
                    return Mathf.Max(previewFireLevel, engineFlames ? 0f : VehicleFireSource.EngineLevel(Time.time - ignitionTime));
                return previewFireLevel;
            }
        }

        void TrackFireLevel()
        {
            float percent = BurningPercent;
            if (percent < 35f) FireExplosionTime = float.PositiveInfinity;
            else if (!HasExploded && float.IsPositiveInfinity(FireExplosionTime))
                FireExplosionTime = Time.time + Random.Range(4f, 8f);
        }

        const float SpreadThreshold = 70f;
        const float SpreadGap = 1.5f;
        const float SpreadExposureSeconds = 3f;
        static readonly HashSet<VehicleDamage> spreadingFires = new();
        BoxCollider chassis;
        float heatExposure;
        bool heatingCrates;
        internal BoxCollider FireBounds => chassis;

        void HeatCrates(bool active)
        {
            if (heatingCrates == active) return;
            heatingCrates = active;
            CrateFire.Source(this, active);
        }

        void OnDisable()
        {
            FlushPanelNormals();
            HeatCrates(false);
            spreadingFires.Remove(this);
            heatExposure = 0f;
            chainReaction.Clear();
        }

        void UpdateNearbyFire()
        {
            float percent = BurningPercent;
            HeatCrates(percent > 0 && chassis && chassis.enabled);
            if (percent >= SpreadThreshold) spreadingFires.Add(this);
            else spreadingFires.Remove(this);

            if (HasExploded || percent > 0f || engineStage == EngineStage.IgnitionPending ||
                engineStage == EngineStage.Burning || !chassis || !chassis.enabled)
            {
                heatExposure = 0f;
                return;
            }

            foreach (var source in spreadingFires)
            {
                if (!source.chassis || !source.chassis.enabled || source.gameObject.scene != gameObject.scene ||
                    source.BurningPercent < SpreadThreshold) continue;
                var from = source.chassis.ClosestPoint(chassis.bounds.center);
                var to = chassis.ClosestPoint(from);
                from = source.chassis.ClosestPoint(to);
                if ((to - from).sqrMagnitude > SpreadGap * SpreadGap) continue;

                heatExposure += Time.deltaTime;
                if (heatExposure >= SpreadExposureSeconds)
                {
                    heatExposure = 0f;
                    UpdateEngineDamage(IgnitionDamage);
                }
                return;
            }
            heatExposure = 0f;
        }

        VehicleGrime burningFinish;
        float ignitionTime;
        const float IgnitionDamage = .75f;
        const float SmokeBeforeFlames = 2f;
        float engineDamage, smokeElapsed;
        ParticleSystem hoodSmoke;
        ParticleSystem.Particle[] hoodParticles;
        Material smokeMaterial;
        Material ownedBrokenLampMaterial;
        public int BrokenGlassCount { get { int count=0; foreach(var pane in glass) if(pane.broken) count++; return count; } }
        public bool IsGlassBroken(Renderer pane) { foreach(var g in glass) if(g.pane==pane) return g.broken; return false; }
        Rigidbody body;
        internal Mesh PanelSource(MeshFilter filter, out bool deformed)
        {
            foreach (var panel in panelState.panels)
                if (panel.filter == filter)
                {
                    deformed = panel.deformed;
                    return panel.original;
                }
            deformed = false;
            return filter.sharedMesh;
        }

        void Start() => Prepare();
        internal void Prepare()
        {
            if(panelState.prepared) return;
            panelState.prepared=true; body=GetComponent<Rigidbody>();
            chassis = GetComponent<BoxCollider>();
            wheelViews = GetComponent<VehicleVisuals>();
            snowCover = GetComponent<VehicleSnowCover>();
            if (wheelViews && wheelViews.wheels != null && wheelViews.visuals != null)
                for (int i = 0; i < Mathf.Min(wheelViews.wheels.Length, wheelViews.visuals.Length); i++)
                {
                    var wheel = wheelViews.wheels[i];
                    var visual = wheelViews.visuals[i];
                    if (wheel && wheel.enabled && visual && visual.gameObject.activeSelf)
                        mounts.Add(new WheelMount { wheel = wheel, visual = visual, rest = wheel.transform.localPosition });
                }
            bool vazFront = transform.Find("VAZ2107 Visual/Fender_FL");
            var e34 = transform.Find("BMW_E34");
            isE34 = e34;
            rearEngine = TryGetComponent<VehicleInteractions>(out var layout) && layout.rearEngine;
            cruiser = transform.Find("LC80");
            zj = transform.Find("ZJ");
            audi80 = transform.Find("Audi80");
            bool panelCrush = vazFront || useW140Panels;
            bool separateHousings = transform.Find("GAZ3102") || transform.Find("UAZ31512");
            using var filterPool = UnityEngine.Pool.ListPool<MeshFilter>.Get(out var filters);
            GetComponentsInChildren(false, filters);
            foreach(var filter in filters)
            {
                string name=filter.name;
                if (name is "Front registration" or "Rear registration")
                    RegisterPlate(filter, name == "Front registration");
                bool doorTrim = filter.transform.parent && filter.transform.parent.name.StartsWith("Door_") &&
                    (name is "Frames" or "Fittings" || name.StartsWith("Moulding_") || name.StartsWith("Trim_") ||
                    name.StartsWith("DoorCard_") || name.StartsWith("Window_Trim_") || name.StartsWith("Chrome_") ||
                    name.StartsWith("Seal_") || name.StartsWith("DoorInsert_") || name.StartsWith("DoorArmrest_") ||
                    name.StartsWith("DoorLatch_"));
                var partType = name switch
                {
                    // Doors use local dents even when opened across the end-crush area.
                    _ when doorTrim => PanelPart.None,
                    "Hood" => PanelPart.Hood,
                    "Hood_Inner" or "Fittings" when filter.transform.parent.name == "Hood" => PanelPart.Hood,
                    "Hatch_Inner" or "Trunk_LidLiner" or "Trunk_RecessReturn" or "Fittings" or "Frames"
                        when filter.transform.parent.name == "Trunk" => PanelPart.Trunk,
                    // Use the same crush field for the housings, lenses and body trim.
                    // E34 modules and shell-mounted lamps have their own rigid bindings.
                    "Headlight" when separateHousings => PanelPart.Body,
                    "Light_Panel_Front" or "Trunk_Lock" or "Wheel_Spare" or "Undercarriage" or
                        "Indicator Front L" or "Indicator Front R" or "Indicator Rear L" or "Indicator Rear R" or
                        "Fittings" or "Frames" or "SideMarkerBase_L" or "SideMarkerBase_R" or
                        "FrontSideLight_L" or "FrontSideLight_R" or "LampBack_L" or "LampBack_R" or
                        "Optics_L" or "Optics_R" or "MirrorGlass_L" or "MirrorGlass_R" or
                        "Running_L" or "Running_R" or "Parking_Light_L" or "Parking_Light_R" or
                        "HeadlightHousing_L" or "HeadlightHousing_R" or "IndicatorHousing_L" or "IndicatorHousing_R" or
                        "RepeaterHousing_L" or "RepeaterHousing_R" => PanelPart.Body,
                    _ when name.StartsWith("Moulding_") || name.StartsWith("Trim_") ||
                        name.StartsWith("Rocker_") || name.StartsWith("Mudflap_") || name.StartsWith("Sill_") => PanelPart.Body,
                    "FogShell_L" or "FogShell_R" or "Fog_L" or "Fog_R" when zj => PanelPart.Body,
                    "TrunkLamp_L" or "TrunkLamp_R" when audi80 => PanelPart.RearLamp,
                    "StopStrip" when zj => PanelPart.Trunk,
                    "Hood_Fittings" when BodyMountedHeadlights => PanelPart.Hood,
                    "Trunk_Fittings" when BodyMountedHeadlights => PanelPart.Trunk,
                    "Luggage" or "FrontIndicatorShell_L" or "FrontIndicatorShell_R" or
                        "RepeaterShell_L" or "RepeaterShell_R" when BodyMountedHeadlights => PanelPart.Body,
                    "Tailgate" or "Tailgate_Fittings" when cruiser => PanelPart.Body,
                    "TailLight_L" or "TailLight_R" when BodyMountedHeadlights => PanelPart.RearLamp,
                    "Fender_FL" or "Fender_FR" => PanelPart.Fender,
                    "Grille" => PanelPart.Grille,
                    "Kidney_L" or "Kidney_R" or "Grille_L" or "Grille_R" or "Grille_Carrier" when e34 => PanelPart.Grille,
                    "Intake_Lower" or "Lamp_Panel_Front" when e34 => PanelPart.Body,
                    "Trunk_Inner" when e34 => PanelPart.TrunkLiner,
                    "Badge_Trunk" when e34 => PanelPart.Trunk,
                    "Tail_Filler_L" or "Tail_Filler_R" or "Exhaust_Inner" or "Exhaust_Outer" when e34 => PanelPart.Body,
                    _ when e34 && IsE34RearOptic(name) => PanelPart.RearLamp,
                    "PositionLamp_L" or "PositionLamp_R" when e34 => PanelPart.None,
                    "VAZ2107 Bay Liner" when vazFront => PanelPart.Body,
                    "FenderFront_L" or "FenderFront_R" when useW140Panels => PanelPart.Fender,
                    "Bumper_Front" or "Bumper_Rear" or "Light_Panel_Rear" or "EngineBay" or "BayAccessories" or
                        "Underbody" or "Exhaust_Tips" or "PositionLamp_L" or "PositionLamp_R" or
                        "SideMarker_L" or "SideMarker_R" when useW140Panels => PanelPart.Body,
                    "TailLamp_L" or "TailLamp_R" or "Tail light" or "Reverse light" or
                        "LensDivider_L" or "LensDivider_R" or "RearIndicator_L" or "RearIndicator_R" or
                        "RearReflector_L" or "RearReflector_R" when useW140Panels => PanelPart.RearLamp,
                    "FenderFront_L" or "FenderFront_R" or "SideMarker_L" or "SideMarker_R" or
                        "PositionLamp_L" or "PositionLamp_R" or "RearIndicator_L" or "RearIndicator_R" or
                        "LensDivider_L" or "LensDivider_R" or "RearReflector_L" or "RearReflector_R" or
                        "TailLamp_L" or "TailLamp_R" when !useW140Panels => PanelPart.Body,
                    _ when useW140Panels && name.StartsWith("Boot_") => PanelPart.Body,
                    "Trunk" when panelCrush => PanelPart.Trunk,
                    "TailLight_L" or "TailLight_R" when vazFront => PanelPart.RearLamp,
                    _ when vazFront && IsRearLampChild(filter.transform) => PanelPart.RearLamp,
                    "Body" when panelCrush => PanelPart.Body,
                    _ => PanelPart.None
                };
                if(doorTrim||partType!=PanelPart.None||name=="Trim_Fixed"||name=="Body_Inner"||name.EndsWith("_Fittings")||(name=="Headlight" && !panelCrush)||name=="Tail light"||name=="Reverse light"||name=="Body"||name=="Cabin"||name=="Roof"||name=="Hood"||name=="Trunk"||name=="Lower cladding"||name.StartsWith("Door_")||name.StartsWith("Bumper_")||name.Contains("bumper"))
                {
                    if(!filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                    if (name == "Hood")
                    {
                        var shell = filter.sharedMesh.bounds;
                        // On the VAZ the second submesh contains the two banks of cowl vents.
                        var vent = vazFront && filter.sharedMesh.subMeshCount == 2
                            ? filter.sharedMesh.GetSubMesh(1).bounds.center
                            : shell.center + new Vector3(0f, shell.extents.y, -.65f * shell.extents.z);
                        // The E34 hinges at the grille. Its local +Y points towards the cowl.
                        var hinge = transform.InverseTransformPoint(filter.transform.position);
                        if (useW140Panels && hinge.z > 1.8f)
                            vent = shell.center + new Vector3(0, shell.extents.y - .12f, shell.extents.z);
                        hoodVentPosition = useW140Panels && hinge.z <= 1.8f
                            ? hinge + Vector3.forward * .12f
                            : transform.InverseTransformPoint(filter.transform.TransformPoint(vent));
                    }
                    // Legacy primitive cars need subdivided cubes; imported panels keep their authored topology.
                    var source = filter.sharedMesh;
                    var mesh = source.name == "Cube" ? PanelMesh() : Instantiate(source);
                    mesh.name = source.name + " · damaged instance";
                    var (rest, normals) = RestGeometry(source, mesh, preservePanelCreases);
                    if (!preservePanelCreases) mesh.normals = normals;
                    panelState.panels.Add(new Panel { preserveCreases = preservePanelCreases, part = partType,
                        filter = filter, mesh = mesh, original = source, rest = rest,
                        vertices = (Vector3[])rest.Clone(), restNormals = normals });
                    filter.sharedMesh=mesh;
                }
                bool small = name is "Mirror_L" or "Mirror_R" or "Mirror";
                if (filter.sharedMesh && (name.StartsWith("Handle_") || name.StartsWith("Mirror_Base_") || small))
                {
                    var socket = small ? filter.transform.parent.Find("Mirror_Base_" + name[^1]) : null;
                    var anchor = socket ? socket : filter.transform;
                    var centre = anchor.TransformPoint(anchor.GetComponent<MeshFilter>().sharedMesh.bounds.center);
                    mountsOnDoors.Add(new DoorMount { view = filter.transform, position = filter.transform.localPosition,
                        rotation = filter.transform.localRotation, point = centre });
                }
                if (small || name is "Front bumper" or "Rear bumper")
                    parts.Add(new Part { view = filter.transform, parent = filter.transform.parent,
                        position = filter.transform.localPosition, rotation = filter.transform.localRotation,
                        scale = filter.transform.localScale, small = small });
            }
            var grille = panelState.panels.Find(p => p.part == PanelPart.Grille);
            if (grille != null)
            {
                var badge = grille.filter.transform.parent.Find("Badge_Front");
                if (badge && badge.TryGetComponent<MeshFilter>(out var emblem) && emblem.sharedMesh)
                {
                    grille.BindFitting(badge, badge.TransformPoint(emblem.sharedMesh.bounds.center));
                }
            }
            BindDoorMounts();
            panelState.frontSupport = panelState.panels.Find(p => p.part == PanelPart.Body && p.filter.name == "Body");
            panelState.hoodPanel = panelState.panels.Find(p => p.filter.name == "Hood");
            if (panelState.frontSupport != null && panelState.hoodPanel != null)
            {
                var pivot = panelState.hoodPanel.filter.transform;
                float spacing = panelState.hoodPanel.original.bounds.extents.x * .64f;
                leftHingeVertex = ClosestVertex(panelState.frontSupport, pivot.TransformPoint(Vector3.left * spacing));
                rightHingeVertex = ClosestVertex(panelState.frontSupport, pivot.TransformPoint(Vector3.right * spacing));
            }
            if (panelState.hoodPanel != null)
            {
                panelState.bayRear = panelState.panels.Find(p => p.filter.name == "Body");
                panelState.bayFront = panelState.panels.Find(p => p.filter.name == (e34 ? "Grille_Carrier" : "Grille")) ?? panelState.bayRear;
                if (panelState.bayRear != null && panelState.bayFront != null)
                {
                    bayRearVertex = ClosestVertex(panelState.bayRear, transform.TransformPoint(hoodVentPosition));
                    float frontZ = hoodVentPosition.z;
                    var hoodToCar = transform.worldToLocalMatrix * panelState.hoodPanel.filter.transform.localToWorldMatrix;
                    foreach (var vertex in panelState.hoodPanel.rest)
                        frontZ = Mathf.Max(frontZ, hoodToCar.MultiplyPoint3x4(vertex).z);
                    bayFrontVertex = ClosestVertex(panelState.bayFront, transform.TransformPoint(0f, hoodVentPosition.y, frontZ));
                }
            }
            if (rearEngine && panelState.bayRear != null)
            {
                // Both supports belong to the fixed rear apron, never to the front grille.
                hoodVentPosition = new Vector3(-.26f, .9f, -1.77f);
                panelState.bayFront = panelState.bayRear;
                bayRearVertex = ClosestVertex(panelState.bayRear, transform.TransformPoint(0, .8f, -1.92f));
                bayFrontVertex = ClosestVertex(panelState.bayRear, transform.TransformPoint(0, .87f, -1.2f));
            }
            PrepareLampsAndGlass();
            var controls=GetComponent<VehicleInteractions>();
            if(controls)
                for(int i=0;i<controls.indicatorLenses.Length;i++)
                {
                    var lens=controls.indicatorLenses[i];
                    var light=i<controls.indicatorLights.Length?controls.indicatorLights[i]:null;
                    if(lens) indicators.Add(new Indicator { lens=lens,light=light,lensEnabled=lens.enabled,lightEnabled=light&&light.enabled });
                }
            if (e34) PrepareE34Front(e34);
            BindPanelEffects();
            if(!brokenLampMaterial)
            {
                ownedBrokenLampMaterial=new Material(Shader.Find("Standard"));
                ownedBrokenLampMaterial.color=new Color(.07f,.085f,.09f); ownedBrokenLampMaterial.SetFloat("_Glossiness",.15f);
                brokenLampMaterial=ownedBrokenLampMaterial;
            }
        }

        void PrepareLampsAndGlass()
        {
            using var lightPool = UnityEngine.Pool.ListPool<Light>.Get(out var lights);
            using var rendererPool = UnityEngine.Pool.ListPool<Renderer>.Get(out var renderers);
            GetComponentsInChildren(true, lights);
            GetComponentsInChildren(true, renderers);
            foreach (var lens in renderers)
            {
                string part = lens.name;
                if (part.StartsWith("Glass_", System.StringComparison.Ordinal))
                {
                    var state = new Glass { pane = lens, enabled = lens.enabled };
                    glass.Add(state);
                    if (part == "Glass_Windshield") windshield = state;
                    continue;
                }
                bool runningLamp = useW140Panels && (part is "TailLamp_L" or "TailLamp_R");
                if (!runningLamp && !(zj && part is "Fog_L" or "Fog_R" or "StopStrip") && part != "Headlight" && part != "Tail light" && part != "Reverse light") continue;
                var lamp = new Lamp { lens = lens, intact = lens.sharedMaterial, initiallyVisible = lens.enabled };
                lamps.Add(lamp);
                if (IsRearLampChild(lens.transform))
                {
                    lamp.lensRest = lens.transform.localPosition;
                    lamp.support = panelState.panels.Find(p => p.part == PanelPart.RearLamp &&
                        p.filter.transform == lens.transform.parent);
                    if (lamp.support != null) lamp.mountVertex = ClosestVertex(lamp.support, lens.transform.position);
                    continue;
                }
                if (part != "Headlight") continue;
                var position = lens.transform.position;
                bool left = transform.InverseTransformPoint(position).x < 0f;
                string fender = useW140Panels ? (left ? "FenderFront_L" : "FenderFront_R")
                    : (left ? "Fender_FL" : "Fender_FR");
                lamp.support = panelState.panels.Find(p => p.part == PanelPart.Fender && p.filter.name == fender);
                if (BodyMountedHeadlights) lamp.support = panelState.frontSupport;
                if (lamp.support != null)
                {
                    lamp.mountVertex = ClosestVertex(lamp.support, position);
                    lamp.lensRest = lens.transform.localPosition;
                    if (BodyMountedHeadlights)
                    {
                        lamp.horizontalMount = ClosestVertex(lamp.support, position + transform.right * (left ? .13f : -.13f));
                        lamp.verticalMount = ClosestVertex(lamp.support, position - transform.up * .13f);
                        lamp.lensRotation = lens.transform.localRotation;
                    }
                }
                float nearest = float.PositiveInfinity;
                foreach (var light in lights)
                {
                    if (light.name != "Headlight beam") continue;
                    float distance = (light.transform.position - position).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    lamp.beam = light;
                }
                if (lamp.beam)
                {
                    lamp.beamRest = lamp.beam.transform.localPosition;
                    lamp.beamRotation = lamp.beam.transform.localRotation;
                }
            }
        }

        // The range has no WorldAtmosphere. Use the same beam/lens pairs as collision damage.
        internal void ApplyArenaHeadlights(bool on, MaterialPropertyBlock emission)
        {
            foreach (var lamp in lamps)
            {
                if (!lamp.beam || !lamp.lens) continue;
                bool intact = !lamp.broken && lamp.lens.enabled;
                lamp.beam.intensity = on && intact ? 1.25f : 0f;
                lamp.beam.color = WorldAtmosphere.HalogenColour;
                if (intact) WorldAtmosphere.SetLensGlow(lamp.lens, WorldAtmosphere.HalogenColour * (on ? .9f : 0f), emission);
            }
            emission.Clear();
        }

        static bool IsRearLampChild(Transform view) => view.parent && (view.parent.name is "TailLight_L" or "TailLight_R");

        static int ClosestVertex(Panel panel, Vector3 worldPoint)
        {
            var point = panel.filter.transform.InverseTransformPoint(worldPoint);
            float best = float.PositiveInfinity;
            int nearest = 0;
            for (int i = 0; i < panel.rest.Length; i++)
            {
                float distance = (panel.rest[i] - point).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            return nearest;
        }

        static float MountDisplacement(Panel panel, int vertex) =>
            panel.filter.transform.TransformVector(panel.vertices[vertex] - panel.rest[vertex]).magnitude;

#if ENABLE_MONO && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
        static bool impactCodeReady;

        // Mono compiles a method the first time it is called. Request native
        // entry points during loading without creating a fake crash or debris.
        internal static void PrepareImpactCode()
        {
            if (impactCodeReady) return;
            impactCodeReady = true;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
            void PrepareType(System.Type type)
            {
                if (type.ContainsGenericParameters || type.IsEnum || typeof(System.Delegate).IsAssignableFrom(type)) return;
                foreach (var method in type.GetMethods(flags))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters) continue;
                    method.MethodHandle.GetFunctionPointer();
                }
                foreach (var nested in type.GetNestedTypes(flags)) PrepareType(nested);
            }
            try
            {
                PrepareType(typeof(VehicleDamage));
                PrepareType(typeof(VehicleMeshNormals));
                PrepareType(typeof(VehicleAudio));
                PrepareType(typeof(PaneFracture));
                PrepareType(typeof(DamagedLid));
                PrepareType(typeof(GlassDebris));
                PrepareType(typeof(VehicleSnowCover));
                // First activation of a streamed coach also runs its bellows,
                // wipers and articulated suspension before the first frame.
                PrepareType(typeof(BusBellows));
                PrepareType(typeof(ArticulatedBus));
                PrepareType(typeof(IkarusWipers));
                PrepareType(typeof(IkarusEquipment));
            }
            catch (System.Exception e)
            {
                // Optional warmup must never prevent loading a city.
                Debug.LogWarning("Impact code warmup skipped: " + e.Message);
            }
        }
#endif

        // Physics callbacks precede streaming and cache uploads. Leave the
        // next frame available even during a sustained pile-up.
        static int impactFrame = -2;
        internal static bool ImpactThisFrame => impactFrame == Time.frameCount;

        public float LastCollisionSpeed { get; private set; }
        public float LastCollisionImpulse { get; private set; }
        void OnCollisionEnter(Collision collision)
        {
#if UNITY_EDITOR
            using var measureCollision = DriveMainTrace.Measure(MainPart.VehicleCollision);
#elif UNITY_STANDALONE_WIN
            using var measureCollision = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.VehicleCollision);
#endif
            if(collision.contactCount==0) return;
            Prepare();
            var contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            var soundContact = contact;
            float soundSpeed = Mathf.Abs(contact.normal.y) <= VehicleAudio.GroundNormalLimit ? speed : 0f;
            for (int i = 1; i < collision.contactCount; i++)
            {
                var candidate = collision.GetContact(i);
                float closing = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, candidate.normal));
                if (Mathf.Abs(candidate.normal.y) <= VehicleAudio.GroundNormalLimit && closing > soundSpeed)
                {
                    soundContact = candidate;
                    soundSpeed = closing;
                }
                if (closing <= speed) continue;
                contact = candidate;
                speed = closing;
            }
            // A light cone should yield without crushing a much heavier car.
            var obstacle = collision.rigidbody;
            float massFactor = obstacle && !obstacle.isKinematic && body
                ? Mathf.Sqrt(Mathf.Min(1f, obstacle.mass / body.mass))
                : 1f;
            speed *= massFactor;
            LastCollisionSpeed=speed; LastCollisionImpulse=collision.impulse.magnitude;
            if (speed >= 2.5f && Time.frameCount - impactFrame > 1) impactFrame = Time.frameCount;
            if (TryGetComponent<VehicleAudio>(out var audio))
                audio.PlayCollision(soundSpeed * massFactor, soundContact.point, soundContact.normal, soundContact.otherCollider);
            if (TryGetComponent<VehicleController>(out var controller))
            {
                // In a two-car impact the closing speed is shared. Limit the stall
                // check to this chassis's normal velocity change, retaining the
                // original severity for dents, pitch, grip recovery and sound.
                float change = speed;
                if (body && obstacle && !obstacle.isKinematic && obstacle.TryGetComponent<VehicleController>(out _))
                    change = Mathf.Abs(Vector3.Dot(collision.impulse, contact.normal)) / body.mass;
                controller.ReactToImpact(speed, contact.point, contact.normal, change);
            }
            ApplyBodyImpact(contact.point, contact.normal, speed, contact.otherCollider,
                deferNormals: Application.isPlaying && isActiveAndEnabled);
            // A flat barrier can contact both front corners in the same physics step.
            // Use the strongest local contact once per wheel, independent of contact order.
            foreach (var mount in mounts)
            {
                if (!mount.wheel.enabled) continue;
                float peak = 0f, cornerSpeed = 0f;
                Vector3 normal = Vector3.zero;
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var hit = collision.GetContact(i);
                    float closing = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, hit.normal)) * massFactor;
                    float local = WheelLoad(mount, hit.point, hit.normal, closing, out float corner);
                    cornerSpeed = Mathf.Max(cornerSpeed, corner);
                    if (local > peak) { peak = local; normal = hit.normal; }
                }
                DamageWheel(mount, normal, peak, cornerSpeed);
            }
        }
        public void ApplyImpact(Vector3 point,Vector3 direction,float speed)
        {
            if (speed < 2.5f) return;
            Prepare();
            ApplyBodyImpact(point, direction, speed);
            direction.Normalize();
            foreach (var mount in mounts)
            {
                if (!mount.wheel.enabled) continue;
                float load = WheelLoad(mount, point, direction, speed, out float cornerSpeed);
                DamageWheel(mount, direction, load, cornerSpeed);
            }
        }

        float WheelLoad(WheelMount mount, Vector3 point, Vector3 normal, float speed, out float cornerSpeed)
        {
            var wheel = mount.wheel;
            float gap = Mathf.Max(0f, Vector3.Distance(mount.visual.position, point) - wheel.radius);
            float horizontal = Vector3.ProjectOnPlane(normal, transform.up).magnitude;
            // A front fender transmits a hard hit even above and ahead of the tire.
            var hub = transform.InverseTransformPoint(mount.visual.position);
            cornerSpeed = FrontCornerSpeed(hub, transform.InverseTransformPoint(point), speed * horizontal);
            return Mathf.Max(cornerSpeed, speed * horizontal * Mathf.Clamp01(1f - gap / .85f));
        }

        internal static float FrontCornerSpeed(Vector3 hub, Vector3 hit, float speed)
        {
            var offset = hit - hub;
            if (hub.z <= 0f || hit.x * hub.x <= 0f || offset.z < -.3f || offset.z > 1.1f ||
                offset.y < -.35f || offset.y > .85f) return 0f;
            float alignment = Mathf.InverseLerp(.52f, .22f, Mathf.Abs(offset.x));
            return speed * alignment * Mathf.InverseLerp(12f, 17f, speed);
        }

        internal float WheelReleaseChance(float load, float cornerSpeed)
        {
            float direct = wheelBreakChance * Mathf.InverseLerp(wheelBreakSpeed, wheelBreakSpeed + 10f, load);
            float corner = Mathf.Min(1f, wheelBreakChance * 1.4f) *
                Mathf.InverseLerp(wheelBreakSpeed, wheelBreakSpeed + 8f, cornerSpeed);
            return Mathf.Max(direct, corner);
        }

        const float BlastRadius = 8f;
        ExplosionShockwave shockwave;

        void TriggerNearbyChainReactions()
        {
            if (!chassis || !chassis.enabled) return;
            // Capture the hull gap before the blast launches or deforms either car.
            foreach (var neighbour in FindObjectsByType<VehicleDamage>(FindObjectsSortMode.None))
            {
                if (neighbour == this || !neighbour.isActiveAndEnabled || neighbour.HasExploded ||
                    neighbour.chainReaction.Pending || neighbour.gameObject.scene != gameObject.scene) continue;
                var other = neighbour.chassis ? neighbour.chassis : neighbour.GetComponent<BoxCollider>();
                if (!other || !other.enabled) continue;
                var from = chassis.ClosestPoint(other.bounds.center);
                var to = other.ClosestPoint(from);
                from = chassis.ClosestPoint(to);
                float gap = Vector3.Distance(from, to);
                if (gap > VehicleChainReaction.MaxGap) continue;
                neighbour.chainReaction.TrySchedule(gap, Random.value, Time.time, Random.value);
            }
        }

        internal static Vector3 BlastKick(Vector3 centre, Vector3 point, float speed)
        {
            Vector3 offset = point - centre;
            float strength = Mathf.Clamp01(1f - offset.magnitude / BlastRadius);
            Vector3 outward = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            return (outward + Vector3.up * .25f) * (speed * strength);
        }

        void PushNearbyObjects(Vector3 centre)
        {
            var pushed = new HashSet<Rigidbody>();
            var walkers = new HashSet<WalkingPlayer>();
            var input = FindFirstObjectByType<VehicleInput>();
            var hero = input ? input.walker : null;
            foreach (var hit in Physics.OverlapSphere(centre, BlastRadius, ~0, QueryTriggerInteraction.Ignore))
            {
                var walker = hit.GetComponentInParent<WalkingPlayer>();
                // Temporarily keep the hero (including an existing ragdoll) out of the blast wave.
                if (hero && walker == hero) continue;
                if (walker && !walker.IsFallen && walkers.Add(walker) && !walker.transform.IsChildOf(transform))
                    walker.ApplyBlast(BlastKick(centre, walker.transform.position, 6f));
                var target = hit.attachedRigidbody;
                if (!target || target == body || target.transform.IsChildOf(transform) || pushed.Contains(target)) continue;
                PushBody(target, centre, pushed);
            }
            // A wreck can have lost its original chassis collider. Its body still receives the wave.
            foreach (var car in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
                if (car && car.body && !pushed.Contains(car.body) && car.body != body &&
                    (car.transform.position - centre).sqrMagnitude < BlastRadius * BlastRadius)
                    PushBody(car.body, centre, pushed);
            foreach (var debris in FindObjectsByType<GlassDebris>(FindObjectsSortMode.None))
                debris.PushFromBlast(centre);
        }

        static void PushBody(Rigidbody target, Vector3 centre, HashSet<Rigidbody> pushed)
        {
            if (!pushed.Add(target)) return;
            bool vehicle = target.TryGetComponent<VehicleController>(out _);
            float speed = vehicle ? 6.4f : Mathf.Lerp(5f, 3f, Mathf.Clamp01(target.mass / 1000f));
            Vector3 kick = BlastKick(centre, target.worldCenterOfMass, speed);
            if (kick == Vector3.zero) return;
            if (target.isKinematic)
            {
                if (!vehicle) return;
                target.isKinematic = false;
            }
            if (vehicle)
            {
                kick.y *= 1.3f;
                target.GetComponent<VehicleController>().ReceiveBlastWave();
            }
            target.WakeUp();
            target.AddForce(kick, ForceMode.VelocityChange);
        }

        internal void Explode(int doorIndex)
        {
            if (HasExploded) return;
            GetComponent<VehicleLod>()?.SetBodyDamaged(true);
            HasExploded = true;
            chainReaction.Clear();
            if (TryGetComponent<VehicleInteractions>(out var doorControls)) doorControls.StopDoorSounds();
            FireExplosionTime = float.PositiveInfinity;
            engineStage = EngineStage.Clear;
            if (hoodSmoke)
            {
                hoodSmoke.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                if (engineFlames) engineFlames.FadeIntoBlast();
                StartCoroutine(FinishEngineFire(hoodSmoke));
            }
            burningFinish = GetComponent<VehicleGrime>();
            if (burningFinish) burningFinish.SootPercent = 100;
            Prepare();
            var controls = GetComponent<VehicleInteractions>();
            body.isKinematic = false;
            body.WakeUp();
            float side = doorIndex % 2 == 0 ? -1f : 1f;
            Vector3 centre = transform.TransformPoint(side * .3f, .95f, .25f);
            TriggerNearbyChainReactions();
            shockwave = ExplosionShockwave.Create(centre);
            PushNearbyObjects(centre);
            foreach (var pane in glass)
            {
                if (!pane.pane || !pane.pane.enabled || !pane.pane.gameObject.activeInHierarchy) continue;
                var bounds = pane.pane.bounds;
                RemoveGlass(pane);
                if (!pane.pane.forceRenderingOff) EmitGlass(bounds, bounds.center, (bounds.center - centre).normalized, 16f, explosion: true);
            }

            GetDebris().ScatterScrap(transform, body.linearVelocity);
            GetComponent<VehicleController>().EquipmentDisabled = true;
            // The plastic covers shatter, leaving the scorched metal frame on the roof.
            if (TryGetComponent<VehiclePaint>(out var paint) && paint.Lightbar is { } bar)
            {
                bar.SetFlashing(false);
                foreach (var lens in new[] { bar.blueLens, bar.redLens })
                {
                    if (!lens || !lens.gameObject.activeSelf) continue;
                    hiddenBlastParts.Add(lens.gameObject);
                    lens.gameObject.SetActive(false);
                }
                CharAssembly(bar.gameObject, true);
            }
            if (TryGetComponent<VehicleEffects>(out var effects))
            {
                effects.ClearExhaust();
                effects.UpdateEffects(0f);
            }
            foreach (var lamp in lamps)
            {
                if (lamp.beam)
                {
                    if (!lamp.broken) lamp.beamEnabled = lamp.beam.enabled;
                    lamp.beam.enabled = false;
                }
                lamp.broken = true;
                lamp.lens.enabled = false;
            }
            foreach (var indicator in indicators)
            {
                indicator.broken = true;
                indicator.lens.enabled = false;
                if (indicator.light) indicator.light.enabled = false;
            }
            foreach (var housing in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (housing.name != "TailLight_L" && housing.name != "TailLight_R") continue;
                blastHousings.Add(new BlastHousing { housing = housing, visible = housing.enabled });
                housing.enabled = false;
            }

            // Hide the whole optical assembly, including lenses and independent snow overlays.
            // Detached panels must inherit the hidden state when their visuals are cloned below.
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                string part = renderer.name;
                if (!renderer.gameObject.activeSelf) continue;
                if (!part.Contains("Glass_") && !part.StartsWith("Bumper snow ") &&
                    !part.StartsWith("SideMarker_") && !part.StartsWith("Indicator ") &&
                    !(part is "TailLight_L" or "TailLight_R" or "Headlight" or "Tail light" or "Reverse light" or
                        "Front bumper" or "Rear bumper" or "Sloped hatch glass" or VehicleAntenna.PartName)) continue;
                hiddenBlastParts.Add(renderer.gameObject);
                renderer.gameObject.SetActive(false);
            }

            foreach (var grille in panelState.panels)
                if (grille.part == PanelPart.Grille) CreaseGrille(grille, side);

            if (controls)
            {
                for (int i = 0; i < Mathf.Min(6,controls.panels.Length); i++)
                {
                    var panel = panelState.panels.Find(p => p.filter.transform == controls.panels[i]);
                    if (panel == null || (i < 4 && controls.IsDoorDetached(i)) ||
                        (i == 4 && panelState.damagedHood?.Detached == true) || (i == 5 && panelState.damagedTrunk?.Detached == true)) continue;
                    bool alreadyBent = CreaseBlastPanel(panel, i, i == doorIndex);
                    if (i < 4)
                    {
                        bool detach = alreadyBent || Random.value < blastDoorChance;
                        if (detach || i == doorIndex) controls.BlastDoor(i, detach);
                    }
                }
            }
            var trunkPanel = panelState.panels.Find(p => p.filter.name == "Trunk");
            if (panelState.hoodPanel != null)
                panelState.damagedHood ??= new DamagedLid(panelState.hoodPanel.filter.transform, body, panelState.hoodPanel.mesh.bounds, canTearOff: true);
            if (trunkPanel != null)
                panelState.damagedTrunk ??= CreateDamagedTrunk(trunkPanel);
            bool hoodAttached = panelState.damagedHood?.Detached == false;
            bool trunkAttached = panelState.damagedTrunk?.Detached == false;
            bool launch = Random.value < blastLidChance;
            bool launchHood = launch && hoodAttached && (!trunkAttached || Random.value < .5f);
            panelState.damagedHood?.Blast(launchHood);
            panelState.damagedTrunk?.Blast(launch && !launchHood);
            // Char the wheel meshes before detachment creates the flame volume renderer.
            foreach (var mount in mounts)
            {
                CharAssembly(mount.visual.gameObject,true);
                if (mount.loose) CharAssembly(mount.loose,false);
            }
            if (ReleaseBlastWheel(blastWheelChance))
                ReleaseBlastWheel(secondBlastWheelChance);
            foreach (var plate in plates)
                if (!plate.detached && plate.view) DropPlate(plate);
            BlastBumper(true);
            BlastBumper(false);
            var camera = Camera.main;
            if (camera && camera.TryGetComponent<TopDownCamera>(out var follow)) follow.ShakeFromExplosion(centre);
            body.AddForceAtPosition(Vector3.up * (1.55f * body.mass), centre + transform.right * side * .45f, ForceMode.Impulse);
            var fire = GetComponent<CarFirePreview>();
            if (!fire) fire = gameObject.AddComponent<CarFirePreview>();
            fire.StartWreckFire();
        }

        System.Collections.IEnumerator FinishEngineFire(ParticleSystem emitter)
        {
            yield return new WaitForSeconds(1.2f);
            if (emitter) emitter.gameObject.SetActive(false);
        }

        [Range(0,1)] public float blastWheelChance = .55f;
        [Range(0,1)] public float secondBlastWheelChance = .25f;
        [Range(0,1)] public float blastDoorChance = .24f;
        [Range(0,1)] public float blastLidChance = .35f;
        Material charredMetal;
        Material CharredMetal
        {
            get
            {
                if (!charredMetal)
                {
                    charredMetal = new Material(Shader.Find("Standard")) { name = "Обугленный металл", color = VehicleGrime.CharColor };
                    charredMetal.SetFloat("_Glossiness", VehicleGrime.CharGloss);
                    charredMetal.SetFloat("_Metallic", VehicleGrime.CharMetallic);
                }
                return charredMetal;
            }
        }

        bool ReleaseBlastWheel(float chance)
        {
            var candidates = mounts.FindAll(m => m.wheel.enabled && !m.loose);
            if (candidates.Count == 0 || chance <= 0f || (chance < 1f && Random.value >= chance)) return false;
            var selected = candidates[Random.Range(0,candidates.Count)];
            foreach (var candidate in candidates)
                if ((candidate.wheel.transform.localPosition-candidate.rest).sqrMagnitude >
                    (selected.wheel.transform.localPosition-selected.rest).sqrMagnitude) selected = candidate;
            float side = Mathf.Sign(transform.InverseTransformPoint(selected.visual.position).x);
            var loose = DetachWheel(selected, transform.right * side * Random.Range(2.3f,3.2f) + transform.forward * Random.Range(-1.4f,1.4f) + Vector3.up*.65f);
            loose.angularVelocity += selected.wheel.transform.right * 4f;
            return true;
        }

        [System.Serializable] struct BlastFinish { public MeshRenderer renderer; public Material[] slots; }
        List<BlastFinish> blastFinishes = new();
        void CharAssembly(GameObject assembly, bool restore)
        {
            foreach (var renderer in assembly.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled || renderer.GetComponentInParent<FireVolume>()) continue;
                var slots = renderer.sharedMaterials;
                if (restore) blastFinishes.Add(new BlastFinish { renderer = renderer, slots = (Material[])slots.Clone() });
                for (int i=0;i<slots.Length;i++) slots[i] = CharredMetal;
                renderer.sharedMaterials = slots;
            }
        }

        [System.Serializable] struct LooseBumper { public GameObject part; public Mesh mesh; }
        List<LooseBumper> looseBumpers = new();
        List<GameObject> hiddenBlastParts = new();
        List<int> bumperSlots = new();

        [Range(0f, 1f)] public float bumperDetachChance = .1f;
        [Range(0f, 1f)] public float bumperHangChance = .35f;

        void BlastBumper(bool front)
        {
            float outcome = Random.value;
            bool detached = outcome < bumperDetachChance;
            bool hanging = !detached && outcome < bumperDetachChance + bumperHangChance;
            DetachBumper(front, detached, hanging);
        }

        void DetachBumper(bool front, bool detached, bool hanging)
        {
            if (panelState.frontSupport == null) return;
            if (useW140Panels)
            {
                // Both bumpers are independent meshes with their own paint, trim and intake slots.
                var bumper = panelState.panels.Find(p => p.filter.name == (front ? "Bumper_Front" : "Bumper_Rear"));
                if (bumper == null || !bumper.filter.gameObject.activeSelf) return;
                var source = bumper.filter.transform;
                var vertices = new List<Vector3>(bumper.vertices.Length);
                foreach (var vertex in bumper.vertices)
                    vertices.Add(transform.InverseTransformPoint(source.TransformPoint(vertex)));
                hiddenBlastParts.Add(source.gameObject);
                source.gameObject.SetActive(false);
                MakeLooseBumper(front, detached, hanging, vertices, new List<int>(bumper.mesh.triangles));
                return;
            }
            var panel = panelState.frontSupport;
            var view = panel.filter.transform;
            var slots = view.GetComponent<MeshRenderer>().sharedMaterials;
            var points = new List<Vector3>();
            var faces = new List<int>();
            var remap = new Dictionary<int,int>();
            for (int slot=0; slot<slots.Length && slot<panel.mesh.subMeshCount; slot++)
            {
                if (!slots[slot] || !(slots[slot].name is "Body Rubber" or "Wheel Steel")) continue;
                int[] triangles = panel.mesh.GetTriangles(slot);
                // Follow welded seams from the frontmost bar into its wraparound ends.
                // Use the intact positions so a crumpled nose selects the same metal.
                var connected = new HashSet<Vector3>();
                foreach (int vertex in triangles)
                {
                    var rest = panel.rest[vertex];
                    if ((front ? rest.z : -rest.z) > 2f && rest.y < .53f) connected.Add(rest);
                }
                if (connected.Count == 0) continue;
                int previous;
                do
                {
                    previous = connected.Count;
                    for (int t=0;t<triangles.Length;t+=3)
                    {
                        var a = panel.rest[triangles[t]];
                        var b = panel.rest[triangles[t+1]];
                        var c = panel.rest[triangles[t+2]];
                        if (!connected.Contains(a) && !connected.Contains(b) && !connected.Contains(c)) continue;
                        connected.Add(a); connected.Add(b); connected.Add(c);
                    }
                } while (connected.Count != previous);
                var keep = new List<int>();
                for (int t=0;t<triangles.Length;t+=3)
                {
                    bool remove = connected.Contains(panel.rest[triangles[t]]);
                    for (int corner=0;corner<3;corner++)
                    {
                        int index = triangles[t+corner];
                        if (!remove) { keep.Add(index); continue; }
                        if (!remap.TryGetValue(index,out int mapped))
                        {
                            mapped = points.Count;
                            remap.Add(index,mapped);
                            points.Add(transform.InverseTransformPoint(view.TransformPoint(panel.vertices[index])));
                        }
                        faces.Add(mapped);
                    }
                }
                if (!bumperSlots.Contains(slot)) bumperSlots.Add(slot);
                panel.mesh.SetTriangles(keep,slot);
                SetDeformed(panel, true);
            }
            MakeLooseBumper(front, detached, hanging, points, faces);
        }

        void MakeLooseBumper(bool front, bool detached, bool hanging, List<Vector3> points, List<int> faces)
        {
            if (points.Count == 0) return;
            var bounds = new Bounds(points[0],Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            for (int i=0;i<points.Count;i++)
            {
                var point = points[i] - bounds.center;
                float centre = 1f - Mathf.Abs(point.x) / Mathf.Max(.1f, bounds.extents.x);
                point.z += (front ? -1f : 1f) * .065f * centre;
                point.y -= .035f * centre;
                points[i] = point;
            }
            var bumperMesh = new Mesh { name = front ? "Повреждённый передний бампер" : "Повреждённый задний бампер" };
            bumperMesh.SetVertices(points);
            bumperMesh.SetTriangles(faces,0);
            VehicleMeshNormals.Recalculate(bumperMesh);
            string state = detached ? "Оторванный " : hanging ? "Повисший " : "Помятый ";
            var looseBumper = new GameObject(state + (front ? "передний бампер" : "задний бампер"));
            looseBumpers.Add(new LooseBumper { part = looseBumper, mesh = bumperMesh });
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(looseBumper,gameObject.scene);
            looseBumper.transform.SetPositionAndRotation(transform.TransformPoint(bounds.center),transform.rotation);
            if (!detached && !hanging) looseBumper.transform.SetParent(transform, true);
            looseBumper.AddComponent<MeshFilter>().sharedMesh = bumperMesh;
            looseBumper.AddComponent<MeshRenderer>().sharedMaterial = CharredMetal;
            if (!detached && !hanging) return;
            var shape = looseBumper.AddComponent<BoxCollider>();
            shape.size = bounds.size;
            foreach (var own in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(shape,own);
            var rigid = looseBumper.AddComponent<Rigidbody>();
            rigid.mass = 7f;
            rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rigid.linearVelocity = body.GetPointVelocity(looseBumper.transform.position)
                + (detached ? transform.forward * (front ? 1.7f : -1.7f) + Vector3.up*.18f : Vector3.zero);
            rigid.angularVelocity = detached ? transform.right * 1.8f : Vector3.zero;
            if (hanging)
            {
                float end = Random.value < .5f ? -1f : 1f;
                var hinge = looseBumper.AddComponent<HingeJoint>();
                hinge.connectedBody = body;
                hinge.autoConfigureConnectedAnchor = false;
                hinge.anchor = new Vector3(end * bounds.extents.x, 0f, 0f);
                hinge.connectedAnchor = bounds.center + transform.InverseTransformVector(
                    looseBumper.transform.TransformVector(hinge.anchor));
                hinge.axis = Vector3.forward;
                hinge.useLimits = true;
                hinge.limits = new JointLimits { min = end < 0 ? -65f : -5f, max = end < 0 ? 5f : 65f };
                hinge.breakForce = Mathf.Infinity;
            }

        }

        void ClearLooseBumper()
        {
            foreach (var bumper in looseBumpers)
            {
                if (bumper.part) { bumper.part.SetActive(false); Release(bumper.part); }
                if (bumper.mesh) Release(bumper.mesh);
            }
            looseBumpers.Clear();
            foreach (var slot in bumperSlots) panelState.frontSupport.mesh.SetTriangles(panelState.frontSupport.original.GetTriangles(slot),slot);
            bumperSlots.Clear();

        }

        void CreaseGrille(Panel panel, float side)
        {
            var toCar = transform.worldToLocalMatrix * panel.filter.transform.localToWorldMatrix;
            var fromCar = toCar.inverse;
            var bounds = new Bounds(toCar.MultiplyPoint3x4(panel.rest[0]), Vector3.zero);
            foreach (var v in panel.rest) bounds.Encapsulate(toCar.MultiplyPoint3x4(v));
            // Fold the bars along an off-centre diagonal while keeping the outer mounts in place.
            for (int i = 0; i < panel.rest.Length; i++)
            {
                var p = toCar.MultiplyPoint3x4(panel.rest[i]);
                float x = Mathf.InverseLerp(bounds.min.x, bounds.max.x, p.x) * 2f - 1f;
                float y = Mathf.InverseLerp(bounds.min.y, bounds.max.y, p.y);
                float fold = Mathf.Clamp01(1f - Mathf.Abs(x - side * (.05f + .3f * y)) * 1.6f);
                float sag = (1f - x * x) * (.025f + .045f * fold);
                panel.vertices[i] += fromCar.MultiplyVector(new Vector3(side * .025f * fold, -sag, -.105f * fold));
            }
            RefreshPanel(panel);
        }

        bool CreaseBlastPanel(Panel panel, int index, bool nearest)
        {
            var view = panel.filter.transform;
            var toCar = transform.worldToLocalMatrix * view.localToWorldMatrix;
            var bounds = new Bounds(toCar.MultiplyPoint3x4(panel.rest[0]), Vector3.zero);
            foreach (var v in panel.rest) bounds.Encapsulate(toCar.MultiplyPoint3x4(v));
            bool lid = index >= 4;
            float side = index % 2 == 0 ? -1f : 1f;
            var outward = view.InverseTransformVector(lid ? transform.up : transform.right * side);
            bool weakened = false;
            for (int i = 0; i < panel.vertices.Length; i++)
            {
                weakened |= view.TransformVector(panel.vertices[i] - panel.rest[i]).sqrMagnitude > .18f*.18f;
                Vector3 p = toCar.MultiplyPoint3x4(panel.rest[i]);
                float along = Mathf.InverseLerp(bounds.min.z, bounds.max.z, p.z);
                float across = lid ? Mathf.InverseLerp(bounds.min.x,bounds.max.x,p.x)
                                   : Mathf.InverseLerp(bounds.min.y,bounds.max.y,p.y);
                // An oblique ridge and a curled free edge remain visible on sparse panel meshes.
                float ridge = Mathf.Clamp01(1f - Mathf.Abs(along - .32f - .31f*across)*2.7f);
                float edge = (1f-along)*(.24f+.64f*across);
                float depth = lid ? .24f : nearest ? .20f : .13f;
                panel.vertices[i] += outward * (depth * (.85f*ridge + .65f*edge));
            }
            panel.mesh.vertices = panel.vertices;
            panel.mesh.RecalculateBounds();
            UpdatePanelNormals(panel);
            SetDeformed(panel, true);
            SceneMeshView.RefreshVertices(panel.mesh, panel.vertices);
            return weakened;
        }

        void DamageWheel(WheelMount mount, Vector3 normal, float load, float cornerSpeed)
        {
            if (load <= 4f || !body) return;
            var wheel = mount.wheel;
            float severity = Mathf.InverseLerp(4f, 24f, load);
            float chance = WheelReleaseChance(load, cornerSpeed);
            if (chance > 0f && (chance >= 1f || Random.value < chance))
            {
                if (cornerSpeed > wheelBreakSpeed)
                {
                    // Clear the fender and keep rolling even if the chassis stopped or the brakes locked.
                    float side = Mathf.Sign(transform.InverseTransformPoint(mount.visual.position).x);
                    var loose = DetachWheel(mount, transform.right * side * 2.5f + transform.up * .45f);
                    var axle = Quaternion.AngleAxis(wheel.steerAngle, transform.up) * transform.right;
                    var forward = Vector3.Cross(axle, transform.up);
                    float travel = Vector3.Dot(loose.linearVelocity, forward);
                    float rolling = Mathf.Max(travel, Mathf.Min(10f, cornerSpeed * .4f));
                    loose.linearVelocity += forward * (rolling - travel);
                    loose.angularVelocity = axle * (rolling / (wheel.radius * Mathf.Abs(wheel.transform.lossyScale.y)));
                }
                else DetachWheel(mount, normal * Mathf.Min(3f,load*.1f));
                return;
            }
            var shift = wheel.transform.parent.InverseTransformVector(normal * Mathf.Lerp(.035f, .32f, severity));
            var offset = wheel.transform.localPosition - mount.rest + shift;
            // Repeated angled hits must not tuck an attached wheel above the chassis.
            // Limit the accumulated bend along the suspension axis, leaving travel for bumps.
            var axis = wheel.transform.localRotation * Vector3.up;
            float bend = Vector3.Dot(offset, axis);
            float limit = wheel.suspensionDistance * .25f;
            offset += axis * (Mathf.Clamp(bend, -limit, limit) - bend);
            wheel.transform.localPosition = mount.rest + Vector3.ClampMagnitude(offset, .42f);
            body.WakeUp();
        }

        Rigidbody DetachWheel(WheelMount mount, Vector3 kick)
        {
            var wheel = mount.wheel;
            wheelViews.UnloadTyre(wheel);
            // The loose copy no longer has a VehicleLod to submit a shadow for it.
            var lod = GetComponent<VehicleLod>();
            if (lod) lod.RestoreWheelShadow(mount.visual);
            var loose = Instantiate(mount.visual.gameObject, mount.visual.position, mount.visual.rotation);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(loose, gameObject.scene);
            loose.name = mount.visual.name + " · detached";
            loose.transform.localScale = mount.visual.lossyScale;
            var axle = Quaternion.AngleAxis(wheel.steerAngle, wheel.transform.up) * wheel.transform.right;
            // The detailed rim exceeds PhysX's convex hull limit. Give the tire a round tread collider.
            var tread = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tread.name = "Tire collision";
            tread.GetComponent<Renderer>().enabled = false;
            tread.GetComponent<Collider>().enabled = false;
            tread.transform.SetPositionAndRotation(loose.transform.position, Quaternion.FromToRotation(Vector3.up, axle));
            float radius = wheel.radius * Mathf.Abs(wheel.transform.lossyScale.y);
            tread.transform.localScale = new Vector3(radius * 2f, radius * .34f, radius * 2f);
            tread.transform.SetParent(loose.transform, true);
            var hull = tread.AddComponent<MeshCollider>();
            hull.convex = true;
            var wheelFilter = tread.GetComponent<MeshFilter>();
            hull.sharedMesh = lod ? lod.FullMesh(wheelFilter) : wheelFilter.sharedMesh;
            var rigid = loose.AddComponent<Rigidbody>();
            rigid.mass = wheel.mass;
            rigid.maxAngularVelocity = 180f;
            rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            rigid.linearVelocity = body.GetPointVelocity(loose.transform.position) + kick;
            rigid.angularVelocity = body.angularVelocity + axle * (wheel.rpm * Mathf.PI / 30f);
            mount.loose = loose;
            wheel.motorTorque = wheel.brakeTorque = 0f;
            wheel.enabled = false;
            if (TryGetComponent<VehicleController>(out var car)) car.ConfigureWheelSubsteps();
            mount.visual.gameObject.SetActive(false);
            if (HasExploded || BurningPercent > 0f)
            {
                if (!HasExploded) CharAssembly(loose, false);
                EngineFire.IgniteWheel(rigid);
            }
            return rigid;
        }

        // Probe only the obstacle that was struck, at the height and depth of this impact.
        // This also limits the loaded width when only a corner reaches an angled wall.
        Vector2 ContactSpan(Vector3 point, Collider obstacle, float depth, float end)
        {
            var local = transform.InverseTransformPoint(point);
            var span = new Vector2(local.x, local.x);
            // Scripted impacts have no contact geometry. Use a bumper-sized contact patch.
            if (!obstacle)
            {
                float radius = isE34 || rearEngine ? .1f : .28f;
                return new Vector2(local.x - radius, local.x + radius);
            }
            for (int i = -10; i <= 10; i++)
            {
                float x = i * .1f;
                var start = transform.TransformPoint(new Vector3(x, local.y, local.z - end * .6f));
                if (!obstacle.Raycast(new Ray(start, transform.forward * end), out _, .64f + depth * .6f)) continue;
                span.x = Mathf.Min(span.x, x);
                span.y = Mathf.Max(span.y, x);
            }
            return span;
        }

        internal struct EndCrush
        {
            public Vector2 span;
            public Vector3 direction;
            public float depth, limit;
            public bool rear, w140, e34, compact;

            public float LateralLoad(float x)
            {
                float gap = Mathf.Max(0f, Mathf.Max(span.x - x, x - span.y));
                return 1f - Mathf.SmoothStep(0f, 1f, gap / .56f);
            }

            public bool InRange(Vector3 rest) =>
                (rear ? -rest.z > 1.32f : rest.z > 1.10f) &&
                rest.x > span.x - .56f && rest.x < span.y + .56f;

            public bool Overlaps(Bounds rest) =>
                (rear ? -rest.min.z > 1.32f : rest.max.z > 1.10f) &&
                rest.max.x > span.x - .56f && rest.min.x < span.y + .56f;

            // Input and result are cumulative displacements in the car's rest frame.
            public Vector3 Bend(PanelPart part, Vector3 rest, Vector3 previous)
            {
                float lateral = LateralLoad(rest.x);
                float endZ = rear ? -rest.z : rest.z;
                // Use the longer overhangs of the W140. Its trunk begins well behind the rear axle.
                float nose = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rear ? 1.32f : 1.10f, w140 ? 2.38f : 1.94f, endZ));
                float stroke = depth * lateral * Mathf.Abs(direction.z);
                float budget = limit * lateral;
                if (stroke <= 0f || nose <= 0f || previous.sqrMagnitude >= budget * budget) return previous;

                // Every panel retreats by the same amount at the leading edge.
                var motion = new Vector3(direction.x * nose, 0f, (rear ? 2.05f : -1.76f) * nose);
                if (compact)
                {
                    // Short overhangs. Move the lamp rail, trim and end panel together,
                    // allowing the middle of the lid to buckle above the pressed lip.
                    float along = Mathf.InverseLerp(rear ? 1.32f : 1.10f, rear ? 1.92f : 1.63f, endZ);
                    float load = Mathf.SmoothStep(0f, 1f, along);
                    motion = new Vector3(direction.x + .14f * rest.x, -.14f, rear ? 1.1f : -1f) * load;
                    if (part is PanelPart.Hood or PanelPart.Trunk)
                        motion.y += .68f * Mathf.Sin(Mathf.PI * along);
                }
                else if (e34 && rear)
                {
                    // The rear seal, lamp stacks and bumper share the same end face.
                    // Keep the depth of the reflector bowls as the rear panel moves.
                    float compression = Mathf.InverseLerp(1.54f, 2.16f, endZ);
                    float low = 1f - Mathf.InverseLerp(.25f, .66f, rest.y);
                    motion = new Vector3(direction.x + .14f * rest.x, -.11f - .22f * low, 1.80f + .12f * low) * compression;
                    // Buckle the deck between the hinge and the vertical plate recess.
                    float ridge = Mathf.Clamp01(1f - Mathf.Abs(endZ - 1.98f - .07f * rest.x) / .22f);
                    float deck = Mathf.InverseLerp(.77f, .98f, rest.y);
                    motion.y += .76f * ridge * deck;
                    // The tool tray and insulation crush below the folded skin.
                    if (part == PanelPart.TrunkLiner)
                    {
                        motion.y -= (.52f * ridge + .38f * compression) * deck;
                        motion.z += .32f * compression;
                    }
                }
                else if (part is PanelPart.Hood or PanelPart.Trunk)
                {
                    float along = w140 ? Mathf.InverseLerp(rear ? 1.94f : 1.14f, rear ? 2.56f : 2.46f, endZ)
                        : Mathf.InverseLerp(rear ? 1.32f : 1.11f, 2.02f, endZ);
                    float ridge = 1f - Mathf.Abs(Mathf.Repeat(along * 2f, 1f) * 2f - 1f);
                    motion.y = ridge * Mathf.SmoothStep(0f, 1f, along * 5f);
                }
                else if (e34 && !rear)
                {
                    // The bumper, air intake and lamp rail share the same crush line.
                    // A narrower crease in the grille folds the slats into the radiator.
                    float height = Mathf.InverseLerp(.25f, .8f, rest.y);
                    motion.x += Mathf.Sign(rest.x) * .15f * Mathf.SmoothStep(0f, 1f, Mathf.Abs(rest.x) / .7f) * nose;
                    motion.y = (-.36f + .27f * height) * nose;
                    if (part == PanelPart.Grille)
                    {
                        // Buckle the thin grille around a narrow obstacle. A flat
                        // wall pushes the full carrier back without this crease.
                        float width = span.y - span.x;
                        float centre = (span.x + span.y) * .5f;
                        float h = Mathf.InverseLerp(.54f, .74f, rest.y);
                        float ridge = Mathf.Abs(rest.x - centre - .055f * (h - .5f));
                        float fold = Mathf.Clamp01(1f - ridge / .24f) * Mathf.Clamp01(1f - width);
                        motion.z += (.10f - .54f * fold) * nose;
                        motion.y -= (.06f + .46f * fold * h) * nose;
                        motion.x += .13f * fold * (1f - Mathf.Abs(2f * h - 1f)) * nose;
                    }
                }
                else if (part == PanelPart.Grille)
                {
                    float height = Mathf.InverseLerp(.48f, .82f, rest.y);
                    motion.x += .20f * height * nose;
                    motion.y = (-.32f * lateral + .18f * rest.x + .18f * height) * nose;
                }
                else
                {
                    float shoulder = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .68f, Mathf.Abs(rest.x)));
                    float fold = Mathf.Sin((endZ - .85f) * 8f);
                    motion.x += Mathf.Sign(rest.x) * shoulder * (.4f + .55f * fold) * nose;
                    motion.y = (.65f * shoulder * fold - .22f) * nose;
                }
                return Vector3.ClampMagnitude(previous + motion * stroke, budget);
            }
        }

        static void UpdatePanelNormals(Panel panel)
        {
            panel.normalsPending = false;
            // Authored split vertices define the stamped shoulder and arch edges.
            if (panel.preserveCreases) panel.mesh.RecalculateNormals();
            else VehicleMeshNormals.Recalculate(panel.mesh, panel.vertices);
        }

        // Several colliders and physics steps can dent the same panel before
        // rendering. Keep vertices and bounds current for every hit, but shade
        // only the final shape. Direct ApplyImpact calls remain synchronous.
        void FlushPanelNormals()
        {
            if (!hasPendingNormals) return;
            hasPendingNormals = false;
            foreach (var panel in panelState.panels)
                if (panel.normalsPending && panel.mesh) UpdatePanelNormals(panel);
        }

        // A dent or a detached bumper changes geometry independently of the shared LOD.
        static void SetDeformed(Panel panel, bool deformed)
        {
            if (panel.deformed == deformed) return;
            panel.deformed = deformed;
            panel.filter.GetComponentInParent<VehicleLod>(true)?.SetDamaged(panel.filter, deformed);
        }

        static void RefreshPanel(Panel panel, bool deferNormals = false)
        {
            panel.mesh.vertices = panel.vertices;
            if (panel.fitting)
            {
                int i = panel.fittingMount;
                var shift = panel.filter.transform.TransformVector(panel.vertices[i] - panel.rest[i]);
                panel.fitting.localPosition = panel.fittingRest + panel.fitting.parent.InverseTransformVector(shift);
            }
            panel.guard?.Follow(panel);
            if (deferNormals) panel.normalsPending = true;
            else UpdatePanelNormals(panel);
            panel.mesh.RecalculateBounds();
            SetDeformed(panel, true);
            SceneMeshView.RefreshVertices(panel.mesh, panel.vertices);
        }

        internal void BreakWindshield(float speed)
        {
            Prepare();
            if (windshield == null || !windshield.pane || !windshield.pane.enabled) return;
            var point = windshield.pane.bounds.center;
            DropPane(windshield, point, transform.forward * Mathf.Min(speed * .12f, 2f));
            if (TryGetComponent<VehicleAudio>(out var audio)) audio.PlayWindowBreak(point, true);
        }

        internal bool TryBreakHeadlightGlass(Renderer lens)
        {
            if (!separateHeadlightGlass || !lens || !lens.enabled || lens.name != "Headlight") return false;
            Prepare();
            foreach (var lamp in lamps)
            {
                if (lamp.lens != lens || lamp.broken) continue;
                BreakLamp(lamp);
                return true;
            }
            return false;
        }

        void BreakLamp(Lamp lamp)
        {
            GetComponent<VehicleLod>()?.BreakLens(lamp.lens);
            lamp.broken = true;
            if (lamp.lens.name == "Headlight" ? separateHeadlightGlass : separateRearGlass)
            {
                var bounds = lamp.lens.bounds;
                lamp.lens.enabled = false;
                if (Application.isPlaying && !lamp.lens.forceRenderingOff)
                    GetDebris().Emit(bounds, bounds.center, (body ? body.linearVelocity : Vector3.zero) + transform.forward);
            }
            else lamp.lens.sharedMaterial = brokenLampMaterial ? brokenLampMaterial : lamp.intact;
            lamp.lens.SetPropertyBlock(null);
            if (lamp.beam)
            {
                lamp.beamEnabled = lamp.beam.enabled;
                lamp.beam.enabled = false;
            }
        }

        // Conservative bounds of a rotated, scaled panel. Keep a little slack
        // for the different rounding of the individual transformed vertices.
        internal static Bounds ImpactBounds(Bounds bounds, Matrix4x4 matrix)
        {
            var e = bounds.extents;
            var extent = new Vector3(
                Mathf.Abs(matrix.m00)*e.x + Mathf.Abs(matrix.m01)*e.y + Mathf.Abs(matrix.m02)*e.z,
                Mathf.Abs(matrix.m10)*e.x + Mathf.Abs(matrix.m11)*e.y + Mathf.Abs(matrix.m12)*e.z,
                Mathf.Abs(matrix.m20)*e.x + Mathf.Abs(matrix.m21)*e.y + Mathf.Abs(matrix.m22)*e.z);
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), 2f * extent + Vector3.one * .002f);
        }

        void ApplyBodyImpact(Vector3 point, Vector3 direction, float speed, Collider obstacle = null,
            bool deferNormals = false)
        {
            if(speed<2.5f) return;
#if UNITY_EDITOR
            using var measureImpact = DriveMainTrace.Measure(MainPart.BodyImpact);
#elif UNITY_STANDALONE_WIN
            using var measureImpact = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.BodyImpact);
#endif
            Prepare();
            direction=direction.normalized;
            // Crush grows with impact energy above the elastic range of the bodywork.
            float excess = Mathf.Max(0f, speed - 2.5f);
            float contactDepth = Mathf.Min(.34f, .0029f * excess * excess);
            // Halve the permanent set through 16 m/s, then allow full crush again at 24 m/s.
            float retainedCrush = Mathf.Lerp(.5f, 1f, Mathf.InverseLerp(16f, 24f, speed));
            float depth = contactDepth * retainedCrush;
            float crushCapacity = Mathf.InverseLerp(2.5f, 8f, speed);
            crushCapacity *= crushCapacity;
            float frontal = Mathf.Clamp01(-Vector3.Dot(direction, transform.forward));
            float hitZ = transform.InverseTransformPoint(point).z;
            bool frontHit = frontal > .25f && hitZ > .6f;
            var crush = new EndCrush { direction = transform.InverseTransformDirection(direction), w140 = useW140Panels, e34 = isE34, compact = rearEngine };
            bool rearHit = panelState.frontSupport != null && crush.direction.z > .25f && hitZ < -.6f;
            if (panelState.frontSupport != null && (frontHit || rearHit))
            {
                crush.rear = rearHit;
                crush.span = ContactSpan(point, obstacle, contactDepth, rearHit ? -1f : 1f);
                crush.depth = depth;
                crush.limit = maximumDent * crushCapacity;
            }
            bool StruckLens(Renderer lens, float radius)
            {
                // A rotated lens's world bounds can reach across the grille. Use the
                // actual contact span for the W140's independently mounted end lights.
                if (crush.e34 && rearHit)
                {
                    var p = transform.InverseTransformPoint(lens.transform.position);
                    if (p.z < -2f)
                    {
                        float load = crush.LateralLoad(p.x);
                        return load > .2f && load * speed >= 3.5f;
                    }
                }
                if (rearEngine && (frontHit || rearHit))
                {
                    var p = transform.InverseTransformPoint(lens.bounds.center);
                    return (rearHit ? p.z < -1f : p.z > 1f) && crush.LateralLoad(p.x) > .2f;
                }
                if (useW140Panels && (frontHit || rearHit))
                {
                    var mount = transform.InverseTransformPoint(lens.transform.position);
                    if ((rearHit && mount.z < -2f) || (frontHit && mount.z > 2f))
                        return crush.LateralLoad(mount.x) > .2f;
                }
                if (rearHit && IsRearLampChild(lens.transform))
                    return crush.LateralLoad(transform.InverseTransformPoint(lens.transform.position).x) > .2f;
                return Vector3.Distance(lens.bounds.ClosestPoint(point), point) < radius;
            }
            bool hoodDetached = panelState.damagedHood?.Detached == true;
            var worldToCar = transform.worldToLocalMatrix;
            var carUp = transform.up;
            float radiusSquared = dentRadius * dentRadius;
            foreach(var panel in panelState.panels)
            {
                if(!panel.filter||!panel.filter.transform.IsChildOf(transform)) continue;
                if (panel.part == PanelPart.Hood && hoodDetached) continue;
                var view=panel.filter.transform; bool changed=false;
                float hoodDent = 0f, newHoodDent = 0f;
                bool crushFront = frontHit && (panel.part is PanelPart.Hood or PanelPart.Body or PanelPart.Grille or PanelPart.Fender);
                bool crushRear = rearHit && (panel.part is PanelPart.Trunk or PanelPart.TrunkLiner or PanelPart.Body or PanelPart.RearLamp);
                bool endCrush = (crushFront && panelState.frontSupport != null) || crushRear;
                var toWorld = view.localToWorldMatrix;
                var toCar = worldToCar * toWorld;
                var bounds = panel.original.bounds;
                // End loads act on the original sheet even after earlier dents.
                // Radial contacts instead test the current, already bent surface.
                if (endCrush)
                {
                    if (!crush.Overlaps(ImpactBounds(bounds, toCar))) continue;
                }
                else if (!crushFront && ImpactBounds(panel.mesh.bounds, toWorld).SqrDistance(point) > radiusSquared)
                    continue;
                var fromWorld = endCrush ? default : view.worldToLocalMatrix;
                var fromCar = endCrush ? toCar.inverse : default;
                for(int i=0;i<panel.vertices.Length;i++)
                {
                    if (endCrush)
                    {
                        var rest = toCar.MultiplyPoint3x4(panel.rest[i]);
                        if (!crush.InRange(rest)) continue;
                        var previous = toCar.MultiplyVector(panel.vertices[i] - panel.rest[i]);
                        var bent = crush.Bend(panel.part, rest, previous);
                        if (bent == previous) continue;
                        panel.vertices[i] = panel.rest[i] + fromCar.MultiplyVector(bent);
                        if (panel.part == PanelPart.Hood)
                        {
                            hoodDent = Mathf.Max(hoodDent, bent.magnitude);
                            newHoodDent = Mathf.Max(newHoodDent, (bent - previous).magnitude);
                        }
                        changed = true;
                        continue;
                    }
                    float weight;
                    Vector3 buckle = Vector3.zero;
                    if (crushFront)
                    {
                        var rest = panel.rest[i];
                        var delta = worldToCar.MultiplyVector(toWorld.MultiplyPoint3x4(rest) - point);
                        // A bumper hit loads the sheet metal above it. Keep corner impacts asymmetric.
                        float lateral = Mathf.Clamp01(1f - Mathf.Abs(delta.x) / dentRadius);
                        float reach = Mathf.Clamp01(1f - Mathf.Abs(delta.z) / dentRadius);
                        float load = lateral * reach * Mathf.Clamp01(1.5f - Mathf.Abs(delta.y)) * frontal;
                        float along = Mathf.InverseLerp(bounds.min.z, bounds.max.z, rest.z);
                        float ridge = 1f - Mathf.Abs(Mathf.Repeat(along * 2f, 1f) * 2f - 1f);
                        weight = load * along;
                        buckle = carUp * (depth * load * ridge * Mathf.SmoothStep(0f, 1f, along * 5f));
                    }
                    else
                    {
                        var world = toWorld.MultiplyPoint3x4(panel.vertices[i]);
                        var delta = world - point;
                        if (delta.sqrMagnitude > radiusSquared) continue;
                        weight = Mathf.Clamp01(1f - delta.magnitude / dentRadius);
                    }
                    if(weight<=0 && buckle.sqrMagnitude==0f) continue;
                    var offset=fromWorld.MultiplyVector(direction*depth*Mathf.SmoothStep(0,1,weight) + buckle);
                    var candidate=panel.vertices[i]+offset;
                    var displacement=toWorld.MultiplyVector(candidate-panel.rest[i]);
                    float limit = maximumDent;
                    if (crushCapacity < 1f)
                    {
                        limit *= crushCapacity;
                        // Repeated bumper taps cannot push an existing deep crease farther in.
                        if (toWorld.MultiplyVector(panel.vertices[i] - panel.rest[i]).sqrMagnitude >= limit * limit) continue;
                    }
                    if(displacement.magnitude>limit)
                        candidate=panel.rest[i]+fromWorld.MultiplyVector(displacement.normalized*limit);
                    if (crushFront && panel.part == PanelPart.Hood)
                        hoodDent = Mathf.Max(hoodDent, Mathf.Min(displacement.magnitude, limit));
                    if (panel.part == PanelPart.Hood)
                        newHoodDent = Mathf.Max(newHoodDent, toWorld.MultiplyVector(candidate - panel.vertices[i]).magnitude);
                    panel.vertices[i]=candidate; changed=true;
                }
                if (changed)
                {
                    RefreshPanel(panel, deferNormals);
                    if (deferNormals) hasPendingNormals = true;
                    if (endCrush && snowCover) snowCover.BendPanel(view, panel.part, crush);
                    if (panel == panelState.frontSupport && GetComponentInChildren<VehicleAntenna>() is { } antenna)
                    {
                        if (antennaVertex < 0)
                            antennaVertex = ClosestVertex(panel, transform.TransformPoint(VehicleAntenna.Mount));
                        var offset = panel.vertices[antennaVertex] - panel.rest[antennaVertex];
                        antenna.transform.localPosition = VehicleAntenna.Mount + toCar.MultiplyVector(offset);
                    }
                }
                if (panel == panelState.hoodPanel && newHoodDent >= .05f && TryGetComponent<VehicleAudio>(out var hoodAudio))
                    hoodAudio.PlayHoodFold(view.TransformPoint(panel.mesh.bounds.center), newHoodDent);
                if (Application.isPlaying && body && speed >= 8f && hoodDent >= .14f &&
                    TryGetComponent<VehicleInteractions>(out var controls) && controls.panels.Length > 4 && controls.panels[4] == view)
                {
                    panelState.damagedHood ??= new DamagedLid(view, body, panel.mesh.bounds, canTearOff: true);
                    panelState.damagedHood.Strike(speed, panel.mesh.bounds);
                }
                if (Application.isPlaying && changed && body && speed >= detachSpeed && view.name == "Trunk" &&
                    (!crush.e34 || crush.LateralLoad(0) * speed >= detachSpeed) &&
                    transform.InverseTransformPoint(point).z < -1f && Vector3.Dot(direction, transform.forward) > .45f &&
                    TryGetComponent<VehicleInteractions>(out var rearControls) && rearControls.panels.Length > 5 && rearControls.panels[5] == view)
                {
                    panelState.damagedTrunk ??= CreateDamagedTrunk(panel);
                    panelState.damagedTrunk.Strike(speed, panel.mesh.bounds);
                }
            }
            if (HasE34Front) UpdateE34Front();
            foreach (var indicator in indicators)
            {
                if (indicator.broken || !indicator.lens) continue;
                if (crush.e34 && rearHit && indicator.lens.name.StartsWith("RearIndicator_") && speed < 5f) continue;
                bool corner = HasE34Front && indicator.lens.name is ("PositionLamp_L" or "PositionLamp_R");
                if (corner)
                {
                    if (!E34LensStrained(indicator.lens) && (speed < 5f || !StruckLens(indicator.lens, .25f))) continue;
                }
                else if (!StruckLens(indicator.lens, dentRadius)) continue;
                GetComponent<VehicleLod>()?.BreakLens(indicator.lens);
                indicator.broken = true;
                indicator.lens.enabled = false;
                if (indicator.light) indicator.light.enabled = false;
            }
            if (hoodSmoke) PositionEngineEmitter();
            if (Application.isPlaying && (rearEngine ? rearHit : frontHit) && panelState.hoodPanel != null && speed > 5f)
            {
                // Damage stays with the engine after the hood is torn away.
                float load = panelState.frontSupport != null
                    ? Mathf.Max(crush.LateralLoad(-.22f), crush.LateralLoad(0f), crush.LateralLoad(.22f))
                    : Mathf.Clamp01(1f - Mathf.Abs(transform.InverseTransformPoint(point).x) / dentRadius);
                UpdateEngineDamage(depth * (rearEngine ? crush.direction.z : frontal) * load * Mathf.InverseLerp(5f, 9f, speed));
            }
            if (Application.isPlaying && body && panelState.frontSupport != null && panelState.hoodPanel != null &&
                panelState.damagedHood?.Detached != true && MountDisplacement(panelState.frontSupport, leftHingeVertex) >= .43f &&
                MountDisplacement(panelState.frontSupport, rightHingeVertex) >= .43f)
            {
                panelState.damagedHood ??= new DamagedLid(panelState.hoodPanel.filter.transform, body, panelState.hoodPanel.mesh.bounds, canTearOff: true);
                panelState.damagedHood.TearOff();
            }
            Glass brokenWindow = null;
            if(speed>=glassImpactSpeed)
                foreach(var pane in glass)
                    if(pane.pane && pane.pane.enabled && pane.pane.gameObject.activeInHierarchy && CanDamageGlassInCrash(pane, speed)
                        && Vector3.Distance(pane.pane.bounds.ClosestPoint(point),point)<Mathf.Lerp(.95f,1.65f,Mathf.InverseLerp(7,18,speed)))
                    {
                        var bounds = pane.pane.bounds;
                        var contact = bounds.Contains(point) ? point : Vector3.Lerp(bounds.ClosestPoint(point), bounds.center, .22f);
                        DamageGlass(pane, contact, direction, speed);
                        if (brokenWindow == null || pane == windshield) brokenWindow = pane;
                    }
            // One fracture per hit even when several windows fail together.
            if (brokenWindow != null && TryGetComponent<VehicleAudio>(out var glassAudio))
                glassAudio.PlayWindowBreak(brokenWindow.pane.bounds.center, brokenWindow == windshield);
            int headlightBreaks = 0;
            Vector3 headlightBreakPosition = Vector3.zero;
            foreach (var lamp in lamps)
            {
                if (!lamp.lens) continue;
                bool displaced = HasE34Front && E34LensStrained(lamp.lens);
                if (lamp.support != null)
                {
                    var panel = lamp.support;
                    var offset = panel.filter.transform.TransformVector(panel.vertices[lamp.mountVertex] - panel.rest[lamp.mountVertex]);
                    var lens = lamp.lens.transform;
                    if (!IsRearLampChild(lens))
                    {
                        lens.localPosition = lamp.lensRest + lens.parent.InverseTransformVector(offset);
                        if (BodyMountedHeadlights)
                        {
                            // The shell and reflector are children of the lens. Aim the beam using
                            // the same three points on the metal surrounding the opening.
                            Vector3 Normal(Vector3[] points) => Vector3.Cross(
                                points[lamp.horizontalMount] - points[lamp.mountVertex],
                                points[lamp.verticalMount] - points[lamp.mountVertex]);
                            var a = Normal(panel.rest);
                            var b = Normal(panel.vertices);
                            var tilt = a.sqrMagnitude > 1e-8f && b.sqrMagnitude > 1e-8f
                                ? Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(a, b), 28f)
                                : Quaternion.identity;
                            lens.localRotation = tilt * lamp.lensRotation;
                            if (lamp.beam) lamp.beam.transform.localRotation = tilt * lamp.beamRotation;
                        }
                        if (lamp.beam)
                        {
                            var beam = lamp.beam.transform;
                            beam.localPosition = lamp.beamRest + beam.parent.InverseTransformVector(offset);
                        }
                    }
                    displaced = offset.sqrMagnitude >= .10f * .10f;
                }
                // A light tap must reach this lens, even when the chassis contact is on the bumper.
                bool directHit = false;
                if (separateHeadlightGlass && lamp.lens.name == "Headlight" && speed >= 3f)
                {
                    var lens = lamp.lens;
                    const float glassReach = .16f;
                    directHit = lens.localBounds.SqrDistance(lens.transform.InverseTransformPoint(point)) <= glassReach * glassReach;
                    // Unity can report only an upper corner of a wall as the strongest box contact.
                    if (!directHit && frontHit && obstacle)
                        directHit = obstacle.Raycast(new Ray(lens.bounds.center, transform.forward), out _, glassReach);
                }
                if (!directHit && !displaced && (speed < 5f || !StruckLens(lamp.lens, .95f))) continue;
                if (lamp.lens.name == "Headlight" && (displaced || speed >= 9f)) lamp.lens.enabled = false;
                if (lamp.broken) continue;
                BreakLamp(lamp);
                if (lamp.lens.name == "Headlight")
                {
                    headlightBreaks++;
                    headlightBreakPosition += lamp.lens.transform.position;
                }
            }
            if (headlightBreaks > 0 && TryGetComponent<VehicleAudio>(out var audio))
                audio.PlayHeadlightBreak(headlightBreakPosition / headlightBreaks, headlightBreaks);
            foreach (var mount in mountsOnDoors) mount.Follow();
            foreach (var part in parts)
            {
                if (part.detached || !part.view || !part.view.gameObject.activeInHierarchy) continue;
                bool shifted = false;
                if (part.support != null)
                {
                    shifted = MountDisplacement(part.support, part.mountVertex) >= .13f;
                }
                float reach = part.small ? .55f : 1.4f;
                if (!shifted && (speed < detachSpeed || Vector3.Distance(part.view.position, point) > reach)) continue;
                GetComponent<VehicleLod>()?.SetBodyDamaged(true);
                part.detached = true;
                var velocity = body ? body.GetPointVelocity(part.view.position) : Vector3.zero;
                part.view.SetParent(null, true);
                var shape = part.view.gameObject.AddComponent<BoxCollider>();
                if (part.small)
                {
                    var bounds = part.view.GetComponent<MeshFilter>().sharedMesh.bounds;
                    shape.center = bounds.center;
                    shape.size = bounds.size;
                }
                var loose = part.view.gameObject.AddComponent<Rigidbody>();
                loose.mass = part.small ? .8f : 8f;
                loose.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                loose.linearVelocity = part.small ? velocity : velocity + direction * speed * .12f + Vector3.up;
                loose.angularVelocity = part.small && body ? body.angularVelocity : new Vector3(2,3,1);
                if (!part.small) continue;
                loose.linearVelocity += transform.right * (Mathf.Sign(transform.InverseTransformPoint(part.view.position).x) * 1.2f);
                if (Application.isPlaying) StartCoroutine(ClearSocket(part, shape));
            }
            foreach (var plate in plates)
                if (!plate.detached && plate.view) StrikePlate(plate, point, speed, crush);
        }
        void PositionEngineEmitter()
        {
            // The engine sits between the cowl and the radiator support even after the hood is torn off.
            if (panelState.bayRear == null || panelState.bayFront == null) return;
            Vector3 rear = transform.InverseTransformPoint(panelState.bayRear.filter.transform.TransformPoint(panelState.bayRear.vertices[bayRearVertex]));
            Vector3 front = transform.InverseTransformPoint(panelState.bayFront.filter.transform.TransformPoint(panelState.bayFront.vertices[bayFrontVertex]));
            Vector3 centre = (rear + front) * .5f;
            EngineHalfLength = Mathf.Max(.06f, (front.z - rear.z) * .45f);
            hoodSmoke.transform.localPosition = centre;
            var shape = hoodSmoke.shape;
            var cowlShift = panelState.bayRear.filter.transform.TransformVector(panelState.bayRear.vertices[bayRearVertex] - panelState.bayRear.rest[bayRearVertex]);
            shape.position = hoodVentPosition + transform.InverseTransformVector(cowlShift) - centre;
        }

        int engineBulletHits;

        internal void HitByBullet(Vector3 point, Vector3 direction)
        {
            if (HasExploded) return;
            // Test only the short path just inside the panel, in the car's local frame.
            var path = new Ray(transform.InverseTransformPoint(point), transform.InverseTransformDirection(direction));
            bool Reaches(Bounds zone) => zone.Contains(path.origin) ||
                (zone.IntersectRay(path, out float distance) && distance >= 0f && distance <= .55f);

            // Right rear quarter, behind the wheel and below the boot lid.
            var tank = new Bounds(new Vector3(useW140Panels ? .62f : .52f, .64f, useW140Panels ? -2.05f : -1.72f),
                new Vector3(.46f, .44f, .5f));
            if (rearEngine) tank = new Bounds(new Vector3(0, .55f, -1.02f), new Vector3(.86f, .34f, .23f));
            if (Reaches(tank))
            {
                Explode(1);
                return;
            }

            if (engineStage is EngineStage.IgnitionPending or EngineStage.Burning) return;
            var engine = new Bounds(new Vector3(0f, .64f, useW140Panels ? 1.65f : 1.42f),
                new Vector3(1.05f, .64f, useW140Panels ? 1.24f : 1.04f));
            if (audi80) engine = new Bounds(new Vector3(0, .54f, 1.51f), new Vector3(.81f, .52f, .90f));
            if (zj) engine = new Bounds(new Vector3(0, .73f, 1.33f), new Vector3(.94f, .49f, 1.06f));
            if (transform.Find("LC80")) engine = new Bounds(new Vector3(0, .865f, 1.425f), new Vector3(.9f, .55f, 1.16f));
            if (rearEngine) engine = new Bounds(new Vector3(0, .54f, -1.53f), new Vector3(.77f, .61f, .65f));
            if (!Reaches(engine) || ++engineBulletHits < 3) return;
            Prepare();
            UpdateEngineDamage(IgnitionDamage / 6f);
        }

        internal void UpdateEngineDamage(float additional)
        {
            if (HasExploded || additional <= 0f || engineStage == EngineStage.Burning) return;
            engineDamage = Mathf.Min(IgnitionDamage, engineDamage + additional);
            if (TryGetComponent<VehicleController>(out var car)) car.ApplyEngineDamage(engineDamage);
            var stage = engineDamage >= IgnitionDamage ? EngineStage.IgnitionPending : engineDamage >= .30f ? EngineStage.BlackSmoke :
                engineDamage >= .12f ? EngineStage.Smoking :
                engineDamage >= .04f ? EngineStage.Wisp : EngineStage.Clear;
            // A second impact that damages the engine starts a fresh smoke interval.
            if (stage == EngineStage.IgnitionPending) smokeElapsed = -1f;
            if (stage == engineStage) return;
            engineStage = stage;
            if (!hoodSmoke)
            {
                hoodSmoke = HoodSmoke.Create(transform, hoodVentPosition, out smokeMaterial);
                PositionEngineEmitter();
            }
            HoodSmoke.SetSeverity(hoodSmoke, stage == EngineStage.BlackSmoke || stage == EngineStage.IgnitionPending,
                stage == EngineStage.IgnitionPending, moderate: stage == EngineStage.Smoking);
        }

        void HeatWindows(float percent, float dt)
        {
            // Same longitudinal flame front as ParkingPlume.compute, in the car's local space.
            float rearEdge = Mathf.Lerp(1.1f, -2.26f, Mathf.InverseLerp(10f, 100f, percent));
            foreach (var window in glass)
            {
                var pane = window.pane;
                if (window.fallAt > 0 || !pane || !pane.enabled || !pane.gameObject.activeInHierarchy) continue;
                var bounds = pane.bounds;
                Vector3 local = transform.InverseTransformPoint(bounds.center);
                float heat = pane.name == "Glass_Windshield" ? Mathf.InverseLerp(3f, 8f, percent)
                    : Mathf.Clamp01((local.z + .24f - rearEdge) / .2f) * Mathf.InverseLerp(10f, 17f, percent);
                heat *= 1f - Mathf.InverseLerp(1f, 1.75f, Mathf.Abs(local.x));
                window.heat = Mathf.Max(0f, window.heat + dt * (heat > 0f ? heat : -.7f));
                if (window.heat < .55f + .12f * Mathf.Clamp(local.x, -1f, 1f)) continue;
                if (TypeOfGlass(pane) == GlassType.Tempered)
                {
                    DamageGlass(window, bounds.center, (bounds.center - transform.position).normalized, 6f);
                    if (TryGetComponent<VehicleAudio>(out var audio)) audio.PlayWindowBreak(bounds.center, false, strike: true);
                }
                else DropPane(window, bounds.center, (bounds.center - transform.position).normalized * .72f);
            }
        }

        float blackSmokeAt = float.PositiveInfinity;

        internal bool CanStartFire => !HasExploded && float.IsPositiveInfinity(blackSmokeAt)
            && engineStage != EngineStage.IgnitionPending && engineStage != EngineStage.Burning && BurningPercent <= 0f;

        internal void StartFire()
        {
            if (!CanStartFire) return;
            Prepare();
            if (engineStage == EngineStage.Clear) UpdateEngineDamage(.04f);
            blackSmokeAt = Time.time + 3f;
        }

        void LateUpdate()
        {
            FlushPanelNormals();
            AdvanceGlass();
            if (hoodSmoke && !HasExploded)
            {
                // Script reload preserves the emitter but can discard its managed scratch buffer.
                hoodParticles ??= new ParticleSystem.Particle[hoodSmoke.main.maxParticles];
                HoodSmoke.GuideOverCabin(hoodSmoke, hoodParticles);
            }

            if (!HasExploded && chainReaction.IsDue(Time.time))
            {
                if (TryGetComponent<CarFirePreview>(out var preview)) preview.Explode();
                else Explode(Random.Range(0, 2));
                return;
            }
            if (!float.IsPositiveInfinity(blackSmokeAt))
            {
                if (HasExploded || BurningPercent > 0f || engineStage == EngineStage.IgnitionPending || engineStage == EngineStage.Burning)
                    blackSmokeAt = float.PositiveInfinity;
                else if (Time.time >= blackSmokeAt)
                {
                    blackSmokeAt = float.PositiveInfinity;
                    UpdateEngineDamage(IgnitionDamage);
                }
            }
            if (!HasExploded && (engineStage == EngineStage.Burning || previewFireLevel > 0f))
                HeatWindows(BurningPercent, Time.deltaTime);
            UpdateNearbyFire();
            if (!HasExploded)
            {
                if (engineStage == EngineStage.Burning)
                    TrackFireLevel();
                if (Time.time >= FireExplosionTime)
                {
                    if (TryGetComponent<CarFirePreview>(out var preview)) preview.Explode();
                    else Explode(Random.Range(0,2));
                }
            }
            if (engineStage == EngineStage.Burning && burningFinish && burningFinish.SootPercent < 100)
            {
                burningFinish.SootPercent = Mathf.Max(burningFinish.SootPercent, Mathf.RoundToInt(BurningPercent));
            }
            if (engineStage != EngineStage.IgnitionPending || hoodSmoke.particleCount == 0) return;
            if (smokeElapsed < 0f)
            {
                // The first frame containing smoke must be drawn before we count its duration.
                smokeElapsed = 0f;
                return;
            }
            smokeElapsed += Time.deltaTime;
            if (smokeElapsed < SmokeBeforeFlames) return;
            engineStage = EngineStage.Burning;
            ignitionTime = Time.time;
            burningFinish = GetComponent<VehicleGrime>();
            EngineFire.Ignite(hoodSmoke);
            engineFlames = hoodSmoke.GetComponentInChildren<FireVolume>();
        }

        System.Collections.IEnumerator ClearSocket(Part part, Collider debrisShape)
        {
            // The intact chassis collider still occupies the torn socket. Let the part clear it
            // before enabling car-to-debris contact; ground collisions stay active throughout.
            var chassisShapes = GetComponentsInChildren<Collider>();
            foreach (var c in chassisShapes)
                if (c.enabled && !c.isTrigger && c.attachedRigidbody == body && !(c is WheelCollider))
                    Physics.IgnoreCollision(debrisShape, c);
            yield return new WaitForSeconds(.5f);
            if (!part.detached || !debrisShape) yield break;
            foreach (var c in chassisShapes)
                if (c && c.enabled && !c.isTrigger && c.attachedRigidbody == body && !(c is WheelCollider))
                    Physics.IgnoreCollision(debrisShape, c, false);
        }

        static void RestorePart(Part part)
        {
            if (!part.detached || !part.view) return;
            var rigid = part.view.GetComponent<Rigidbody>();
            if (rigid) { rigid.isKinematic = true; Release(rigid); }
            var collider = part.view.GetComponent<BoxCollider>();
            if (collider) Release(collider);
            part.view.SetParent(part.parent, false);
            part.view.localPosition = part.position;
            part.view.localRotation = part.rotation;
            part.view.localScale = part.scale;
            part.detached = false;
        }

        public void Restore()
        {
            hasPendingNormals = false;
            if (TryGetComponent<VehicleVisuals>(out var views)) views.RestoreTyres();
            chainReaction.Clear();
            if (shockwave) Release(shockwave.gameObject);
            spreadingFires.Remove(this);
            heatExposure = 0f;
            engineFlames = null;
            previewFireLevel = 0f;
            bool wasExploded = HasExploded;
            HasExploded = false;
            if (wasExploded && TryGetComponent<CarFirePreview>(out var wreckFire)) wreckFire.StopWreckFire();
            FireExplosionTime = float.PositiveInfinity;
            ClearLooseBumper();
            foreach (var entry in blastFinishes)
                if (entry.renderer) entry.renderer.sharedMaterials = entry.slots;
            blastFinishes.Clear();
            if (TryGetComponent<VehicleController>(out var vehicle))
            {
                vehicle.EquipmentDisabled = false;
                vehicle.RepairEngine();
            }
            foreach (var entry in blastHousings) if (entry.housing) entry.housing.enabled = entry.visible;
            blastHousings.Clear();
            foreach (var part in hiddenBlastParts) if (part) part.SetActive(true);
            hiddenBlastParts.Clear();
            if (GetComponentInChildren<VehicleAntenna>(true) is { } antenna)
                antenna.transform.localPosition = VehicleAntenna.Mount;
            panelState.damagedTrunk?.Release(true);
            panelState.damagedTrunk = null;
            panelState.damagedHood?.Release(true);
            panelState.damagedHood = null;
            if (burningFinish) burningFinish.SootPercent = 0;
            burningFinish = null;
            blackSmokeAt = float.PositiveInfinity;
            engineDamage = 0f;
            engineBulletHits = 0;
            engineStage = EngineStage.Clear;
            if (hoodSmoke)
            {
                hoodSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                hoodSmoke.gameObject.SetActive(false);
                Release(hoodSmoke.gameObject);
                hoodSmoke = null;
            }
            if (smokeMaterial) { Release(smokeMaterial); smokeMaterial = null; }
            if (TryGetComponent<VehicleInteractions>(out var controls)) controls.RestoreDetachedDoors();
            if(!panelState.prepared) return;
            if (HasE34Front) RestoreE34Front();
            if (snowCover) snowCover.RepairDents();
            bool reattachedWheel = false;
            foreach (var mount in mounts)
            {
                mount.wheel.transform.localPosition = mount.rest;
                if (!mount.wheel.enabled)
                {
                    mount.wheel.enabled = true;
                    reattachedWheel = true;
                }
                mount.visual.gameObject.SetActive(true);
                if (mount.loose) { mount.loose.SetActive(false); Release(mount.loose); mount.loose = null; }
            }
            if (reattachedWheel && vehicle) vehicle.ConfigureWheelSubsteps();
            foreach (var part in parts) RestorePart(part);
            foreach (var mount in mountsOnDoors)
                if (mount.view) mount.view.SetLocalPositionAndRotation(mount.position, mount.rotation);
            foreach (var plate in plates)
            {
                RestorePart(plate);
                if (plate.view) plate.view.SetLocalPositionAndRotation(plate.position, plate.rotation);
                ResetPlateMesh(plate);
            }
            foreach(var panel in panelState.panels)
                if(panel.filter)
                {
                    if (panel.fitting) panel.fitting.localPosition = panel.fittingRest;
                    panel.guard?.Restore();
                    // A pooled car usually completed its trip without a collision.
                    // Its original vertices and normals are already on the GPU.
                    if (!panel.deformed) continue;
                    panel.normalsPending = false;
                    System.Array.Copy(panel.rest, panel.vertices, panel.rest.Length);
                    panel.mesh.vertices=panel.vertices;
                    if(panel.restNormals.Length==panel.vertices.Length) panel.mesh.normals=panel.restNormals;
                    else UpdatePanelNormals(panel);
                    panel.mesh.RecalculateBounds();
                    SetDeformed(panel, false);
                    SceneMeshView.RefreshVertices(panel.mesh, panel.vertices);
                }
            foreach (var lamp in lamps)
            {
                if (!lamp.lens) continue;
                if (lamp.support != null)
                {
                    lamp.lens.transform.localPosition = lamp.lensRest;
                    if (BodyMountedHeadlights)
                    {
                        lamp.lens.transform.localRotation = lamp.lensRotation;
                        if (lamp.beam) lamp.beam.transform.localRotation = lamp.beamRotation;
                    }
                    if (lamp.beam) lamp.beam.transform.localPosition = lamp.beamRest;
                }
                if (lamp.broken && lamp.beam) lamp.beam.enabled = lamp.beamEnabled;
                lamp.lens.enabled = lamp.initiallyVisible;
                lamp.lens.sharedMaterial = lamp.intact;
                lamp.lens.SetPropertyBlock(null);
                lamp.broken = false;
            }
            foreach(var indicator in indicators)
            {
                if(indicator.lens) indicator.lens.enabled=indicator.lensEnabled;
                if(indicator.light) indicator.light.enabled=indicator.lightEnabled;
                indicator.broken=false;
            }
            RestoreGlass();
            GetComponent<VehicleLod>()?.SetBodyDamaged(false);
        }
        GlassDebris GetDebris()
        {
            if(!debris)
            {
                var root=new GameObject("Settled glass · "+name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                debris=root.AddComponent<GlassDebris>();
            }
            return debris;
        }
        void EmitGlass(Bounds bounds,Vector3 point,Vector3 direction,float speed,bool explosion = false)
        {
            GetDebris().Emit(bounds,point,(body?body.linearVelocity:Vector3.zero)+direction*Mathf.Min(speed*.12f,2), explosion);
        }
        static Mesh PanelMesh()
        {
            const int n=8;
            var vertices=new List<Vector3>(); var uv=new List<Vector2>(); var triangles=new List<int>();
            Vector3[] normals={Vector3.forward,Vector3.back,Vector3.right,Vector3.left,Vector3.up,Vector3.down};
            foreach(var normal in normals)
            {
                var u=Vector3.Cross(Mathf.Abs(normal.y)>0.5f?Vector3.forward:Vector3.up,normal);
                var v=Vector3.Cross(normal,u); int start=vertices.Count;
                for(int y=0;y<=n;y++) for(int x=0;x<=n;x++)
                { vertices.Add(normal*0.5f+u*(x/(float)n-0.5f)+v*(y/(float)n-0.5f)); uv.Add(new Vector2(x/(float)n,y/(float)n)); }
                for(int y=0;y<n;y++) for(int x=0;x<n;x++)
                {
                    int a=start+y*(n+1)+x,b=a+1,c=a+n+1,d=c+1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c); triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }
            var mesh=new Mesh{name="Deformable body panel"}; mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        static void Release(Object o) { if(Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        void OnDestroy()
        {
            foreach (var pane in glass) pane.fracture?.Release();
            if (shockwave) Release(shockwave.gameObject);
            ClearLooseBumper();
            panelState.damagedTrunk?.Release(false);
            panelState.damagedHood?.Release(false);
            foreach (var mount in mounts) if (mount.loose) Release(mount.loose);
            foreach(var panel in panelState.panels) { if(panel.filter) panel.filter.sharedMesh=panel.original; if(panel.mesh) Release(panel.mesh); }
            foreach(var part in parts) if(part.detached&&part.view) Release(part.view.gameObject);
            foreach (var plate in plates)
            {
                ResetPlateMesh(plate);
                if (plate.detached && plate.view) Release(plate.view.gameObject);
            }
            if(debris) Release(debris.gameObject);
            if(smokeMaterial) Release(smokeMaterial);
            if(charredMetal) Release(charredMetal);
            if(ownedBrokenLampMaterial) Release(ownedBrokenLampMaterial);
        }
    }
}
