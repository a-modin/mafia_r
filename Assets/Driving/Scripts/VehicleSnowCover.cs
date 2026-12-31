using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class VehicleSnowCover : MonoBehaviour
    {
        [InspectorName("Снежная шапка")] public bool covered = true;
        [SerializeField, HideInInspector] MeshRenderer[] caps;
        [SerializeField] Material powderMaterial;
        [SerializeField] Texture2D wiperContactMap;
        // Project height and longitudinal position into the contact map's V range.
        [SerializeField] Vector3 wiperProjection = new(.70710678f, -.70710678f, .25f);
        MeshRenderer windshieldDrift, windshieldFilm, rearUnderlay;
        internal MeshRenderer RearUnderlay => rearUnderlay;
        Vector4 wipeProgress;
        const int ContactBins = 254; // One timestamp for each painted blade-contact code, 0..253.
        Texture2D glassWipeTimes, coachContactMap;
        float[] lastGlassContact;
        static readonly int WipeTimes = Shader.PropertyToID("_GlassWipeTimes");
        static readonly int GlassClock = Shader.PropertyToID("_GlassSnowClock");
        static readonly int WiperMap = Shader.PropertyToID("_WiperContactMap");
        static readonly int WipeProgress = Shader.PropertyToID("_WipeProgress");
        static readonly int PowderU = Shader.PropertyToID("_GlassPowderU");
        static readonly int PowderV = Shader.PropertyToID("_GlassPowderV");
        static readonly int PowderBounds = Shader.PropertyToID("_GlassPowderBounds");
        static readonly int PowderDiagonalBounds = Shader.PropertyToID("_GlassPowderDiagonalBounds");
        static readonly int WiperU = Shader.PropertyToID("_WiperU");
        static readonly int WiperV = Shader.PropertyToID("_WiperV");
        static readonly int SnowLost = Shader.PropertyToID("_SnowLost");
        const float SnowTrailStartSpeed = 30f / 3.6f;
        const float SnowTrailPeakSpeed = 60f / 3.6f;
        const float ThinLayerAt = .50f;
        enum Layer { Body, GlassDrift, GlassFilm, SideGlass }
        Layer[] layers;
        [System.NonSerialized] bool[] clearedRoofs;
        SettlingMesh[] settling;
        float lastSettle = -1f;
        internal float ThicknessLoss => Mathf.Max(0, lastSettle);

        // Each car owns only the meshes that actually start settling.
        internal SettlingMesh FindSettling(Mesh mesh)
        {
            if (settling != null)
                foreach (var cap in settling)
                    if (cap != null && cap.Instance == mesh) return cap;
            return null;
        }

        internal sealed class SettlingMesh
        {
            readonly MeshFilter filter;
            readonly Mesh original, instance;
            readonly Vector3[] start, startNormals, current, normals;
            readonly List<Vector3> surface = new(), surfaceNormals = new();
            public Vector3[] Points => current;
            public Vector3[] Normals => normals;
            public Mesh Original => original;
            public Mesh Instance => instance;
            Vector3[] dents;
            float thicknessLoss;

            public SettlingMesh(MeshFilter filter)
            {
                this.filter = filter;
                var lod = filter.GetComponentInParent<VehicleLod>();
                original = lod ? lod.FullMesh(filter) : filter.sharedMesh;
                start = original.vertices;
                startNormals = original.normals;
                original.GetUVs(2, surface);
                original.GetUVs(3, surfaceNormals);
                current = new Vector3[start.Length];
                normals = new Vector3[start.Length];
                instance = Instantiate(original);
                instance.MarkDynamic();
                filter.sharedMesh = instance;
            }

            public void SetThicknessLoss(float t)
            {
                thicknessLoss = t;
                bool hasSurface = surface.Count == start.Length && surfaceNormals.Count == start.Length;
                for (int i = 0; i < current.Length; i++)
                {
                    current[i] = hasSurface ? Vector3.LerpUnclamped(start[i], surface[i], t) : start[i];
                    normals[i] = hasSurface ? Vector3.LerpUnclamped(startNormals[i], surfaceNormals[i], t).normalized : startNormals[i];
                    if (dents != null) current[i] += dents[i];
                }
                instance.vertices = current;
                if (dents != null)
                {
                    // Near and distant caps use different subsets of the original vertices.
                    // Keep the normals valid for both after a dent.
                    VehicleMeshNormals.Calculate(current, original, normals);
                }
                instance.normals = normals;
                instance.RecalculateBounds();
                filter.GetComponentInParent<VehicleLod>()?.SnowChanged(filter, instance, current, normals);
                SceneMeshView.RefreshVertices(instance, current);
            }

            public void Bend(Matrix4x4 toCar, System.Func<Vector3, Vector3, Vector3> bend)
            {
                dents ??= new Vector3[start.Length];
                var fromCar = toCar.inverse;
                for (int i = 0; i < dents.Length; i++)
                {
                    var foot = surface.Count == start.Length ? surface[i] : start[i];
                    var bent = bend(toCar.MultiplyPoint3x4(foot), toCar.MultiplyVector(dents[i]));
                    dents[i] = fromCar.MultiplyVector(bent);
                }
                SetThicknessLoss(thicknessLoss);
            }

            public void Repair()
            {
                if (dents == null) return;
                dents = null;
                SetThicknessLoss(thicknessLoss);
            }

            public void Release()
            {
                if (filter) filter.sharedMesh = original;
                if (Application.isPlaying) Destroy(instance); else DestroyImmediate(instance);
            }
        }
        MaterialPropertyBlock finish;
        MeshRenderer[] panels;
        [System.Serializable]
        struct GlassPatternSet
        {
            public string panel;
            // Each sampled offset preserves this pane's covered area as the snow wears off.
            public int[] seeds;
            public float[] residualThresholds;
        }
        [SerializeField, HideInInspector] GlassPatternSet[] glassPatterns;
        static readonly int MaskOffset = Shader.PropertyToID("_GlassMaskOffset");
        static readonly int SideSnowRemaining = Shader.PropertyToID("_SideSnowRemaining");
        float[] sideSnowLost;
        float[] patchThreshold;
        // At this noise threshold the continuous coat has become isolated patches.
        // Calibrated from the area of each pane under the procedural snow mask.
        [SerializeField] bool continuousRearSnow;
        [SerializeField, InspectorName("Снег с заднего стекла сходит вместе с кузовом")]
        bool rearFilmFollowsBody;
        int rearFilm = -1;
        [SerializeField] Vector3 glassThresholds = new(.555f, .557f, .51f); // windscreen, rear, side
        const float GlassClearSeconds = 12f;
        const float GlassFilmWearStart = .25f;
        float glassWear;
        const float MeltSeconds = 2.5f;
        float heatTime;
        float[] heatDelay;
        VehicleDamage damage;
        static readonly int GlassMelt = Shader.PropertyToID("_GlassMelt");
        readonly List<(MeshRenderer pane, int slot, int cap)> heatedGlass = new();
        readonly List<(MeshRenderer copy, int cap)> physicalCaps = new();

        float MeltFor(int i) => Mathf.Clamp01((heatTime - heatDelay[i]) / MeltSeconds);

        // The film stays on the curved pane, even when it shares the roof's erosion mask.
        bool ShedsWithBody(int i) => layers[i] == Layer.Body || (rearFilmFollowsBody && i == rearFilm);

        float LossFor(int i)
        {
            float melt = MeltFor(i);
            if (ShedsWithBody(i))
                return Mathf.Max(melt, Mathf.InverseLerp(ThinLayerAt, 1f, lost));
            if (layers[i] == Layer.GlassDrift) return melt;

            // The last thin dusting belongs to VehicleGlass and its wiper map, not these caps.
            float t = layers[i] == Layer.SideGlass ? glassWear : Mathf.InverseLerp(GlassFilmWearStart, 1f, glassWear);
            float cleared = t < .65f ? patchThreshold[i] * (t / .65f)
                : Mathf.Lerp(patchThreshold[i], 1f, (t - .65f) / .35f);
            return t >= 1f ? 1f : Mathf.Max(melt, cleared);
        }

        Rigidbody body;
        ParticleSystem powder;
        const int StreamCount = 3;
        sealed class RoofSource
        {
            public MeshRenderer cap;
            public Rigidbody section;
            public Vector3[] points;
            public int[] anchors;
        }
        readonly List<RoofSource> roofs = new();
        int nextRoof;
        float gustPhase;
        float lost, emissionRemainder;
        bool traffic;
        bool IsTrafficVehicle => TryGetComponent<TrafficDriver>(out _);
        internal bool StartsWithSnow => isActiveAndEnabled && covered && !IsTrafficVehicle;

        int initialPercent = 100;
        internal int InitialPercent => covered ? initialPercent : 0;
        internal int RemainingPercent => covered ? Mathf.RoundToInt((1f - lost) * 100f) : 0;

        internal void SetInitialPercent(int percent)
        {
            percent = Mathf.Clamp(percent, 0, 100);
            // The arena clears only the two coach roofs. An explicit new snow
            // setting must restore them even if the bumper layer is still at 100%.
            if (percent == InitialPercent && clearedRoofs == null) return;
            clearedRoofs = null;
            SetRemainingPercent(percent);
        }

        internal void SetRemainingPercent(int percent)
        {
            percent = Mathf.Clamp(percent, 0, 100);
            covered = percent > 0;
            initialPercent = covered ? percent : 100;
            lost = (100 - initialPercent) * .01f;
            glassWear = Mathf.InverseLerp(ThinLayerAt, 1f, lost);
            if (layers != null) ApplyInitialSnow();
        }

        void ApplyInitialSnow()
        {
            // Moving the editor slider back can restore the full drift.
            lastSettle = -1f;
            SettleCaps(Mathf.Clamp01(lost / ThinLayerAt));
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap) continue;
                cap.GetPropertyBlock(finish);
                finish.SetFloat(SnowLost, LossFor(i));
                if (cap == windshieldFilm) SetWipeProperties(cap);
                cap.SetPropertyBlock(finish);
            }
            UpdateVisibility();
        }

        void OnEnable()
        {
            if (caps == null) return;
            traffic = IsTrafficVehicle;
            damage = GetComponent<VehicleDamage>();
            heatDelay = new float[caps.Length];
            heatedGlass.Clear();
            panels = new MeshRenderer[caps.Length];
            patchThreshold = new float[caps.Length];
            layers = new Layer[caps.Length];
            if (sideSnowLost?.Length != caps.Length) sideSnowLost = new float[caps.Length];
            body = GetComponent<Rigidbody>();
            finish ??= new MaterialPropertyBlock();
            var patternRandom = new System.Random(GetInstanceID());
            int rearDrift = -1;
            rearFilm = -1;
            float rearSnowSeed = 1f + Mathf.Repeat(GetInstanceID() * .137f, 61f);
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap) continue;
                panels[i] = cap.transform.parent.GetComponent<MeshRenderer>();
                string panelName = cap.transform.parent.name;
                float frontToRear = Mathf.InverseLerp(1.4f, -1.5f, transform.InverseTransformPoint(cap.bounds.center).z);
                heatDelay[i] = MeltSeconds * frontToRear;
                bool endGlass = panelName == "Glass_Windshield" || panelName == "Glass_Rear";
                layers[i] = cap.name.StartsWith("Contact snow ", System.StringComparison.Ordinal) ? Layer.GlassFilm
                    : endGlass ? Layer.GlassDrift
                    : panelName.StartsWith("Glass_", System.StringComparison.Ordinal) ? Layer.SideGlass : Layer.Body;
                if (panelName == "Glass_Rear" && layers[i] == Layer.GlassFilm) rearFilm = i;
                patchThreshold[i] = layers[i] == Layer.GlassDrift ? 1f : panelName switch
                {
                    "Glass_Windshield" => glassThresholds.x,
                    "Glass_Rear" => glassThresholds.y,
                    _ when layers[i] == Layer.SideGlass => glassThresholds.z,
                    _ => 1f
                };
                cap.GetPropertyBlock(finish);
                // Shift the erosion field once per car, keeping adjacent panels
                // continuous and leaving the calibrated glass patterns untouched.
                if (ShedsWithBody(i))
                    finish.SetVector("_BodySnowOffset", new Vector4(rearSnowSeed, rearSnowSeed * .43f, rearSnowSeed * .79f, 0));
                else if (patchThreshold[i] < 1f && glassPatterns != null)
                {
                    foreach (var set in glassPatterns)
                    {
                        if (set.panel != panelName || set.seeds == null || set.seeds.Length == 0) continue;
                        int variant = patternRandom.Next(set.seeds.Length);
                        int seed = set.seeds[variant];
                        if (set.residualThresholds?.Length == set.seeds.Length)
                            patchThreshold[i] = set.residualThresholds[variant];
                        // A small continuous shift also distinguishes cars that pick the same sample.
                        float jitter = ((float)patternRandom.NextDouble() - .5f) * .004f;
                        finish.SetVector(MaskOffset, new Vector4(
                            (seed * 71 % 193) * .037f + jitter, (seed * 103 % 181) * .043f, (seed * 43 % 197) * .031f, 0));
                        break;
                    }
                }
                // Keep more of the rear pane covered for every calibrated pattern.
                if (i == rearFilm && !rearFilmFollowsBody)
                    patchThreshold[i] = Mathf.Max(0f, patchThreshold[i] - .04f);
                if (layers[i] == Layer.SideGlass) finish.SetFloat(SideSnowRemaining, 1f - sideSnowLost[i]);
                if (panelName == "Glass_Rear")
                {
                    if (layers[i] == Layer.GlassDrift) rearDrift = i;
                    finish.SetFloat("_RearSnowSeed", continuousRearSnow ? 0f : rearSnowSeed);
                    // Keep the film against the curved pane as the thicker cap sinks through it.
                    if (continuousRearSnow && layers[i] == Layer.GlassFilm) rearUnderlay = cap;
                }
                finish.SetFloat("_PanelSpace", 1f);
                finish.SetFloat(SnowLost, LossFor(i));
                if (panelName == "Glass_Windshield" && wiperContactMap)
                {
                    if (layers[i] == Layer.GlassDrift) windshieldDrift = cap;
                    else windshieldFilm = cap;
                    // Project the current snow surface into the same car-local plane as the rubber lips.
                    SetContactProjection(cap.transform);
                    SetWipeProperties(cap);
                }
                cap.SetPropertyBlock(finish);
                if (panels[i] && (layers[i] == Layer.SideGlass || layers[i] == Layer.GlassFilm))
                    BindGlassPowder(panels[i], layers[i] == Layer.SideGlass, i);
                if (Application.isPlaying && cap == windshieldFilm && panels[i] && wiperContactMap)
                    BindGlassWipeTimes(panels[i]);
            }
            // Some cars have just the drift. Project fresh snow on the real pane even without a contact film.
            if (rearDrift >= 0 && rearFilm < 0 && panels[rearDrift])
                BindGlassPowder(panels[rearDrift], false, rearDrift);
            // The coach has two upright panes. Fresh flakes are independent
            // of the roof slider and use the same exposure clock as the cars.
            if (Application.IsPlaying(gameObject) && TryGetComponent<IkarusEquipment>(out _))
            {
                if (!coachContactMap) coachContactMap = IkarusWipers.ContactMap();
                BindCoachWindshield("Windshield L");
                BindCoachWindshield("Windshield R");
            }
            if (initialPercent < 100 && settling == null) ApplyInitialSnow();
            else UpdateVisibility();
        }

        void BindCoachWindshield(string paneName)
        {
            var pane = transform.Find(paneName).GetComponent<MeshRenderer>();
            BindGlassPowder(pane, false, -1);
            BindGlassWipeTimes(pane);
        }

        void BindGlassPowder(MeshRenderer pane, bool side, int cap)
        {
            var toCar = transform.worldToLocalMatrix * pane.transform.localToWorldMatrix;
            Vector4 u = toCar.GetRow(side ? 2 : 0);
            Vector4 v = toCar.GetRow(1);
            if (!side && cap >= 0)
            {
                // Project along the slope of the front or rear glass in car-local metres.
                float towardsRear = pane.name == "Glass_Windshield" ? -1f : 1f;
                v = (v + towardsRear * toCar.GetRow(2)) * .70710678f;
            }
            // Offset the grain without moving it when the car or its doors move.
            u.w += (GetInstanceID() % 179) * .017f + toCar.m03;
            var filter = pane.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable) return;

            // Eight support lines follow the tapered corners as well as the lower seal.
            var minimum = Vector4.one * float.PositiveInfinity;
            var maximum = Vector4.one * float.NegativeInfinity;
            foreach (var point in filter.sharedMesh.vertices)
            {
                var position = new Vector4(point.x, point.y, point.z, 1);
                float x = Vector4.Dot(u, position), y = Vector4.Dot(v, position);
                var distances = new Vector4(x, y, x+y, x-y);
                minimum = Vector4.Min(minimum, distances);
                maximum = Vector4.Max(maximum, distances);
            }
            var materials = pane.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                if (!materials[slot] || !materials[slot].HasProperty(PowderU)) continue;
                pane.GetPropertyBlock(finish, slot);
                if (cap >= 0) heatedGlass.Add((pane, slot, cap));
                finish.SetFloat(GlassMelt, cap >= 0 ? MeltFor(cap) : 0f);
                finish.SetVector(PowderU, u);
                finish.SetVector(PowderV, v);
                finish.SetVector(PowderBounds, new Vector4(minimum.x, minimum.y, maximum.x, maximum.y));
                finish.SetVector(PowderDiagonalBounds, new Vector4(minimum.z, minimum.w, maximum.z, maximum.w));
                pane.SetPropertyBlock(finish, slot);
            }
        }

        void SetContactProjection(Transform panel)
        {
            var toCar = transform.worldToLocalMatrix * panel.localToWorldMatrix;
            var u = .5f * toCar.GetRow(0);
            var v = wiperProjection.x * toCar.GetRow(1) + wiperProjection.y * toCar.GetRow(2);
            u.w += .5f;
            v.w += wiperProjection.z;
            finish.SetVector(WiperU, u);
            finish.SetVector(WiperV, v);
            finish.SetTexture(WiperMap, wiperContactMap);
        }

        void BindGlassWipeTimes(MeshRenderer pane)
        {
            if (!glassWipeTimes)
            {
                lastGlassContact = new float[ContactBins];
                glassWipeTimes = new Texture2D(ContactBins, 1, TextureFormat.RFloat, false, true)
                {
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                    name = "Windshield blade contact times"
                };
                glassWipeTimes.SetPixelData(lastGlassContact, 0);
                glassWipeTimes.Apply(false);
            }
            var materials = pane.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                if (!materials[slot] || !materials[slot].HasProperty(WipeTimes)) continue;
                pane.GetPropertyBlock(finish, slot);
                if (coachContactMap)
                {
                    var toBus = transform.worldToLocalMatrix * pane.transform.localToWorldMatrix;
                    IkarusWipers.Projection(toBus, pane.name == "Windshield L", out var u, out var v);
                    finish.SetVector(WiperU, u);
                    finish.SetVector(WiperV, v);
                    finish.SetTexture(WiperMap, coachContactMap);
                }
                else SetContactProjection(pane.transform);
                finish.SetTexture(WipeTimes, glassWipeTimes);
                pane.SetPropertyBlock(finish, slot);
            }
        }

        internal void ClearGlassFlecks(float from, float to)
        {
            if (!glassWipeTimes) return;
            float exposure = Shader.GetGlobalFloat(GlassClock);
            int first = Mathf.RoundToInt(from * (ContactBins - 1));
            int last = Mathf.RoundToInt(to * (ContactBins - 1));
            bool changed = false;
            for (int i = first; i <= last; i++)
            {
                if (lastGlassContact[i] == exposure) continue;
                lastGlassContact[i] = exposure;
                changed = true;
            }
            if (!changed) return;
            glassWipeTimes.SetPixelData(lastGlassContact, 0);
            glassWipeTimes.Apply(false);
        }

        internal void WipeWindshield(int pass, float outwardPose)
        {
            if (!covered || traffic || !wiperContactMap) return;
            // Codes 0..253 store first contact. 255 marks glass beyond both blades.
            float threshold = (253f * outwardPose + .5f) / 255f;
            if (threshold <= wipeProgress[pass]) return;
            wipeProgress[pass] = threshold;
            ApplyWipe(windshieldDrift);
            ApplyWipe(windshieldFilm);
        }

        void SetWipeProperties(MeshRenderer cap)
        {
            var progress = wipeProgress;
            // Before the drift settles, expose the contact film only behind the blade.
            progress.w = cap == windshieldFilm && lost < ThinLayerAt ? 1f : 0f;
            if (cap == windshieldDrift) progress.z = progress.x;
            finish.SetVector(WipeProgress, progress);
        }

        void ApplyWipe(MeshRenderer cap)
        {
            if (!cap) return;
            cap.GetPropertyBlock(finish);
            SetWipeProperties(cap);
            cap.SetPropertyBlock(finish);
        }

        internal void OnDoorLatched(Transform door)
        {
            if (!covered || traffic || layers == null) return;
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (layers[i] != Layer.SideGlass || !cap || !panels[i] || !panels[i].enabled ||
                    !cap.gameObject.activeInHierarchy || !cap.transform.IsChildOf(door)) continue;
                float before = 1f - sideSnowLost[i];
                float remaining = before * (1f - LossFor(i));
                if (remaining <= 0f) continue;
                float after = before * .5f;
                if (after < .01f) after = 0f;
                sideSnowLost[i] = 1f - after;
                cap.GetPropertyBlock(finish);
                finish.SetFloat(SideSnowRemaining, after);
                cap.SetPropertyBlock(finish);
                cap.enabled = after > 0f;
                if (powderMaterial) DropWindowSnow(cap, remaining);
            }
        }

        void DropWindowSnow(MeshRenderer cap, float remaining)
        {
            var mesh = cap.GetComponent<MeshFilter>().sharedMesh;
            var points = mesh.vertices;
            var heights = mesh.uv2;
            var triangles = mesh.triangles;
            var outward = transform.right * Mathf.Sign(transform.InverseTransformPoint(cap.bounds.center).x);
            var burst = new GameObject("Снег с двери");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(burst, gameObject.scene);
            burst.layer = gameObject.layer;
            burst.transform.SetPositionAndRotation(cap.bounds.center, Quaternion.identity);
            var flakes = burst.AddComponent<ParticleSystem>();
            flakes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flakes.main;
            main.loop = false;
            main.duration = .1f;
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = flakes.emission;
            emission.enabled = false;
            var shape = flakes.shape;
            shape.enabled = false;
            var collision = flakes.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.enableDynamicColliders = false;
            collision.lifetimeLoss = 1f;
            var renderer = flakes.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = powderMaterial;
            renderer.minParticleSize = .0025f;
            flakes.Play();

            int count = Mathf.CeilToInt(remaining * 42f);
            for (int i = 0; i < count; i++)
            {
                int tri = 3 * Random.Range(0, triangles.Length / 3);
                int a = triangles[tri], b = triangles[tri + 1], c = triangles[tri + 2];
                // Start near the snowy upper or lower edge of the pane.
                bool upper = Random.value < .3f;
                int edge = a;
                if (upper ? heights[b].x > heights[edge].x : heights[b].x < heights[edge].x) edge = b;
                if (upper ? heights[c].x > heights[edge].x : heights[c].x < heights[edge].x) edge = c;
                var point = Vector3.Lerp(points[edge], Vector3.Lerp(points[b], points[c], Random.value), Random.value * remaining * .3f);
                flakes.Emit(new ParticleSystem.EmitParams {
                    position = cap.transform.TransformPoint(point) + outward * .045f,
                    velocity = (body ? body.GetPointVelocity(cap.bounds.center) : Vector3.zero)
                        + outward * Random.Range(.65f, 1.35f) + transform.forward * Random.Range(-.35f, .35f)
                        + Vector3.down * Random.Range(.15f, .7f),
                    startSize = Random.Range(.055f, .11f), startLifetime = 1.4f, startColor = Color.white
                }, 1);
            }
        }

        void FixedUpdate()
        {
            if (Application.IsPlaying(gameObject) && covered && !traffic && body && !body.isKinematic && heatTime < 2f * MeltSeconds && glassWear < 1f)
                ShedSnow(body.linearVelocity, Time.fixedDeltaTime);
        }

        internal void BendPanel(Transform panel, VehicleDamage.PanelPart part, VehicleDamage.EndCrush impact)
        {
            if (!covered || traffic || caps == null) return;
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap || cap.transform.parent != panel) continue;
                // The main Body cap sits on the roof. Only its bumper strip follows a bumper dent.
                if (part != VehicleDamage.PanelPart.Hood && part != VehicleDamage.PanelPart.Trunk && !cap.name.StartsWith("Bumper snow ", System.StringComparison.Ordinal)) continue;
                settling ??= new SettlingMesh[caps.Length];
                settling[i] ??= new SettlingMesh(cap.GetComponent<MeshFilter>());
                settling[i].Bend(transform.worldToLocalMatrix * cap.transform.localToWorldMatrix,
                    (foot, previous) => impact.Bend(part, foot, previous));
            }
        }

        internal SettlingMesh BumperOn(Transform section)
        {
            if (caps == null) return null;
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap || cap.transform.parent.parent != section ||
                    !cap.name.StartsWith("Bumper snow ", System.StringComparison.Ordinal)) continue;
                settling ??= new SettlingMesh[caps.Length];
                return settling[i] ??= new SettlingMesh(cap.GetComponent<MeshFilter>());
            }
            return null;
        }

        internal void RepairDents()
        {
            physicalCaps.Clear();
            if (settling != null)
                foreach (var mesh in settling) mesh?.Repair();
        }

        void SettleCaps(float settle)
        {
            if (settle <= lastSettle || (settle - lastSettle < .012f && settle < 1f)) return;
            settling ??= new SettlingMesh[caps.Length];
            for (int i = 0; i < caps.Length; i++)
            {
                // The thick glass caps share their rim with the roof and bonnet.
                // Lower them together, then leave the contact film on the pane.
                if (!caps[i] || (layers[i] != Layer.Body && layers[i] != Layer.GlassDrift)) continue;
                if (settle >= 1f && layers[i] == Layer.GlassDrift) continue;
                var filter = caps[i].GetComponent<MeshFilter>();
                if (!filter.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2)) continue;
                settling[i] ??= new SettlingMesh(filter);
                settling[i].SetThicknessLoss(settle);
            }
            lastSettle = settle;
        }

        internal void ShedSnow(Vector3 velocity, float dt)
        {
            var travel = Vector3.ProjectOnPlane(velocity, Vector3.up);
            float speed = travel.magnitude;
            if (dt <= 0f || speed < .1f || glassWear >= 1f) return;
            float glassTime = dt;
            bool hadDrift = lost < ThinLayerAt;
            bool sheddingBody = lost < 1f;
            if (sheddingBody)
            {
                if (speed < SnowTrailStartSpeed) return;
                float capRate = Mathf.Min(speed / 48f, 1f / 6.4f);
                float capTime = Mathf.Min(dt, Mathf.Max(0f, ThinLayerAt - lost) / capRate);
                float afterCap = lost + capTime * capRate;
                float filmRate = capRate / 6f;
                float filmTime = Mathf.Min(dt - capTime, (1f - afterCap) / filmRate);
                float particlesPerSecond = Mathf.Lerp(140f, 1250f, Mathf.InverseLerp(SnowTrailStartSpeed, SnowTrailPeakSpeed, speed));
                emissionRemainder += (capTime + filmTime / 6f) * particlesPerSecond * Mathf.Lerp(1f, .3f, lost);
                lost = Mathf.Min(1f, afterCap + filmTime * filmRate);
                SettleCaps(Mathf.Clamp01(lost / ThinLayerAt));
                glassTime -= capTime + filmTime;
            }
            if (lost >= 1f && glassTime > 0f)
            {
                glassWear = Mathf.Min(1f, glassWear + glassTime * Mathf.Clamp01(speed / SnowTrailStartSpeed) / GlassClearSeconds);
            }
            if (hadDrift && lost >= ThinLayerAt) ApplyWipe(windshieldFilm);
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap || (ShedsWithBody(i) ? !sheddingBody : glassWear <= 0f)) continue;
                cap.GetPropertyBlock(finish);
                finish.SetFloat(SnowLost, LossFor(i));
                if (cap == windshieldFilm) SetWipeProperties(cap);
                cap.SetPropertyBlock(finish);
            }
            int count = Mathf.FloorToInt(emissionRemainder);
            emissionRemainder -= count;
            if (count > 0 && powderMaterial) EmitPowder(travel / speed, speed, count, dt);
            if (lost >= 1f && powder)
            {
                // Detached world-space particles finish falling even after the car leaves.
                powder.transform.SetParent(null, true);
                var main = powder.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                powder.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                powder = null;
            }
        }

        // Sample in car space because the two imported models have different mesh axes.
        // Store vertex indices so each stream follows the roof as the snow cap settles.
        void FindRoofAnchors()
        {
            roofs.Clear();
            var bus = GetComponent<ArticulatedBus>();
            nextRoof = 0;
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap || layers[i] != Layer.Body || cap.transform.parent.name != "Body" ||
                    !cap.name.StartsWith("Снег · ", System.StringComparison.Ordinal)) continue;
                var source = new RoofSource {
                    cap = cap,
                    section = cap.GetComponentInParent<Rigidbody>(),
                    points = settling?[i]?.Points ?? cap.GetComponent<MeshFilter>().sharedMesh.vertices
                };
                roofs.Add(source);
                var roofPoints = source.points;
                // The long trailer needs a second row at the trailing lip.
                bool trailer = bus && source.section == bus.trailer;
                var roofAnchors = source.anchors = new int[StreamCount * (trailer ? 3 : 2)];
                var section = source.section ? source.section.transform : transform;
                var toCar = section.worldToLocalMatrix * cap.transform.localToWorldMatrix;
                var bounds = new Bounds(toCar.MultiplyPoint3x4(roofPoints[0]), Vector3.zero);
                foreach (var point in roofPoints) bounds.Encapsulate(toCar.MultiplyPoint3x4(point));
                for (int j = 0; j < roofAnchors.Length; j++)
                {
                    float lane = j % StreamCount - 1;
                    float along = j >= 2 * StreamCount ? -.94f : j < StreamCount ? -.38f : .38f;
                    var target = bounds.center + Vector3.Scale(bounds.extents, new Vector3(.72f * lane, 1f, along));
                    float nearest = float.PositiveInfinity;
                    for (int k = 0; k < roofPoints.Length; k++)
                    {
                        float distance = (toCar.MultiplyPoint3x4(roofPoints[k]) - target).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        roofAnchors[j] = k;
                    }
                }
            }
        }

        void EmitPowder(Vector3 direction, float speed, int count, float dt)
        {
            if (!powder)
            {
                var plume = new GameObject("Сдуваемый снег");
                plume.layer = gameObject.layer;
                plume.transform.SetParent(transform, false);
                powder = plume.AddComponent<ParticleSystem>();
                powder.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = powder.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 1536;
                main.gravityModifier = .14f;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                // Windblown snow expires in flight. Only the snowbank system places ground deposits.
                var collision = powder.collision;
                collision.enabled = false;
                var emission = powder.emission;
                emission.enabled = false;
                var shape = powder.shape;
                shape.enabled = false;
                var renderer = plume.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 3.6f;
                renderer.velocityScale = .035f;
                renderer.sharedMaterial = powderMaterial;
                renderer.minParticleSize = 0f;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                var fade = powder.colorOverLifetime;
                fade.enabled = true;
                var mist = new Gradient();
                mist.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.84f, .10f), new GradientAlphaKey(.68f, .48f), new GradientAlphaKey(0f, 1f) });
                fade.color = mist;
                powder.Play();
                FindRoofAnchors();
            }
            if (roofs.Count == 0) return;
            int bank = Vector3.Dot(direction, transform.forward) >= 0f ? 0 : StreamCount;
            // Keep the density of a normal car's plume on each roof.
            count *= roofs.Count;
            float trailSpeed = Mathf.Min(speed, SnowTrailPeakSpeed);
            float airSpeed = Mathf.Min(.70f * trailSpeed + .45f, 12f);
            float lifetime = Mathf.Clamp((2.5f + .30f * trailSpeed) / airSpeed, .52f, 1.3f);
            if (lost >= ThinLayerAt) lifetime *= .55f;
            float phaseStep = dt * Mathf.Lerp(3f, 7f, Mathf.Clamp01(speed / 15f));
            for (int i = 0; i < count; i++)
            {
                // Alternate grains, even in frames with a single particle left.
                var roof = roofs[nextRoof];
                nextRoof = (nextRoof + 1) % roofs.Count;
                if (!roof.cap || !roof.cap.enabled) continue;
                int lane = Random.Range(0, StreamCount);
                float fraction = (i + Random.value) / count;
                float phase = gustPhase + phaseStep * fraction + .85f * lane;
                float curl = Mathf.Sin(phase) + .28f * Mathf.Sin(phase * 1.67f + lane);
                // Neighbouring grains share a gust. Small differences fray the edges.
                int row = bank;
                if (row == 0 && roof.anchors.Length > 2 * StreamCount && Random.value < .72f)
                    row = 2 * StreamCount;
                var origin = roof.cap.transform.TransformPoint(roof.points[roof.anchors[row + lane]]);
                var motion = direction * speed;
                var wind = direction;
                if (roof.section && roof.section != body)
                {
                    // A turning trailer can travel sideways relative to the tractor.
                    var trailerMotion = Vector3.ProjectOnPlane(roof.section.GetPointVelocity(origin), Vector3.up);
                    if (trailerMotion.sqrMagnitude > .01f)
                    {
                        motion = trailerMotion;
                        wind = motion.normalized;
                    }
                }
                var sideways = Vector3.Cross(Vector3.up, wind);
                origin -= motion * (dt * (1f - fraction));
                origin += sideways * (.10f * curl + Random.Range(-.06f, .06f));
                bool grain = Random.value < .48f;
                var flake = new ParticleSystem.EmitParams {
                    position = origin + Vector3.up * Random.Range(.025f, .065f),
                    velocity = motion - wind * (airSpeed * Random.Range(.94f, 1.06f))
                               + sideways * (.42f * curl + Random.Range(-.14f, .14f))
                               + Vector3.up * (.30f + .18f * Mathf.Cos(phase) + Random.Range(-.1f, .1f)),
                    startColor = new Color(1f, 1f, 1f, grain ? .50f : .29f),
                    startSize = grain ? Random.Range(.030f, .060f) : Random.Range(.13f, .23f),
                    startLifetime = lifetime * Random.Range(.84f, 1.16f)
                };
                powder.Emit(flake, 1);
            }
            gustPhase += phaseStep;
        }

        internal void BindPhysicalSnow(Transform source, Transform copy)
        {
            if (caps == null || !isActiveAndEnabled) return;
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap || cap.transform.parent != source) continue;
                var child = copy.Find(cap.name);
                if (!child || !child.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                cap.GetPropertyBlock(finish);
                renderer.SetPropertyBlock(finish);
                renderer.enabled = cap.enabled;
                physicalCaps.Add((renderer, i));
            }
        }

        void MeltSnow(float percent, float dt)
        {
            if (percent <= 0f || heatTime >= 2f * MeltSeconds) return;
            heatTime = Mathf.Min(2f * MeltSeconds, heatTime + dt * Mathf.Lerp(.85f, 1.5f, percent / 100f));
            for (int i = 0; i < caps.Length; i++)
            {
                var cap = caps[i];
                if (!cap) continue;
                cap.GetPropertyBlock(finish);
                finish.SetFloat(SnowLost, LossFor(i));
                cap.SetPropertyBlock(finish);
            }
            foreach (var (pane, slot, cap) in heatedGlass)
            {
                pane.GetPropertyBlock(finish, slot);
                finish.SetFloat(GlassMelt, MeltFor(cap));
                pane.SetPropertyBlock(finish, slot);
            }
            for (int i = physicalCaps.Count - 1; i >= 0; i--)
            {
                var (copy, cap) = physicalCaps[i];
                if (!copy || (copy.transform.position - caps[cap].transform.position).sqrMagnitude > 9f)
                {
                    physicalCaps.RemoveAt(i);
                    continue;
                }
                copy.GetPropertyBlock(finish);
                finish.SetFloat(SnowLost, LossFor(cap));
                copy.SetPropertyBlock(finish);
                if (MeltFor(cap) >= 1f) copy.enabled = false;
            }
        }

        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureVehicleSnow = DriveMainTrace.Measure(MainPart.VehicleSnow);
#endif
            // OnEnable already disables parked snow caps on every traffic spawn.
            if (traffic) return;
            if (Application.IsPlaying(gameObject) && covered && panels != null && damage)
                MeltSnow(damage.BurningPercent, Time.deltaTime);
            UpdateVisibility();
        }

        internal void ClearRoof()
        {
            // Keep the coach's mirror and bumper deposits separate from both roofs.
            clearedRoofs = System.Array.ConvertAll(caps, cap => cap && cap.name == "Снег · Body");
            UpdateVisibility();
        }

        void UpdateVisibility()
        {
            if (panels == null) return;
            for (int i = 0; i < panels.Length; i++)
            {
                // Broken glass keeps its transform but disables the pane renderer.
                bool layerVisible = layers[i] switch
                {
                    Layer.SideGlass => sideSnowLost[i] < 1f && LossFor(i) < 1f,
                    Layer.GlassDrift => lost < ThinLayerAt,
                    Layer.GlassFilm => (lost >= ThinLayerAt || caps[i] == rearUnderlay ||
                        (caps[i] == windshieldFilm && wipeProgress.x > 0f)) && LossFor(i) < 1f,
                    _ => LossFor(i) < 1f
                };
                bool visible = covered && !traffic && MeltFor(i) < 1f && layerVisible && panels[i] && panels[i].enabled;
                if (clearedRoofs?.Length == caps.Length && clearedRoofs[i]) visible = false;
                if (caps[i] && caps[i].enabled != visible) caps[i].enabled = visible;
            }
        }

        void OnDestroy()
        {
            if (glassWipeTimes) Destroy(glassWipeTimes);
            if (coachContactMap) Destroy(coachContactMap);
            if (settling != null)
                foreach (var mesh in settling) mesh?.Release();
        }

        void OnDisable()
        {
            if (caps == null) return;
            foreach (var cap in caps)
                if (cap) cap.enabled = false;
        }
    }
}
