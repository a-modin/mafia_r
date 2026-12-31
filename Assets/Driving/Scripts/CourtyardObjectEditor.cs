using System;
using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    [RequireComponent(typeof(TopDownCamera), typeof(Camera))]
    public sealed partial class CourtyardObjectEditor : MonoBehaviour
    {
        // Keep existing IDs stable in saved layouts.
        internal enum Model { Bench, Dome, Sandbox, Slide, Tree, Car, StreetLamp, House, Swing, Kiosk, RuinedWall, FireCube, Substation, Dumpster, Gopnik, Woman, Crate, Grandmother, MetalGarage, ShellGarage, Lilac, Spruce, YoungWoman, LargeSpruce, ElderlyMan, GopnikFriend, Dog, FsbOfficer, FsbCoat, BlackDog, Pigeon, HockeyRink, TrafficLight, VAZFullTyre, VAZHalfTyre, IkarusFullTyre, IkarusHalfTyre, Linden, Rowan, NewYearSpruce, PhoneBooth, OpenPhoneBooth, Fence }
        internal enum Tool { Select, Place, StartPoint, Move, Rotate, Scatter, Destination }

        [Serializable]
        sealed class Item
        {
            public string original, source, copyId;
            [NonSerialized] public object undoIdentity;
            public int houseNumber, paintIndex;
            public bool hasPaint;
            // Older layouts inherit each car's own scene or prefab setting.
            public bool hasSnowCover, snowCovered;
            public int snowPercent;
            public bool hasBusSlush;
            public int busSlushPercent;
            public float plantScale;
            public bool hasGrime;
            public int grimePercent;
            public VehicleWindowTint windowTint;
            public bool hasVehicleSetup, engineRunning;
            public bool hasHeadlightSetting, headlightsOn;
            public bool beaconRemoved, brushGuard;
            public int openPanels;

            public void CaptureVehicleSetup(GameObject root, bool automaticLights)
            {
                if (model != (int)Model.Car || !root.TryGetComponent<VehicleInteractions>(out var panels)) return;
                hasVehicleSetup = true;
                engineRunning = panels.EngineRunning;
                openPanels = PanelMask(panels);
                hasHeadlightSetting = true;
                headlightsOn = panels.ResolveHeadlights(automaticLights);
            }

            public void CaptureGrime(GameObject root)
            {
                if (model != (int)Model.Car || !root.TryGetComponent<VehicleGrime>(out var grime)) return;
                hasGrime = true;
                grimePercent = grime.Percent;
                windowTint = grime.Tinting;
            }

            public void CaptureSnow(GameObject root)
            {
                if (model != (int)Model.Car) return;
                if (source == BusSource && root.TryGetComponent<VehicleGrime>(out var finish))
                {
                    hasBusSlush = true;
                    busSlushPercent = finish.BusSnowPercent;
                }
                if (!root.TryGetComponent<VehicleSnowCover>(out var cover)) return;
                hasSnowCover = true;
                snowCovered = cover.covered;
                snowPercent = cover.InitialPercent;
            }
            public KhrushchevkaWorkshop.ModelSettings house;
            public BenchSettings bench;
            public KioskPreview.Settings kiosk;
            public MetalGarage.Settings garage;
            public float boothOpening;
            public int fenceCount = 1;
            public float fenceWear = .65f, fenceSnow = -1f;
            public bool fenceWire, fenceReversed;
            public int dentSeed, dentCount;
            public float shellWear = ShellGarage.DefaultWear;
            public float spruceHeight;
            // Shared by both deciduous generators. Keep the serialized names for existing cities.
            public float lindenHeight;
            public int lindenSeed;
            public StreetLampSettings lamp;
            public SignalColour signal;
            public TrafficLightModel.Settings signalSettings;
            public float signalSnowDepth = -1f; // Negative follows the weather.
            public CrateSettings crate;
            public string stackOn;
            public int sandboxSeed;
            public int grandmotherOutfit;
            public int model;
            public Vector3 position;
            public float yaw, pitch, roll;
            public bool manualHeight, noCollisions, pile, falling;
            public Vector3 Angles
            {
                get => new(pitch, yaw, roll);
                set { pitch = value.x; yaw = value.y; roll = value.z; }
            }
            public Quaternion Rotation => Quaternion.Euler(Angles);
            public int damage;

            public Item Copy() => (Item)MemberwiseClone();
        }

        [Serializable]
        sealed class HouseEnvironment
        {
            public int version, count;
            public float snowAmount;
        }

        [Serializable]
        sealed class Layout
        {
            public List<Item> items = new();
            public List<LampWire> lampWires = new();
            public List<string> deleted = new();
            public List<GroundEdit> terrain = new();
            public Streets.StreetPlan streets;
            public int version;
            public string format;
            public HouseEnvironment houseEnvironment;
            public bool hasStartPoint;
            public Vector3 startPoint;
            public bool hasDestination;
            public MarkerSize destinationSize;
            public Vector3 destination;
            public Vector3? Destination => hasDestination && float.IsFinite(destination.y) &&
                Streets.StreetPlan.Inside(new Vector2(destination.x,destination.z)) ? destination : null;
        }

        [Serializable]
        sealed class PlacedObject
        {
            public GameObject root;
            public Item item;
            public Quaternion baseRotation;
            public Transform space;
            public SandboxDamage sandbox;
            public CourtyardPropSnow snow;
            [NonSerialized] public PlacedObject above, below;
            public CrateImpact crateBody;
            public Rigidbody propBody;
            public PhoneBooth booth;
            public List<Collider> disabledColliders;
            public MeshCollider[] sandboxColliders;
            public Bounds? localPickBounds;
            public bool asleep;
            [NonSerialized] public bool hidden, frozen;
        }

        const string KioskLampId = "lamp:kiosk";
        const string SaveKey = "DrivingPlayground.PlacedObjects.v1";
        static readonly string[] ModelNames = { "Скамейка", "Паутинка", "Песочница", "Горка", "Дерево", "Машина", "Фонарь", "Дом", "Качели-лодочка", "Ларёк", "Разрушенная кирпичная стена", "Куб с огнём", "Трансформаторная подстанция", "Мусорный контейнер", "Гопник", "Женщина", "Деревянный ящик", "Бабушка на скамейке", "Металлический гараж", "Гараж-ракушка", "Зимняя сирень", "Ель", "Девушка", "Большая ель", "Дедушка", "Гопник в кожанке", "Бездомная собака", "ФСБ · пиджак", "ФСБ · пальто", "Чёрная собака", "Голубь", "Хоккейная коробка", "Светофор",
            "Легковая покрышка", "Легковая покрышка · половина", "Грузовая покрышка", "Грузовая покрышка · половина", "Липа", "Рябина", "Новогодняя ель", PhoneBooth.Label, PhoneBooth.OpenLabel, "Бетонный забор ПО-2" };
        GameObject cratePrefab;
        [SerializeField] GameObject benchPrefab, domePrefab, sandboxPrefab, slidePrefab, swingPrefab, kioskPrefab, ruinedWallPrefab;
        [SerializeField] internal bool movableBenches;
        [SerializeField] GameObject substationPrefab;
        [SerializeField] GameObject dumpsterPrefab;
        [SerializeField] GameObject gopnikPrefab;
        GameObject womanPrefab, youngWomanPrefab, elderlyManPrefab, friendPrefab, fsbOfficerPrefab, fsbCoatPrefab;
        GameObject grandmotherPrefab;
        readonly Dictionary<Model, (GameObject prefab, Texture2D preview)> tyres = new();
        GameObject metalGaragePrefab, hockeyRinkPrefab, trafficLightPrefab;
        GameObject shellGaragePrefab;
        GameObject lilacPrefab;
        GameObject sprucePrefab;
        readonly BoxingOpponent.ResidentFight residents = new();
        [SerializeField] Material domeMaterial;

        readonly HashSet<string> deleted = new();
        readonly Dictionary<string, Item> savedOriginals = new();
        readonly Dictionary<string, PlacedObject> generated = new();
        readonly Dictionary<string, GameObject> copySources = new();
        readonly List<Item> deferredCopies = new();
        Item clipboard;
        readonly Dictionary<(Model, string), Item> placementDefaults = new();
        int nextHouseNumber = 30;
        enum EditorTab { Objects, Cars, Npc, Plants, Terrain }
        EditorTab activeTab;
        bool terrainMode => activeTab == EditorTab.Terrain;

        const string VazSource = "catalog:vaz2107", Vaz2106Source = "catalog:vaz2106",
            Vaz2109Source = "catalog:vaz2109", MercedesSource = "catalog:w140", VolgaSource = "catalog:gaz3102",
            TaxiSource = "catalog:gaz3102-taxi", BmwSource = "catalog:bmw-e34", UazSource = "catalog:uaz31512",
            ZazSource = "catalog:zaz968m",
            Lc80Source = "catalog:lc80", ZjSource = "catalog:zj", Audi80Source = "catalog:audi80";
        internal const string BusSource = "catalog:ikarus280";
        [SerializeField] GameObject vazPrefab, vaz2106Prefab, vaz2109Prefab, mercedesPrefab, volgaPrefab, taxiPrefab;
        [SerializeField] GameObject busPrefab, bmwPrefab, uazPrefab, zazPrefab, lc80Prefab, zjPrefab, audi80Prefab;
        string carSource;
        internal MarkerSize DestinationSize { get; private set; }
        internal Vector3? CityDestination { get; private set; }
        bool hasStartPoint;
        Vector3 startPoint;
        internal void ConfigureBus(GameObject prefab) => busPrefab = prefab;

        internal void ConfigureCars(GameObject vaz2107, GameObject vaz2106, GameObject vaz2109, GameObject mercedes,
            GameObject volga = null, GameObject taxi = null, GameObject bmw = null, GameObject uaz = null,
            GameObject zaz = null, GameObject lc80 = null, GameObject zj = null, GameObject audi80 = null)
        {
            vazPrefab = vaz2107;
            vaz2106Prefab = vaz2106;
            vaz2109Prefab = vaz2109;
            mercedesPrefab = mercedes;
            volgaPrefab = volga;
            taxiPrefab = taxi;
            bmwPrefab = bmw;
            uazPrefab = uaz;
            zazPrefab = zaz;
            lc80Prefab = lc80;
            zjPrefab = zj;
            audi80Prefab = audi80;
        }
        Transform houses;
        bool worldObjectsDirty;
        List<PlacedObject> objects = new();
        readonly Dictionary<Transform, PlacedObject> byRoot = new();
        TopDownCamera cameraMode;
        Camera view;
        Transform courtyard;
        WorldAtmosphere weather;
        HouseEnvironment houseEnvironment;
        bool restoreHouseEnvironmentPending;
        float snowAmount = 1f;
        PlacedObject grabbed;
        Vector3 grabStart, grabOffset;
        Vector2 grabPointer;
        Vector3 previewAngles;
        [NonSerialized] GUIStyle angleLabel;
        bool moving, wasKinematic;
        Rigidbody grabbedBody;
        VehicleInput driver;
        PlacedObject selected, hovered;
        readonly List<Renderer> pickRenderers = new();
        RaycastHit[] pickHits = new RaycastHit[32];
        bool clearFieldFocus;
        bool open, savePending;
        Tool tool;
        Model model;
        string status;
        Vector2 scroll;
        bool revealSettings;

        internal void Configure(GameObject bench, GameObject dome, GameObject sandbox, Material metal, GameObject slide, GameObject swing, GameObject kiosk, GameObject ruinedWall = null)
        {
            benchPrefab = bench;
            domePrefab = dome;
            sandboxPrefab = sandbox;
            domeMaterial = metal;
            slidePrefab = slide;
            swingPrefab = swing;
            kioskPrefab = kiosk;
            ruinedWallPrefab = ruinedWall;
        }

        internal void ConfigureGopnik(GameObject prefab) => gopnikPrefab = prefab;

        void RegisterTemplates()
        {
            // Same winter model, with a humanoid avatar and combat-compatible idle.
            shellGaragePrefab = Resources.Load<GameObject>("ShellGarage");
            metalGaragePrefab = Resources.Load<GameObject>("MetalGarage");
            hockeyRinkPrefab = Resources.Load<GameObject>("HockeyRink");
            trafficLightPrefab = Resources.Load<GameObject>("TrafficLight");
            foreach (var entry in CatalogItems)
                if (IsTyre(entry.type))
                    tyres[entry.type] = (Resources.Load<GameObject>(entry.type.ToString()),
                        Resources.Load<Texture2D>(entry.type + "Preview"));
            lilacPrefab = Resources.Load<GameObject>("WinterLilac");
            sprucePrefab = Resources.Load<GameObject>("WinterSpruce");
            grandmotherPrefab = Resources.Load<GameObject>("Grandmother");
            womanPrefab = Resources.Load<GameObject>("BoxingGrandma");
            friendPrefab = Resources.Load<GameObject>("GopnikFriend");
            fsbOfficerPrefab = Resources.Load<GameObject>("FsbOfficer");
            fsbCoatPrefab = Resources.Load<GameObject>("FsbCoat");
            elderlyManPrefab = Resources.Load<GameObject>("ElderlyMan");
            if (streets)
            {
                dogPrefab = Resources.Load<GameObject>("CourtyardDog");
                pigeonPrefab = Resources.Load<GameObject>("CityPigeon");
                blackDogPrefab = Resources.Load<GameObject>("BlackCourtyardDog");
            }
            youngWomanPrefab = Resources.Load<GameObject>("YoungWoman");
            cratePrefab = Resources.Load<GameObject>("MarketCrate/Crate");
            if (vazPrefab) copySources[VazSource] = vazPrefab;
            if (vaz2106Prefab) copySources[Vaz2106Source] = vaz2106Prefab;
            if (vaz2109Prefab) copySources[Vaz2109Source] = vaz2109Prefab;
            if (mercedesPrefab) copySources[MercedesSource] = mercedesPrefab;
            if (volgaPrefab) copySources[VolgaSource] = volgaPrefab;
            if (taxiPrefab) copySources[TaxiSource] = taxiPrefab;
            if (bmwPrefab) copySources[BmwSource] = bmwPrefab;
            if (zazPrefab) copySources[ZazSource] = zazPrefab;
            if (lc80Prefab) copySources[Lc80Source] = lc80Prefab;
            if (zjPrefab) copySources[ZjSource] = zjPrefab;
            if (audi80Prefab) copySources[Audi80Source] = audi80Prefab;
            if (uazPrefab) copySources[UazSource] = uazPrefab;
            if (busPrefab) copySources[BusSource] = busPrefab;
            if (streets)
            {
                copySources[TreeSource] = treeTemplate;
                copySources[LampSource] = lampTemplate;
            }
        }

        float previousMaximumDelta;

        void OnEnable()
        {
            if (Application.isPlaying && gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                // A long rendering stall can otherwise queue 16 full city physics
                // steps in the next frame and cause a second stall. Keep the
                // normal physics step and let game time slow during long hitches.
                previousMaximumDelta = Time.maximumDeltaTime;
                Time.maximumDeltaTime = Mathf.Min(previousMaximumDelta, .06f);
            }
            Camera.onPostRender += DrawWorldGrid;
#if UNITY_EDITOR
            if (streets && cameraMode && library == null && !cityReadFailed) BindCity();
            // Hot reload restores the placed objects but not delegates or lookup dictionaries.
            if (cameraMode && byRoot.Count == 0 && objects.Count > 0)
            {
                RebindCrates();
                foreach (var placed in objects) TrackLamp(placed);
            }
            if (streets && cameraMode && !copySources.ContainsKey(TreeSource))
            {
                RegisterTemplates();
                RebindSpruce();
                foreach (var placed in objects)
                {
                    if (!placed.root) continue;
                    byRoot[placed.root.transform] = placed;
                    if ((Model)placed.item.model is Model.LargeSpruce or Model.NewYearSpruce) ApplySpruceHeight(placed);
                    if (!string.IsNullOrEmpty(placed.item.original)) generated[placed.item.original] = placed;
                }
                SelectOne(null);
                hovered = grabbed = null;
                weather.HouseSnowChanged += SetSnowAmount;
                weather.HouseObjectsChanged += QueueWorldObjects;
            }
#endif
            if (streets && open && cameraMode) cameraMode.SetFreeMode(true);
            if (Application.isPlaying && gameObject.scene.path == SceneModeSwitch.GamePath)
                StreetLitter.EnsureInScene(gameObject.scene);
        }

        bool restoringCity;
        internal Vector3 InitialCityFocus { get; private set; }

        System.Collections.IEnumerator Start()
        {
            listView = PlayerPrefs.GetInt(CatalogViewKey, 0) == 1;
            cameraMode = GetComponent<TopDownCamera>();
            view = GetComponent<Camera>();
            courtyard = GameObject.Find(CourtyardHouseLayout.PlaygroundName)?.transform;
            if (!courtyard || !benchPrefab || !domePrefab || !sandboxPrefab || !domeMaterial || !slidePrefab)
            {
                enabled = false;
                yield break;
            }

            foreach (Transform child in courtyard)
            {
                Model type;
                if (child.GetComponent<BenchMetalWear>()) type = Model.Bench;
                else if (child.name == "Climbing dome") type = Model.Dome;
                else if (child.name == "Playground slide") type = Model.Slide;
                else if (child.name == "Playground swing" || child.name == ModelNames[(int)Model.Swing]) type = Model.Swing;
                else if (child.name == "Half-broken sandbox") type = Model.Sandbox;
                else continue;

                Track(child.gameObject, new Item {
                    original = child.name, model = (int)type, position = child.position,
                    yaw = child.eulerAngles.y, damage = type == Model.Sandbox ? 30 : 0
                });
            }
            var wall = GameObject.Find("/Ruined brick wall · parking");
            if (wall) TrackExisting(wall, Model.RuinedWall, "wall:parking");
            var substation = GameObject.Find("/Transformer substation · house 12");
            if (substation) TrackExisting(substation, Model.Substation, "substation:house12");
            for (int i = 1; i <= 3; i++)
            {
                var dumpster = GameObject.Find("/Courtyard dumpster " + i);
                if (dumpster) TrackExisting(dumpster, Model.Dumpster, "dumpster:courtyard:" + i);
            }
            foreach (var cube in FindObjectsByType<ParkingFire>(FindObjectsSortMode.None))
                TrackExisting(cube.gameObject, Model.FireCube, "firecube:" + cube.name);
            var kiosk = kioskPrefab ? GameObject.Find("/" + kioskPrefab.name) : null;
            if (kiosk) TrackExisting(kiosk, Model.Kiosk, "kiosk:products");
            var kioskLamp = FindFirstObjectByType<KioskStreetLamp>();
            Vector3 lampOffset = kiosk && kioskLamp ? kiosk.transform.InverseTransformPoint(kioskLamp.transform.position) : Vector3.zero;
            Quaternion lampRotation = kiosk && kioskLamp ? Quaternion.Inverse(kiosk.transform.rotation) * kioskLamp.transform.rotation : Quaternion.identity;
            var trees = GameObject.Find("Courtyard trees");
            if (trees)
                foreach (Transform tree in trees.transform)
                    TrackExisting(tree.gameObject, Model.Tree, "tree:" + tree.name);

            driver = FindFirstObjectByType<VehicleInput>();
            foreach (var parked in FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None))
            {
                var point = Vector3Int.RoundToInt(parked.transform.position * 100);
                TrackExisting(parked.gameObject, Model.Car, $"car:{parked.name}:{point.x}:{point.y}:{point.z}");
            }
            weather = FindFirstObjectByType<WorldAtmosphere>();
            CaptureHouseEnvironment();
            houses = GameObject.Find("Khrushchevka courtyard")?.transform;
            RegisterTemplates();
            var loading = streets ? FindFirstObjectByType<LoadingScreen>() : null;
            restoringCity = loading;
            try
            {
                if (loading) loading.BeginCity();
                foreach (var step in Restore(loading)) yield return step;
                if (streets)
                {
                    VehicleLod.PrepareCityShapes(copySources.Values);
                    KhrushchevkaWorkshopModel.PrepareHouseBuffer();
#if ENABLE_MONO && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
                    VehicleDamage.PrepareImpactCode();
#endif
                    while (PrepareNextStreetCar())
                    {
                        if (!loading) continue;
                        loading.Traffic(streetCars.Count, CityFleet.Count);
                        yield return null;
                    }
                }
            }
            finally
            {
                restoringCity = false;
                if (loading) loading.EndCity();
            }
            if (streets)
            {
                driver.walker.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
                var spawn = hasStartPoint ? startPoint : Vector3.zero;
                driver.walker.SetWalking(true, OnGround(spawn, .05f));
                PrepareOfficerShot();
            }
            // Old layouts stored only the kiosk pose, with its lamp parented to it.
            if (kiosk && kioskLamp && savedOriginals.ContainsKey("kiosk:products") && !savedOriginals.ContainsKey(KioskLampId))
                kioskLamp.transform.SetPositionAndRotation(kiosk.transform.TransformPoint(lampOffset), kiosk.transform.rotation * lampRotation);
            if (!hasStartPoint && driver && kiosk && kiosk.activeInHierarchy && !deleted.Contains("kiosk:products"))
                driver.StartBesideKiosk(kiosk.transform);
            if (weather)
            {
                weather.HouseSnowChanged += SetSnowAmount;
                weather.HouseObjectsChanged += QueueWorldObjects;
            }
            QueueWorldObjects();
            SetSnowAmount(weather ? weather.HouseSnowAmount : 1f);
            if (gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                CityShaderWarmup.Run(view);
                if (loading && loading.OpenEditor) SetPlacement(true);
            }
        }

        WalkingPlayer passerBy;

        // Only stage the courtyard pairing, leaving the other parked cars and the arena alone.
        internal void PrepareOfficerShot(Vector3? cameraStart = null)
        {
            if (!streets || !youngWomanPrefab || !courtyard) return;
            foreach (var actor in objects)
            {
                if (actor.item.model != (int)Model.FsbCoat || !actor.root || !actor.root.activeInHierarchy) continue;
                var officer = actor.root.transform.position;
                if (cameraStart.HasValue && (cameraStart.Value - officer).sqrMagnitude > 36f) continue;
                foreach (var parked in objects)
                {
                    if (parked.item.source != VolgaSource || !parked.root || !parked.root.activeInHierarchy ||
                        !parked.root.TryGetComponent<VehicleController>(out var car) || (driver && driver.vehicle == car) ||
                        !car.TryGetComponent<VehicleInteractions>(out var panels)) continue;
                    if (!OfficerWalkway(officer, car.transform.position, car.transform.forward, out var from, out var to)) continue;
                    if (!car.EngineRunning) car.SpawnWithRunningEngine();
                    panels.SetParkedHeadlights(true);
                    parked.item.hasVehicleSetup = parked.item.engineRunning = true;
                    parked.item.hasHeadlightSetting = parked.item.headlightsOn = true;

                    from = OnGround(from, .05f);
                    to = OnGround(to, .05f);
                    var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));
                    if (!passerBy)
                    {
                        var root = Instantiate(youngWomanPrefab, from, facing, courtyard);
                        root.name = "Прохожая у Волги";
                        passerBy = root.GetComponent<WalkingPlayer>();
                        passerBy.stationaryPedestrian = false;
                        passerBy.walkSpeed = 1.35f;
                        root.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
                    }
                    if (passerBy.IsFallen || passerBy.IsDead) return;
                    passerBy.patrolWaypoints = new[] { to, from };
                    passerBy.transform.rotation = facing;
                    passerBy.SetWalking(true, from);
                    return;
                }
            }
        }

        internal static bool OfficerWalkway(Vector3 officer, Vector3 car, Vector3 forward,
            out Vector3 from, out Vector3 to)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            float side = Vector3.Dot(officer - car, right);
            var center = officer + right * (.9f * Mathf.Sign(side));
            from = center - forward * 5.4f;
            to = center + forward * 8f;
            return Mathf.Abs(side) >= 1f && Mathf.Abs(side) <= 2.5f &&
                Mathf.Abs(Vector3.Dot(officer - car, forward)) <= 3f;
        }

        void TrackExisting(GameObject root, Model type, string id)
        {
            copySources[id] = root;
            Track(root, new Item { original = id, model = (int)type,
                position = root.transform.position, yaw = root.transform.eulerAngles.y });
        }

        void QueueWorldObjects() => worldObjectsDirty = true;

        void SyncWorldObjects()
        {
            worldObjectsDirty = false;
            if (weather && weather.streetLights != null)
            {
                foreach (var light in weather.streetLights)
                {
                    if (!light || !light.transform.parent) continue;
                    var post = light.transform.parent;
                    if (byRoot.ContainsKey(post) || !post.gameObject.activeSelf) continue;
                    var point = Vector3Int.RoundToInt(post.position * 100f);
                    var id = post.TryGetComponent<KioskStreetLamp>(out _) ? KioskLampId : $"lamp:{point.x}:{point.y}:{point.z}";
                    var lamp = RegisterGenerated(post.gameObject, Model.StreetLamp, id);
                    if (lamp == null) continue;

                    // The physical pole is narrow. Give the lamp arm its own picking volume.
                    var head = post.gameObject.AddComponent<BoxCollider>();
                    head.center = post.InverseTransformPoint(light.transform.position);
                    head.size = new Vector3(1.2f, .45f, .45f);
                    head.isTrigger = true;
                }
            }

            for (int i = deferredCopies.Count - 1; i >= 0; i--)
            {
                var item = deferredCopies[i];
                if (!copySources.ContainsKey(item.source)) continue;
                Spawn(item);
                deferredCopies.RemoveAt(i);
            }

            if (houses)
                foreach (Transform child in houses)
                {
                    if (!child.TryGetComponent<KhrushchevkaWorkshop>(out var house)) continue;
                    string id = $"house:{house.houseNumber}";
                    if (RegisterGenerated(child.gameObject, Model.House, id) != null) SyncBenches(house, id);
                }
            for (int i = 0; i < objects.Count; i++)
            {
                var placed = objects[i];
                if (!string.IsNullOrEmpty(placed.item.copyId) && placed.root &&
                    placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                    SyncBenches(house, "copy:" + placed.item.copyId);
            }
        }

        void SyncBenches(KhrushchevkaWorkshop house, string id)
        {
            if (house.CourtyardBenches == null) return;
            foreach (var bench in house.CourtyardBenches)
                if (bench) RegisterGenerated(bench.gameObject, Model.Bench, id + "/bench:" + bench.name, house.transform);
        }

        PlacedObject RegisterGenerated(GameObject root, Model type, string id, Transform space = null)
        {
            if (type == Model.StreetLamp) copySources[id] = root;
            if (deleted.Contains(id))
            {
                if (root.TryGetComponent<KhrushchevkaWorkshop>(out var house)) house.RemovedFromLayout = true;
                if (root.activeSelf) root.SetActive(false);
                return null;
            }
            if (generated.TryGetValue(id, out var old))
            {
                if (old.root == root) return old;
                objects.Remove(old);
                if (old.root) byRoot.Remove(old.root.transform);
                if (selection.Remove(old)) SyncSelection();
                if (grabbed == old) { grabbed = null; moving = false; }
            }

            var item = new Item {
                original = id, model = (int)type,
                position = space ? space.InverseTransformPoint(root.transform.position) : root.transform.position,
                yaw = (space ? Quaternion.Inverse(space.rotation) * root.transform.rotation : root.transform.rotation).eulerAngles.y
            };
            if (root.TryGetComponent<BenchMetalWear>(out var bench))
            {
                int damaged = bench.BrokenBoardCount;
                foreach (var board in bench.Boards)
                    if (!board.enabled) damaged++;
                item.damage = Mathf.RoundToInt(100f * damaged / Mathf.Max(1, bench.Boards.Length));
            }
            var placed = Track(root, item, space);
            generated[id] = placed;
            if (savedOriginals.TryGetValue(id, out var saved) && saved.model == item.model) RestoreItem(placed, saved);
            return placed;
        }

        bool VehicleAvailable(PlacedObject placed) => (Model)placed.item.model != Model.Car ||
            !driver || (!driver.IsTransitioning && driver.vehicle != placed.root.GetComponent<VehicleController>());

        void SetSnowAmount(float amount)
        {
            snowAmount = amount;
            foreach (var placed in objects)
                if (placed.root && !placed.space)
                {
                    if (!string.IsNullOrEmpty(placed.item.copyId) && placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                    {
                        house.snowAmount = amount;
                        if (house.isActiveAndEnabled) house.RefreshRuntime();
                    }
                    else ApplySnow(placed);
                }
        }

        void ApplySnow(PlacedObject placed, bool geometryChanged = false)
        {
            var type = (Model)placed.item.model;
            if (type == Model.Fence)
            {
                ApplyFenceSnow(placed);
                return;
            }
            if (type is Model.Linden or Model.Rowan)
            {
                placed.root.GetComponent<DeciduousTree>().SetSnow(snowAmount * BenchSnow.MaxDepth);
                return;
            }
            if (type is Model.LargeSpruce or Model.NewYearSpruce)
            {
                UpdateSpruceSnow(placed);
                return;
            }
            if (type == Model.Crate)
            {
                placed.snow.SetDepth(placed.item.falling || placed.above != null || placed.crateBody.Loose ? 0f : placed.item.crate.Depth(snowAmount));
                placed.localPickBounds = null;
                return;
            }
            if (type is Model.Bench or Model.Grandmother)
            {
                placed.root.GetComponentInChildren<BenchMetalWear>(true).SetSnowDepth(snowAmount * BenchSnow.MaxDepth);
                return;
            }
            if (type is not (Model.Dome or Model.Sandbox or Model.Slide or Model.Swing or Model.RuinedWall or Model.Substation or Model.Dumpster or Model.TrafficLight or Model.PhoneBooth or Model.OpenPhoneBooth)) return;
            if (!placed.snow) placed.snow = placed.root.GetComponent<CourtyardPropSnow>() ?? placed.root.AddComponent<CourtyardPropSnow>();
            if (geometryChanged) { placed.localPickBounds = null; placed.snow.Rebuild(); }
            if (type == Model.TrafficLight)
            {
                placed.snow.SetDepth(SignalSnowDepth(placed.item));
                placed.localPickBounds = null;
                return;
            }
            if (placed.booth)
            {
                placed.booth.SetSnow(placed.snow, snowAmount * BenchSnow.MaxDepth);
                placed.localPickBounds = null;
                return;
            }
            float maxDepth = type switch { Model.Dome => .028f, Model.Swing => BenchSnow.MaxDepth, Model.RuinedWall => .025f, Model.Substation => SubstationSnowDepth, _ => .045f };
            placed.snow.SetDepth(snowAmount * maxDepth);
        }

        void OnDestroy()
        {
            if (passerBy) Destroy(passerBy.gameObject);
            ClearDropFloors();
            ClearLampWires();
            if (ringMaterial) Destroy(ringMaterial);
            if (gridMaterial) Destroy(gridMaterial);
            if (cratePreviewMaterial) Destroy(cratePreviewMaterial);
            if (cratePreview) Destroy(cratePreview.gameObject);
            if (terrainPreviewMaterial) Destroy(terrainPreviewMaterial);
            if (!weather) return;
            weather.HouseSnowChanged -= SetSnowAmount;
            weather.HouseObjectsChanged -= QueueWorldObjects;
        }

        PlacedObject Track(GameObject root, Item item, Transform space = null)
        {
            if (streets && !space && (root.TryGetComponent<Rigidbody>(out _) ||
                (Model)item.model is Model.Crate or Model.Dumpster or Model.Bench or Model.Car or Model.PhoneBooth or Model.OpenPhoneBooth))
                streets.Ground?.EnsureSupport(root.transform.position, (Model)item.model == Model.Car ? 10 : 5);
            if (item.house == null && root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                item.house = house.CaptureSettings();
            if (item.plantScale > 0f && (Model)item.model is Model.Tree or Model.Lilac or Model.Spruce)
                root.transform.localScale *= item.plantScale;
            var placed = new PlacedObject {
                root = root, item = item, space = space,
                baseRotation = Quaternion.Inverse(item.Rotation) *
                    (space ? Quaternion.Inverse(space.rotation) * root.transform.rotation : root.transform.rotation)
            };
            // The seated character and her bench share one compound body.
            if ((Model)item.model is Model.Bench or Model.Grandmother)
                placed.propBody = PrepareBench(root);
            else if ((Model)item.model == Model.Dumpster)
                placed.propBody = PrepareDumpster(root, open || item.noCollisions);
            else if (root.TryGetComponent(out placed.booth))
                placed.propBody = placed.booth.PreparePhysics();
            TrackLamp(placed);
            objects.Add(placed);
            byRoot.Add(root.transform, placed);
            return placed;
        }

        internal static Rigidbody PrepareDumpster(GameObject root, bool editing)
        {
            // Keep the bin upright at its placed height, even under a bumper.
            var shape = root.GetComponentInChildren<MeshCollider>(true);
            if (!shape) return null;
            shape.convex = true;
            if (!root.TryGetComponent<Rigidbody>(out var body)) body = root.AddComponent<Rigidbody>();
            body.mass = 3200f;
            body.constraints = RigidbodyConstraints.FreezePositionY |
                RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.useGravity = false;
            body.linearDamping = 10f;
            body.angularDamping = 14f;
            body.maxLinearVelocity = 2.4f;
            body.maxAngularVelocity = .65f;
            body.isKinematic = editing;
            if (!editing) body.Sleep();
            return body;
        }

        internal Rigidbody PrepareBench(GameObject root)
        {
            if (!movableBenches) return null;
            if (!root.TryGetComponent<Rigidbody>(out var body)) body = root.AddComponent<Rigidbody>();
            body.mass = root.TryGetComponent<SeatedGrandmother>(out _) ? 185f : 120f;
            body.centerOfMass = Vector3.up * .32f;
            body.linearDamping = .4f;
            body.angularDamping = 2f;
            body.isKinematic = open;
            if (!open) body.Sleep();
            return body;
        }

        void ApplyCollisions(PlacedObject placed)
        {
            if (!placed.root) return;
            // Keep the original picking and stacking colliders available while editing.
            // The kinematic pallet still supports the walker on its deck.
            bool pallet = placed.crateBody && placed.item.crate.pallet;
            if (open || !placed.item.noCollisions || pallet)
            {
                if (placed.disabledColliders == null) return;
                foreach (var part in placed.disabledColliders)
                    if (part) part.enabled = true;
                placed.disabledColliders = null;
                return;
            }
            foreach (var part in placed.root.GetComponentsInChildren<Collider>(true))
            {
                // Wheels and character controllers still need ground support.
                if (!part.enabled || part is WheelCollider or CharacterController || FindOwner(part.transform) != placed) continue;
                if (part.isTrigger && (Model)placed.item.model != Model.Lilac) continue;
                if ((Model)placed.item.model == Model.House && part.GetComponentInParent<BenchMetalWear>()) continue;
                (placed.disabledColliders ??= new List<Collider>()).Add(part);
                part.enabled = false;
            }
        }

        void ResetPropPhysics()
        {
            ResetCratePhysics();
            foreach (var placed in objects)
            {
                ApplyCollisions(placed);
                var body = placed.propBody;
                if (!body) continue;
                var item = placed.item;
                var position = placed.space ? placed.space.TransformPoint(item.position) : item.position;
                SetPose(placed, position, item.Angles);
                if (placed.booth) placed.booth.SetEditing(open || item.noCollisions, item.boothOpening);
                else
                {
                    body.isKinematic = open || item.noCollisions;
                    if (!body.isKinematic) body.Sleep();
                }
            }
        }

        static bool IsTyre(Model type) => type is Model.VAZFullTyre or Model.VAZHalfTyre
            or Model.IkarusFullTyre or Model.IkarusHalfTyre;

        GameObject PlacementPrefab(Model type) => type switch
        {
            Model.House => houseTemplate ? houseTemplate.gameObject : null,
            Model.Tree => treeTemplate,
            Model.Lilac => lilacPrefab,
            Model.Spruce => sprucePrefab,
            Model.StreetLamp => lampTemplate,
            Model.Bench => benchPrefab,
            Model.Crate => cratePrefab,
            Model.Dome => domePrefab,
            Model.Sandbox => sandboxPrefab,
            Model.Slide => slidePrefab,
            Model.Swing => swingPrefab,
            Model.HockeyRink => hockeyRinkPrefab,
            Model.TrafficLight => trafficLightPrefab,
            _ when tyres.TryGetValue(type, out var tyre) => tyre.prefab,
            Model.Kiosk => kioskPrefab,
            Model.MetalGarage => metalGaragePrefab,
            Model.ShellGarage => shellGaragePrefab,
            Model.RuinedWall => ruinedWallPrefab,
            Model.Fence => FencePrefab,
            Model.Substation => substationPrefab,
            Model.PhoneBooth => Resources.Load<GameObject>(PhoneBooth.Resource),
            Model.OpenPhoneBooth => Resources.Load<GameObject>(PhoneBooth.OpenResource),
            Model.Dumpster => dumpsterPrefab,
            Model.Gopnik => gopnikPrefab,
            Model.GopnikFriend => friendPrefab,
            Model.Woman => womanPrefab,
            Model.FsbOfficer => fsbOfficerPrefab,
            Model.FsbCoat => fsbCoatPrefab,
            Model.ElderlyMan => elderlyManPrefab,
            Model.YoungWoman => youngWomanPrefab,
            Model.Grandmother => grandmotherPrefab,
            Model.Dog => dogPrefab,
            Model.BlackDog => blackDogPrefab,
            Model.Pigeon => pigeonPrefab,
            _ => null
        };

        bool CanSpawn(Item item) => (Model)item.model switch
        {
            Model.LargeSpruce or Model.NewYearSpruce or Model.Linden or Model.Rowan => true,
            Model.House => houseTemplate || houses,
            Model.Tree or Model.StreetLamp or Model.Car or Model.FireCube =>
                !string.IsNullOrEmpty(item.source) && copySources.TryGetValue(item.source, out var source) && source,
            _ => PlacementPrefab((Model)item.model)
        };

        internal static bool ValidStartPoint(Vector3 point) =>
            float.IsFinite(point.y) && DeformableSnow.WithinMap(point.x, point.z);

        [Serializable]
        sealed class StartingPosition { public bool hasStartPoint; public Vector3 startPoint; }

        // The editor and standalone players have separate PlayerPrefs. Spawn, snow and
        // objects initialize independently, so all three must select the same layout.
        static T ReadCurrentLayout<T>() where T : class
        {
            string json = PlayerPrefs.HasKey(SaveKey)
                ? PlayerPrefs.GetString(SaveKey)
                : Resources.Load<TextAsset>("DefaultCourtyard")?.text;
            return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<T>(json);
        }

        internal static bool TryLoadStartPoint(out Vector3 point)
        {
            point = default;
            try
            {
                var saved = ReadCurrentLayout<StartingPosition>();
                if (saved == null || !saved.hasStartPoint || !ValidStartPoint(saved.startPoint)) return false;
                point = saved.startPoint;
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        System.Collections.IEnumerable Restore(LoadingScreen loading)
        {
            // Render the opaque loading screen at most ten times per second during bulk work.
            const double batchSeconds = .1;
            Layout saved;
            try
            {
                saved = streets ? LoadCity() : ReadCurrentLayout<Layout>();
            }
            catch (Exception e) when (e is ArgumentException or System.IO.IOException or UnauthorizedAccessException)
            {
                cityReadFailed = streets;
                Debug.LogWarning(e.Message);
                status = "Не удалось прочитать сохранённую расстановку";
                saved = null;
            }
            if (loading) yield return null;
            if (streets)
            {
                var plan = saved?.streets ?? new Streets.StreetPlan { cover = Streets.Cover.Packed };
                double deadline = Time.realtimeSinceStartupAsDouble + batchSeconds;
                InitialCityFocus = saved != null && saved.hasStartPoint && ValidStartPoint(saved.startPoint) ? saved.startPoint : Vector3.zero;
                foreach (float progress in streets.InitializeSteps(plan, this))
                {
                    if (!loading || Time.realtimeSinceStartupAsDouble < deadline) continue;
                    loading.Streets(progress);
                    yield return null;
                    deadline = Time.realtimeSinceStartupAsDouble + batchSeconds;
                }
                InitializeYard(saved);
                CityDestination = saved?.Destination;
                DestinationSize = saved?.destinationSize ?? MarkerSize.Medium;
            }
            if (saved?.items == null) yield break;
            if (saved.lampWires != null) lampWires.AddRange(saved.lampWires);
            // An explicit marker distinguishes a saved zero from a missing legacy object.
            if (saved.houseEnvironment?.version == 1)
            {
                houseEnvironment = saved.houseEnvironment;
                snowAmount = Mathf.Clamp01(houseEnvironment.snowAmount);
                restoreHouseEnvironmentPending = true;
            }
            hasStartPoint = saved.hasStartPoint && ValidStartPoint(saved.startPoint) && InsideMap(saved.startPoint);
            startPoint = saved.startPoint;
            if (saved.deleted != null) deleted.UnionWith(saved.deleted);
            if (saved.terrain != null) terrainEdits.AddRange(saved.terrain);

            RestoreGarageDogs(saved);
            var originals = new Dictionary<string, PlacedObject>();
            foreach (var existing in objects) originals.Add(existing.item.original, existing);

            double nextFrame = 0;
            int warmKiosks = streets && Application.isPlaying ? SleepingKioskLimit : 0;
            for (int i = 0; i < saved.items.Count; i++)
            {
                if (loading && Time.realtimeSinceStartupAsDouble >= nextFrame)
                {
                    loading.Objects(i, saved.items.Count);
                    yield return null;
                    nextFrame = Time.realtimeSinceStartupAsDouble + batchSeconds;
                }
                var item = saved.items[i];
                if (item == null || item.model < 0 || item.model >= ModelNames.Length) continue;
                // Legacy layouts omitted house snapshots. JsonUtility can materialize
                // those as zero-filled settings; old five-storey snapshots have 3–8 entrances.
                if (item.house != null && !item.house.gazoprovod && item.house.schoolBays <= 0 && item.house.entrances < 3) item.house = null;
                if ((Model)item.model is Model.MetalGarage or Model.ShellGarage && item.dentSeed == 0)
                    item.dentSeed = Mathf.RoundToInt(item.position.x * 173 + item.position.z * 59) | 1;
                if (string.IsNullOrEmpty(item.original))
                {
                    if (CanSpawn(item))
                    {
                        // Build a bounded set during initial loading, before the
                        // player reaches the shops and their first-frame setup.
                        bool warm = (Model)item.model == Model.Kiosk && warmKiosks > 0;
                        if (warm) warmKiosks--;
                        if (warm || !DeferDistantCopy(item)) Spawn(item);
                    }
                    else if (!string.IsNullOrEmpty(item.source)) deferredCopies.Add(item);
                }
                else if (!deleted.Contains(item.original))
                {
                    savedOriginals[item.original] = item;
                    if (originals.TryGetValue(item.original, out var existing) && existing.item.model == item.model)
                    {
                        originals.Remove(item.original);
                        RestoreItem(existing, item);
                    }
                }
            }
            foreach (var removed in originals.Values)
                if (deleted.Contains(removed.item.original) || (saved.version == 0 && removed.item.model <= (int)Model.Sandbox))
                    Remove(removed);
            RestoreStacks();
            RefreshPileSnow();
            RestoreStartPatrol(saved);
            if (streets)
                Debug.Log($"City restored: {streets.plan.items.Count} street elements, {objects.Count} objects, {deferredCopies.Count} pending copies.");
        }

        void RestoreItem(PlacedObject placed, Item item)
        {
            if (placed.crateBody)
            {
                MoveStack(placed, item.position, item.Angles, true);
                if (placed.item.stackOn != item.stackOn)
                    AttachCrate(placed, objects.Find(p => p.crateBody && p.item.copyId == item.stackOn));
            }
            if (placed.item.position != item.position || placed.item.Angles != item.Angles)
                SetPose(placed, placed.space ? placed.space.TransformPoint(item.position) : item.position, item.Angles);
            if (placed.item.damage != item.damage && ((Model)item.model == Model.Sandbox || item.bench == null))
                ApplyDamage(placed, item.damage);
            item.undoIdentity = placed.item.undoIdentity;
            placed.item = item;
            ApplySettings(placed);
            if ((Model)item.model == Model.TrafficLight) ApplySnow(placed);
        }

        PlacedObject Spawn(Item item, bool variant = false) => SpawnWithSnow(item, variant, null);

        PlacedObject SpawnWithSnow(Item item, bool variant, byte[] snowBake)
        {
            var type = (Model)item.model;
            if (variant && type is Model.Tree or Model.Lilac or Model.Spruce or Model.LargeSpruce or Model.NewYearSpruce or Model.Linden or Model.Rowan)
            {
                item.yaw = Mathf.Repeat(item.yaw + UnityEngine.Random.Range(35f, 325f), 360f);
                item.plantScale = UnityEngine.Random.Range(.85f, 1.15f);
            }
            if (type == Model.Fence) return SpawnFence(item);
            if (type is Model.Linden or Model.Rowan) return SpawnDeciduous(item, variant);
            if (type is Model.LargeSpruce or Model.NewYearSpruce) return SpawnLargeSpruce(item);
            if (type == Model.House) return SpawnHouse(item, variant);
            if (type is Model.Car or Model.Tree or Model.StreetLamp or Model.FireCube) return SpawnSceneCopy(item);

            if (type == Model.Pigeon || IsDog(type)) item.position = ObjectGround(item.position, item);
            var prefab = PlacementPrefab(type);
            var root = Instantiate(prefab, item.position, item.Rotation * prefab.transform.rotation, courtyard);
            root.name = item.source == BusSource ? "Икарус-280" : ModelNames[item.model];
            if (type == Model.Pigeon) root.AddComponent<WalkingPigeon>().Initialize(this, streets);
            if (IsDog(type)) root.GetComponent<CourtyardDog>().Initialize(this, streets);
            if (type == Model.Spruce) root.AddComponent<SpruceImpact>();
            if (type == Model.Crate)
            {
                if (string.IsNullOrEmpty(item.copyId)) item.copyId = Guid.NewGuid().ToString("N");
                if (item.crate.rows == 0) item.crate = CrateSettings.Default;
                if (variant) item.crate.seed = Guid.NewGuid().GetHashCode();
                root.AddComponent<MarketCrate>().Initialize(item.crate.seed);
                root.AddComponent<BoxCollider>();
            }
            if (type is Model.Gopnik or Model.GopnikFriend or Model.Woman or Model.YoungWoman or Model.ElderlyMan
                or Model.FsbOfficer or Model.FsbCoat)
            {
                // Override the original scene's patrol and entrance placement before Start.
                var walker = root.GetComponent<WalkingPlayer>();
                walker.stationaryPedestrian = true;
                walker.patrolOffset = Vector2.zero;
                walker.patrolWaypoints = Array.Empty<Vector3>();
                if (root.TryGetComponent<GopnikResident>(out var resident)) resident.enabled = false;
                if (!root.TryGetComponent<BoxingOpponent>(out var fighter)) fighter = root.AddComponent<BoxingOpponent>();
                fighter.BindResident(driver, residents);
                if (streets) root.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
            }
            if (type == Model.Dome)
            {
                foreach (var part in root.GetComponentsInChildren<MeshFilter>())
                {
                    part.GetComponent<MeshRenderer>().sharedMaterial = domeMaterial;
                    part.gameObject.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
                }
            }
            if (type == Model.Grandmother && (variant || item.grandmotherOutfit <= 0))
            {
                // Older layouts have no outfit ID. Give them a stable look until the next save.
                item.grandmotherOutfit = variant ? GrandmotherOutfit.Choose(item.grandmotherOutfit)
                    : GrandmotherOutfit.FromPosition(item.position);
            }
            if (type is Model.MetalGarage or Model.ShellGarage)
            {
                if (item.dentSeed == 0 || variant) item.dentSeed = Guid.NewGuid().GetHashCode();
                root.AddComponent<GarageDents>();
            }
            if (variant && type == Model.Sandbox) item.sandboxSeed = Guid.NewGuid().GetHashCode();
            if (root.TryGetComponent<BenchMetalWear>(out var bench))
            {
                if (variant) item.bench = (item.bench ?? BenchSettings.Capture(bench)).Variant(bench);
                else if (item.bench == null)
                {
                    bench.variantSeed = Mathf.RoundToInt(item.position.x * 173 + item.position.z * 59);
                    bench.Apply();
                }
            }
            Track(root, item);
            var placed = byRoot[root.transform];
            if (type == Model.PhoneBooth)
            {
                root.GetComponent<PhoneBooth>().OnInteraction = value =>
                {
                    placed.localPickBounds = null;
                    if (!open) return;
                    placed.item.boothOpening = value;
                    savePending = true;
                };
            }
            if (type == Model.MetalGarage)
            {
                var garage = root.GetComponent<MetalGarage>();
                garage.OnInteraction = next =>
                {
                    if (!open) return;
                    placed.item.garage = next;
                    placed.localPickBounds = null;
                    savePending = true;
                };
            }
            // JsonUtility can materialize unused nested settings as all-zero
            // objects. A sandbox still needs its own damage and collision data.
            if (type == Model.Sandbox || item.bench == null) ApplyDamage(placed, item.damage);
            ApplySettings(placed);
            if (type == Model.Lilac)
                CourtyardPropSnow.InitialLilac(root, CourtyardPropSnow.LilacPath(item.Rotation, item.plantScale, snowAmount), snowAmount, weather, snowBake);
            if (type == Model.Substation && streets && !open && snowAmount > 0)
            {
                placed.snow = root.GetComponent<CourtyardPropSnow>();
                placed.snow.InitialSubstation(SubstationSnowPath(item), SubstationSnowDepth * snowAmount, !districtsReady, snowBake);
            }
            if (type is not (Model.Sandbox or Model.Crate)) ApplySnow(placed);
            return placed;
        }

        PlacedObject SpawnHouse(Item item, bool variant)
        {
            return FinishHouse(item, CreateHouse(item, variant));
        }

        KhrushchevkaWorkshop CreateHouse(Item item, bool variant)
        {
            var template = houseTemplate ? houseTemplate : houses.GetComponentInChildren<KhrushchevkaWorkshop>(true);
            if (item.source == GazoprovodSource && item.house?.gazoprovod != true)
                item.house = KhrushchevkaWorkshop.ModelSettings.Gazoprovod();
            if (item.source == SchoolSource && (item.house?.schoolBays ?? 0) <= 0)
                item.house = KhrushchevkaWorkshop.ModelSettings.School();
            if (variant) item.house = (item.house ?? template.CaptureSettings()).Variant();
            if (item.houseNumber < 30) item.houseNumber = nextHouseNumber;
            nextHouseNumber = Mathf.Max(nextHouseNumber, item.houseNumber + 1);
            var root = new GameObject($"Courtyard House {item.houseNumber}");
            root.SetActive(false);
            root.transform.SetParent(courtyard, false);
            root.transform.SetPositionAndRotation(item.position, item.Rotation);
            var house = root.AddComponent<KhrushchevkaWorkshop>();
            house.placedInWorld = true;
            house.atmosphere = weather;
            house.houseNumber = item.houseNumber;
            house.palette = template.palette;
            house.courtyardBenchPrefab = template.courtyardBenchPrefab;
            house.snowAmount = snowAmount;
            house.night = weather ? weather.NightAmount : 0f;
            house.ApplyModelSettings(item.house ?? template.CaptureSettings());
            return house;
        }

        PlacedObject FinishHouse(Item item, KhrushchevkaWorkshop house)
        {
            var root = house.gameObject;
            var placed = Track(root, item);
            root.SetActive(true);
            ApplyCollisions(placed);
            QueueWorldObjects();
            return placed;
        }

        internal bool HasPatrolCars => vaz2106Prefab && vaz2109Prefab;
        internal GameObject PatrolPrefab(bool interceptor) => interceptor ? vaz2109Prefab : vaz2106Prefab;

        internal void RegisterVehicle(VehicleController car)
        {
            if (streets) streets.BindVehicle(car);
            car.CaptureSpawnPose();
            if (weather) weather.RegisterVehicle(car);
        }

        PlacedObject SpawnSceneCopy(Item item)
        {
            var template = copySources[item.source];
            var baseRotation = Quaternion.Inverse(Quaternion.Euler(0, template.transform.eulerAngles.y, 0)) * template.transform.rotation;
            var root = Instantiate(template, item.position, item.Rotation * baseRotation, courtyard);
            return FinishSceneCopy(item, template, root);
        }

        PlacedObject FinishSceneCopy(Item item, GameObject template, GameObject root)
        {
            root.name = item.source == BusSource ? "Икарус-280" : ModelNames[item.model];
            if ((Model)item.model == Model.FireCube)
            {
                // Clone only the burner; Start recreates its live fluid and particles.
                foreach (Transform child in root.transform)
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }
            // An original parked on the map may already have open doors. Its
            // clone must learn the closed pose before applying the saved angles.
            if ((Model)item.model == Model.Car && template.scene.IsValid() &&
                template.TryGetComponent<VehicleInteractions>(out var sourcePanels) &&
                root.TryGetComponent<VehicleInteractions>(out var copyPanels))
            {
                for (int i = 0; i < copyPanels.panels.Length; i++)
                {
                    if (!copyPanels.panels[i] || !sourcePanels.IsPanelOpen(i)) continue;
                    copyPanels.panels[i].localRotation = sourcePanels.ClosedPanelRotation(i);
                }
            }
            var placed = Track(root, item);
            root.SetActive(true);
            if (root.TryGetComponent<VehicleController>(out var car))
            {
                if (driver)
                {
                    Array.Resize(ref driver.vehicles, (driver.vehicles?.Length ?? 0) + 1);
                    driver.vehicles[^1] = car;
                }
                RegisterVehicle(car);
                if (car.TryGetComponent<ArticulatedBus>(out _)) car.ParkWithCurrentSteering();
            }
            else if ((Model)item.model == Model.StreetLamp && weather)
                weather.RegisterCopiedLamp(root);
            ApplySettings(placed);
            return placed;
        }

        internal void ChangeGrandmotherOutfit()
        {
            if (selected == null || !selected.root || selected.item.model != (int)Model.Grandmother) return;
            RememberSettings(selected);
            selected.item.grandmotherOutfit = GrandmotherOutfit.Choose(selected.item.grandmotherOutfit);
            GrandmotherOutfit.Apply(selected.root, selected.item.grandmotherOutfit);
            RememberDefaults(selected.item);
            Save();
        }

        void ApplySettings(PlacedObject placed)
        {
            var item = placed.item;
            if ((Model)item.model == Model.Fence) ApplyFence(placed);
            if ((Model)item.model is Model.Linden or Model.Rowan) ApplyTreeHeight(placed);
            if ((Model)item.model is Model.LargeSpruce or Model.NewYearSpruce) ApplySpruceHeight(placed);
            if ((Model)item.model == Model.Grandmother)
                GrandmotherOutfit.Apply(placed.root, item.grandmotherOutfit);
            if ((Model)item.model == Model.Crate) ApplyCrate(placed);
            if ((Model)item.model == Model.StreetLamp && weather)
                weather.ApplyStreetLampSettings(placed.root, item.lamp);
            if ((Model)item.model == Model.TrafficLight)
            {
                placed.root.GetComponent<TrafficLightModel>().Apply(item.signalSettings, item.signal);
                placed.localPickBounds = null;
            }
            if (placed.root.TryGetComponent<GarageDents>(out var dents))
                dents.ApplyInitial(item.dentSeed, item.dentCount);
            if ((Model)item.model == Model.ShellGarage)
                placed.root.GetComponent<ShellGarage>().SetWear(item.shellWear);
            if ((Model)item.model == Model.MetalGarage)
            {
                placed.root.GetComponent<MetalGarage>().Apply(item.garage, true);
                placed.localPickBounds = null;
            }
            if ((Model)item.model is Model.MetalGarage or Model.ShellGarage && !open &&
                placed.root.TryGetComponent<CourtyardPropSnow>(out var roof))
                roof.InitialRoof(snowAmount);
            if ((Model)item.model == Model.Kiosk)
            {
                KioskAppearance.ApplyTo(placed.root, item.kiosk);
                placed.localPickBounds = null;
            }
            if (item.house != null && placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                house.ApplyModelSettings(item.house);
            if (item.bench != null && placed.root.TryGetComponent<BenchMetalWear>(out var bench))
                item.bench.Apply(bench);
            if (item.model == (int)Model.Car && placed.root.TryGetComponent<VehiclePaint>(out var paint))
            {
                if (item.hasPaint) paint.Apply(item.paintIndex);
                paint.SetBeaconInstalled(!item.beaconRemoved);
                paint.BrushGuardInstalled = item.brushGuard;
            }
            if (item.model == (int)Model.Car && item.hasVehicleSetup &&
                placed.root.TryGetComponent<VehicleInteractions>(out var panels))
            {
                panels.GetComponent<VehicleController>().SetEngineRunning(item.engineRunning);
                panels.RestoreParkedPanels(item.openPanels);
                if (item.hasHeadlightSetting) panels.SetParkedHeadlights(item.headlightsOn);
            }
            if (item.model == (int)Model.Car && item.hasGrime && placed.root.TryGetComponent<VehicleGrime>(out var grime))
            {
                grime.Percent = item.grimePercent;
                grime.Tinting = item.windowTint;
            }
            if (item.model == (int)Model.Car && item.hasSnowCover &&
                placed.root.TryGetComponent<VehicleSnowCover>(out var cover))
            {
                // Older buses stored slush in snowPercent. Cars could have just the checkbox.
                bool legacyBus = item.source == BusSource && !item.hasBusSlush;
                int layer = legacyBus || item.snowPercent <= 0 ? 100 : item.snowPercent;
                cover.SetInitialPercent(item.snowCovered ? layer : 0);
            }
            if (item.source == BusSource && item.hasSnowCover && placed.root.TryGetComponent<VehicleGrime>(out var finish))
                finish.BusSnowPercent = item.hasBusSlush ? item.busSlushPercent :
                    !item.snowCovered ? 0 : item.snowPercent > 0 ? item.snowPercent : VehicleGrime.DefaultBusSnow;
            if (placed.booth)
            {
                placed.booth.SetEditing(open || item.noCollisions, item.boothOpening);
                placed.localPickBounds = null;
            }
            else if (placed.propBody) placed.propBody.isKinematic = open || item.noCollisions;
            ApplyCollisions(placed);
        }

        void Remove(PlacedObject placed, bool keepForUndo = false)
        {
            if (placed.crateBody)
            {
                fallingCrates.Remove(placed);
                if (placed.item.pile) MarkPile(placed.item.position);
                RemoveFromStack(placed);
            }
            if ((Model)placed.item.model == Model.StreetLamp) lampPosts.Remove(LampId(placed.item));
            objects.Remove(placed);
            if (selection.Remove(placed)) SyncSelection();
            byRoot.Remove(placed.root.transform);
            if (!string.IsNullOrEmpty(placed.item.original))
            {
                deleted.Add(placed.item.original);
                savedOriginals.Remove(placed.item.original);
                generated.Remove(placed.item.original);
            }
            if (placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)) house.RemovedFromLayout = true;
            placed.root.SetActive(false);
            if (!keepForUndo) ReleaseRemovedObject(placed);
        }

        void ReleaseRemovedObject(PlacedObject placed)
        {
            // Scene systems keep references to lamps, cars and the generated house hierarchy.
            bool retainOriginal = !string.IsNullOrEmpty(placed.item.original) &&
                (Model)placed.item.model is Model.Car or Model.StreetLamp or Model.Tree or Model.House or Model.FireCube;
            if (!placed.root || retainOriginal || placed.space) return;
            if (driver && driver.vehicles != null && placed.root.TryGetComponent<VehicleController>(out var car))
                driver.vehicles = Array.FindAll(driver.vehicles, candidate => candidate && candidate != car);
            Destroy(placed.root);
        }

        void ApplyDamage(PlacedObject placed, int percent)
        {
            placed.item.damage = Mathf.Clamp(percent, 0, 100);
            switch ((Model)placed.item.model)
            {
                case Model.Bench:
                    var bench = placed.root.GetComponent<BenchMetalWear>();
                    int boards = bench.Boards.Length;
                    int affected = Mathf.RoundToInt(boards * placed.item.damage / 100f);
                    int brokenLimit = 0;
                    foreach (var board in bench.Boards)
                        if (BenchMetalWear.IsSeatBoard(board)) brokenLimit++;
                    int missing = placed.item.damage == 100 ? boards : Mathf.Max(0, affected - brokenLimit);
                    bench.ApplyInitialBoards(missing, affected - missing);
                    break;
                case Model.Sandbox:
                    if (!placed.sandbox)
                    {
                        var root = placed.root;
                        if (root.GetComponent<MeshCollider>())
                        {
                            var replacement = Instantiate(sandboxPrefab, root.transform.position, root.transform.rotation, courtyard);
                            replacement.name = root.name;
                            byRoot.Remove(root.transform);
                            root.SetActive(false);
                            Destroy(root);
                            placed.root = replacement;
                            placed.snow = null;
                            byRoot.Add(replacement.transform, placed);
                        }

                        // Fracture the original model along its own axes before applying the placement yaw.
                        var yaw = placed.root.transform.rotation;
                        placed.root.transform.rotation = Quaternion.identity;
                        placed.sandbox = placed.root.AddComponent<SandboxDamage>();
                        placed.sandbox.InitializeCity(placed.item.damage, placed.item.sandboxSeed);
                        placed.root.transform.rotation = yaw;
                        var filters = placed.root.GetComponentsInChildren<MeshFilter>();
                        placed.sandboxColliders = new MeshCollider[filters.Length];
                        for (int i = 0; i < filters.Length; i++)
                        {
                            var filter = filters[i];
                            var collider = filter.gameObject.AddComponent<MeshCollider>();
                            collider.sharedMesh = filter.sharedMesh;
                            placed.sandboxColliders[i] = collider;
                        }
                    }
                    placed.sandbox.SetPercent(placed.item.damage);
                    foreach (var collider in placed.sandboxColliders)
                        collider.enabled = collider.GetComponent<MeshRenderer>().enabled;
                    ApplySnow(placed, geometryChanged: true);
                    break;
            }
        }

        readonly HashSet<GarageDents> editedDents = new();

        void Save()
        {
            if (cityReadFailed)
            {
                status = "Ошибка загрузки · автосохранение отключено";
                return;
            }
            // During a script reload Unity can discard the runtime tracking collections.
            if (!streets && Application.isPlaying && objects.Count == 0)
            {
                savePending = false;
                Debug.LogWarning("Список объектов двора пуст. Сохранение пропущено. Перезапусти сцену.");
                return;
            }
            foreach (var dents in editedDents)
                if (dents) dents.SaveInitial();
            editedDents.Clear();
            var layout = CaptureLayout();
            try
            {
                StoreLayout(JsonUtility.ToJson(layout));
                PlayerPrefs.Save();
                savePending = false;
                cityWriteFailed = false;
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or PlayerPrefsException)
            {
                status = "Не удалось сохранить город";
                Debug.LogWarning(e.Message);
                cityWriteFailed = true;
                savePending = false;
            }
        }

        Layout CaptureLayout()
        {
            CaptureChangedHouseSettings();
            var layout = new Layout { version = 2, format = CurrentFormat,
                streets = streets ? streets.plan : null, deleted = new List<string>(deleted),
                destinationSize = DestinationSize,
                hasDestination = CityDestination.HasValue, destination = CityDestination.GetValueOrDefault(),
                houseEnvironment = houseEnvironment, hasStartPoint = hasStartPoint, startPoint = startPoint };
            layout.lampWires.AddRange(lampWires);
            layout.items.AddRange(deferredCopies);
            layout.items.AddRange(unbuilt);
            layout.terrain.AddRange(terrainEdits);
            foreach (var placed in objects)
            {
                if (string.IsNullOrEmpty(placed.item.original)) layout.items.Add(placed.item);
                else if (!placed.space || open || !districtsReady || savedOriginals.ContainsKey(placed.item.original))
                    savedOriginals[placed.item.original] = placed.item;
            }
            layout.items.AddRange(savedOriginals.Values);
            return layout;
        }

        void CaptureChangedHouseSettings() => CaptureHouseChanges(objects);

        void CaptureHouseChanges(List<PlacedObject> candidates)
        {
            CaptureHouseEnvironment();
            foreach (var placed in candidates)
            {
                if ((Model)placed.item.model != Model.House || !placed.root || !placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)) continue;
                var saved = placed.item.house;
                if (saved != null && saved.gazoprovod == house.gazoprovod && saved.schoolBays == house.schoolBays &&
                    saved.schoolFloors == house.SchoolFloors &&
                    saved.seed == house.seed && saved.entrances == house.Sections &&
                    saved.panelFacade == house.panelFacade && saved.flatRoof == house.flatRoof &&
                    saved.tripleLandingWindows == house.tripleLandingWindows &&
                    saved.glazing == house.glazing && saved.grilles == house.grilles && saved.wear == house.wear &&
                    saved.litWindows == house.litWindows && saved.roofWear == house.roofWear &&
                    saved.downpipeWear == house.downpipeWear && saved.icicleAmount == house.icicleAmount) continue;
                placed.localPickBounds = null;
                placed.item.house = house.CaptureSettings();
                savePending = true;
            }
        }

        void CaptureHouseEnvironment()
        {
            if (!weather || restoreHouseEnvironmentPending) return;
            int count = weather.ConfiguredHouseCount;
            float snow = weather.HouseSnowAmount;
            if (houseEnvironment != null && houseEnvironment.count == count && houseEnvironment.snowAmount == snow) return;
            if (houseEnvironment != null) savePending = true;
            houseEnvironment = new HouseEnvironment { version = 1, count = count, snowAmount = snow };
        }

        void RestoreHouseEnvironment()
        {
            if (!restoreHouseEnvironmentPending || !weather) return;
            // All Start methods must finish before applying these settings: atmosphere
            // binding initializes the houses and otherwise overwrites restored values.
            restoreHouseEnvironmentPending = false;
            weather.SetHouseCount(houseEnvironment.count);
            weather.SetHouseSnowAmount(houseEnvironment.snowAmount);
        }

        static Rect ToggleRect => new(16, 112, 200, 28);
        static Rect PanelRect => new(16, 144, 340, Mathf.Max(72, Mathf.Min(375, Screen.height - 154)));
        internal TopDownCamera ViewController => !textFieldActive && !paintMenu && grabbed == null && !selecting
            && !brushing ? cameraMode : null;

        internal bool MenuOpen => enabled && open && cameraMode && cameraMode.FreeMode && SceneModeSwitch.InterfaceVisible;
        internal bool PointerOverMenu(Vector2 pointer) => enabled && cameraMode && SceneModeSwitch.InterfaceVisible &&
            (!open && ((streets || cameraMode.FreeMode) && ToggleRect.Contains(pointer) || streets && RoadsRect.Contains(pointer)) ||
             cameraMode.FreeMode && open && (paintMenu || PanelRect.Contains(pointer) || !terrainMode && SceneListRect.Contains(pointer) ||
                SceneModeSwitch.ToolbarArea.Contains(pointer) ||
                SceneModeSwitch.OverTimeControls(pointer) ||
                new Rect(12, 12, 80, 28).Contains(pointer)));

        bool hideInterfaceOnExit;

        void SetOpen(bool value)
        {
            CancelFence();
            if (streets) streets.Ground?.SetEditing(value || streets.enabled);
            if (value && streets) RestoreDistricts(true);
            if (value && !SceneModeSwitch.InterfaceVisible)
            {
                hideInterfaceOnExit = true;
                SceneModeSwitch.InterfaceVisible = true;
            }
            // EnterRoads closes the object panel but keeps the editor session alive.
            else if (!value && hideInterfaceOnExit && !(streets && streets.enabled))
            {
                SceneModeSwitch.InterfaceVisible = false;
                hideInterfaceOnExit = false;
            }
            selecting = false;
            EndGrab(cancel: false);
            CancelTerrainAction();
            hovered = null;
            if (!value) RestoreVisibility();
            open = value;
            SetEditorWeather(open || (streets && streets.enabled));
            ResetPropPhysics();
            HideCratePreview();
            paintMenu = null;
            tool = Tool.Select;
            status = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            EndGrab(cancel: false);
            CaptureChangedHouseSettings();
            if (savePending) Save();
        }

        PedestrianPopulation pedestrians;

        void OnDisable()
        {
            CancelFence();
            if (previousMaximumDelta > 0)
            {
                Time.maximumDeltaTime = previousMaximumDelta;
                previousMaximumDelta = 0;
            }
            if (CityDialog == this) CityDialog = null;
            if (districtsReady) RestoreDistricts(false);
            selecting = false;
            RestoreVisibility();
            Camera.onPostRender -= DrawWorldGrid;
            HideCratePreview();
            HideTerrainPreview();
            scatterStroke = null;
            ClearTraffic();
            EndGrab(cancel: false);
            CaptureChangedHouseSettings();
            if (savePending) Save();
        }

        internal void HandlePlacementShortcut(bool direct)
        {
            if (!ReelsMode.Active && cameraMode && (direct || SceneModeSwitch.InterfaceVisible) && (!open || !textFieldActive))
            {
                if (streets || direct)
                    SetPlacement(!open);
                else if (cameraMode.FreeMode)
                    SetOpen(!open);
            }
        }

        static readonly Unity.Profiling.ProfilerMarker updateMarker = new("Driving.CityUpdate");
        static readonly Unity.Profiling.ProfilerMarker residentsMarker = new("Driving.Residents");
        static readonly Unity.Profiling.ProfilerMarker pileMarker = new("Driving.Pile");
        static readonly Unity.Profiling.ProfilerMarker worldSyncMarker = new("Driving.SyncWorldObjects");
        static readonly Unity.Profiling.ProfilerMarker saveMarker = new("Driving.SaveCity");
        static readonly Unity.Profiling.ProfilerMarker backupMarker = new("Driving.BackupCity");
        static readonly Unity.Profiling.ProfilerMarker captureMarker = new("Driving.CaptureHouseChanges");
        void Update()
        {
            using var measure = updateMarker.Auto();
            if (restoringCity) return;
            if (streets) using (backupMarker.Auto()) CheckCityBackup();
            if (streets && (open || streets.enabled || !driver || !driver.isActiveAndEnabled))
                ClearTraffic();
            else if (streets && !SceneModeSwitch.IsPaused)
            {
                if (!weather || !weather.TrafficOff) UpdateStreetCars();
                if (weather && weather.PedestriansOff)
                {
                    pedestrians?.Clear();
                    pedestrians = null;
                }
                else if (gopnikPrefab && womanPrefab)
                {
                    pedestrians ??= new PedestrianPopulation(streets, driver, residents, gopnikPrefab, womanPrefab, youngWomanPrefab);
                    pedestrians.Update(Time.deltaTime);
                }
            }
            if (!SceneModeSwitch.IsPaused) using (residentsMarker.Auto()) residents.Advance(driver, Time.deltaTime);
            using (pileMarker.Auto()) UpdatePile();
            RestoreHouseEnvironment();
            if (worldObjectsDirty) using (worldSyncMarker.Auto()) SyncWorldObjects();
            double streamUntil = Time.realtimeSinceStartupAsDouble + .0015;
            RefreshDistricts();
            StreamDistricts(streamUntil);
            using (captureMarker.Auto()) CaptureHouseChanges(districtsReady ? awakeProps : objects);
            if (selection.RemoveAll(p => !p.root || !p.hidden && !p.root.activeInHierarchy) > 0) SyncSelection();
            if (scatterStroke != null && (!DesktopInput.LeftHeld || tool != Tool.Scatter || !open))
                scatterStroke = null;
            if (tool == Tool.Scatter && (!open || SceneModeSwitch.ChoosingView)) HideTerrainPreview();
            if (!DesktopInput.LeftHeld)
            {
                settingsUndoTarget = null;
                if (savePending) using (saveMarker.Auto()) Save();
            }
            if (SceneModeSwitch.ChoosingView) return;
            if (DesktopInput.Pressed(Key.B)) HandlePlacementShortcut(DesktopInput.CityEditorShortcut);
            if (!cameraMode || !cameraMode.FreeMode || !SceneModeSwitch.InterfaceVisible)
            {
                if (open) SetOpen(false);
                return;
            }
            if (!open) return;
            if (paintMenu)
            {
                if (selected == null || paintMenu.gameObject != selected.root || DesktopInput.Pressed(Key.Escape))
                    paintMenu = null;
                return;
            }
            if (!terrainMode && !textFieldActive && (DesktopInput.Held(Key.LeftCtrl) || DesktopInput.Held(Key.RightCtrl) ||
                DesktopInput.Held(Key.LeftCommand) || DesktopInput.Held(Key.RightCommand)))
            {
                if (DesktopInput.Pressed(Key.C) && selected != null) CopySelected();
                if (DesktopInput.Pressed(Key.V) && clipboard != null) PasteOnce();
            }
            if (DesktopInput.Pressed(Key.Escape))
            {
                if (selecting) selecting = false;
                else if (terrainMode && (hasRoadStart || brushing))
                {
                    CancelTerrainAction();
                    status = null;
                }
                else if (grabbed != null) EndGrab(cancel: true);
                else if (tool != Tool.Select) ChooseTool(Tool.Select);
                else if (streets) SetPlacement(false);
                else SetOpen(false);
                return;
            }

            Vector2 pointer = new(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y);
            var overUi = PointerOverMenu(pointer);
            hovered = null;
            hotAxis = -1;
            if (terrainMode)
            {
                UpdateTerrainPointer(overUi);
                return;
            }
            if (grabbed != null)
            {
                if (!DesktopInput.LeftHeld) EndGrab(cancel: false);
                else if (!overUi && !DesktopInput.RightHeld) Drag(pointer);
                return;
            }
            if (selecting)
            {
                selectionEnd = pointer;
                if (DesktopInput.RightHeld || Cursor.lockState == CursorLockMode.Locked) selecting = false;
                else if (!DesktopInput.LeftHeld) FinishSelection(pointer);
                return;
            }
            if (!textFieldActive && !DesktopInput.RightHeld && FrameSelectionPressed)
            {
                FrameSelection();
                return;
            }
            if (DrawingFence)
            {
                UpdateFence(pointer, overUi || Cursor.lockState == CursorLockMode.Locked || DesktopInput.RightHeld);
                return;
            }
            if (tool == Tool.Scatter)
            {
                if (overUi || Cursor.lockState == CursorLockMode.Locked || DesktopInput.RightHeld)
                {
                    HideTerrainPreview();
                    scatterStroke = null;
                }
                else
                {
                    var brushRay = view.ScreenPointToRay(DesktopInput.Position);
                    if (DesktopInput.LeftPressed) ClickMap(brushRay, pointer);
                    else UpdateScatter(brushRay, false);
                }
                return;
            }
            if (overUi || Cursor.lockState == CursorLockMode.Locked || DesktopInput.RightHeld)
                return;

            var ray = view.ScreenPointToRay(DesktopInput.Position);
            int axis = HandlesAt(pointer, false, out var direction);
            hotAxis = axis;
            if (axis >= 0)
            {
                if (DesktopInput.LeftPressed) BeginAxisGrab(pointer, axis, direction);
                return;
            }
            if (DesktopInput.LeftPressed && (tool == Tool.Select ||
                (tool is Tool.Move or Tool.Rotate && (OffsetCrate || ToggleKey))))
                BeginSelection(ray, pointer, OffsetCrate, ToggleKey);
            else if (DesktopInput.LeftPressed) ClickMap(ray, pointer, OffsetCrate);
            else if (tool is Tool.Select or Tool.Move or Tool.Rotate) hovered = Pick(ray);
            else if (tool == Tool.Place && model == Model.Crate && StackTarget(ray, OffsetCrate, out var support, out var point))
                ShowCratePreview(point, support.item.Rotation);
        }

        internal void ClickMap(Ray ray, Vector2 pointer, bool offset = false)
        {
            clearFieldFocus = true;
            status = null;
            if (DrawingFence)
            {
                if (TryGround(ray, out var end)) FencePoint(SnapPoint(end), pointer);
                else status = "Кликни по земле";
                return;
            }
            if (tool == Tool.Scatter)
            {
                UpdateScatter(ray, true);
                return;
            }
            if (tool == Tool.Place && model == Model.Crate && StackTarget(ray, offset, out var support, out var target))
            {
                PlaceObject(Model.Crate, target, null, support);
                HideCratePreview();
                return;
            }
            if (tool is Tool.Select or Tool.Move or Tool.Rotate || (tool == Tool.Place && selected != null && Pick(ray) == selected))
            {
                if (tool != Tool.Place)
                {
                    SelectOne(Pick(ray), offset, ToggleKey);
                    if (offset || ToggleKey) return;
                }
                if (tool == Tool.Select || selected == null || !SafeToEdit(selected)) return;
                if (tool == Tool.Rotate) BeginGrab(pointer, selected.root.transform.position);
                else if (TryGround(ray, out var ground)) BeginGrab(pointer, ground);
                return;
            }
            if (!TryGround(ray, out var point))
            {
                status = "Кликни по земле";
                return;
            }

            point = SnapPoint(point);
            if (!InsideMap(point)) return;
            if (tool == Tool.StartPoint)
            {
                SetStartPoint(point);
                return;
            }
            if (tool == Tool.Destination)
            {
                SetDestination(point);
                return;
            }
            Place(model, point, carSource);
        }

        static (Model, string) PlacementKey(Model type, string source) =>
            (type, type is Model.Car or Model.House ? source : null);

        internal void SetSelectedBoothOpening(float value)
        {
            if (selected == null || (Model)selected.item.model != Model.PhoneBooth) return;
            RememberSettings(selected);
            var booth = selected.root.GetComponent<PhoneBooth>();
            booth.ApplyOpening(value);
            selected.item.boothOpening = booth.Opening;
            selected.localPickBounds = null;
            savePending = true;
        }

        void RememberDefaults(Item item)
        {
            placementDefaults[PlacementKey((Model)item.model, item.source)] = item;
        }

        internal void Place(Model type, Vector3 point, string source = null) => PlaceObject(type, point, source, null);

        void PlaceObject(Model type, Vector3 point, string source, PlacedObject support, int fenceCount = 1, float fenceYaw = 0)
        {
            placementDefaults.TryGetValue(PlacementKey(type, source), out var previous);
            var item = previous?.Copy() ?? new Item { model = (int)type };
            item.position = point;
            if (type == Model.Fence)
            {
                item.fenceCount = fenceCount;
                item.fenceReversed = false;
                item.Angles = Vector3.up * fenceYaw;
            }
            item.manualHeight = item.pile = item.falling = false;
            item.noCollisions = false;
            item.source = item.original = item.copyId = null;
            item.houseNumber = 0;
            bool usePreview = support != null && cratePreview && cratePreview.gameObject.activeSelf &&
                previewSource.Equals(item.crate);
            if (type == Model.Crate)
            {
                item.stackOn = null;
                if (usePreview) item.crate.seed = cratePreview.LayoutSeed;
                if (support == null) item.position = ObjectGround(point, item);
                else item.Angles = support.item.Angles;
            }
            if (IsTyre(type)) item.position = ObjectGround(point, item);
            if (type == Model.Tree) item.source = TreeSource;
            if (type == Model.StreetLamp) item.source = LampSource;
            if (type == Model.House)
            {
                item.source = source;
                item.copyId = Guid.NewGuid().ToString("N");
            }
            if (type == Model.Car)
            {
                if (streets && !item.hasSnowCover)
                {
                    item.hasSnowCover = true;
                    item.snowCovered = streets.plan.cover != Streets.Cover.Dry;
                }
                item.source = source;
                item.position += Vector3.up * (.06f + (source == BusSource ? ArticulatedBus.GroundOffset : 0));
                item.copyId = Guid.NewGuid().ToString("N");
            }
            revealSettings = selected == null || tool != Tool.Place || model != type || carSource != source;
            var added = Spawn(item, variant: !usePreview);
            if (added == null) return;
            SelectOne(added);
            if (support != null) AttachCrate(selected, support);
            RememberDefaults(item);
            RememberPlacement(selected);
            model = type;
            carSource = source;
            tool = Tool.Place;
            Save();
        }

        void BeginGrab(Vector2 pointer, Vector3 ground)
        {
            dragAxis = -1;
            grabbed = selected;
            grabPointer = pointer;
            grabStart = grabbed.root.transform.position;
            grabOffset = grabStart - ground;
            moving = false;
        }

        static int RotationStep => DesktopInput.Held(Key.LeftShift) || DesktopInput.Held(Key.RightShift) ? 5 : 1;

        internal static int SnapYaw(float degrees)
        {
            int step = RotationStep;
            return Mathf.RoundToInt(Mathf.Repeat(degrees, 360) / step) * step % 360;
        }

        void Drag(Vector2 pointer)
        {
            if (!moving && (pointer - grabPointer).sqrMagnitude < 16f) return;
            if (tool == Tool.Rotate)
            {
                BeginVehicleEdit();
                previewAngles = grabbed.item.Angles;
                float delta = dragAxis < 0 ? (pointer.x - grabPointer.x) * .5f : Vector2.Dot(pointer - grabPointer, axisScreen);
                previewAngles[RotationAxis] = SnapYaw(previewAngles[RotationAxis] + delta);
                if (grabbed.crateBody) MoveStack(grabbed, grabStart, previewAngles, false);
                else SetPose(grabbed, grabStart, previewAngles);
                moving = true;
                return;
            }
            if (dragAxis >= FirstPlane)
            {
                DragOnPlane(pointer);
                return;
            }
            if (dragAxis >= 0)
            {
                var point = grabStart;
                point[dragAxis] += Vector2.Dot(pointer - grabPointer, axisScreen) / axisScreen.sqrMagnitude;
                if (GridSnap) point[dragAxis] = Mathf.Round(point[dragAxis] / GridStep) * GridStep;
                MoveGrab(point);
                return;
            }
            if (!TryGround(view.ScreenPointToRay(DesktopInput.Position), out var ground)) return;
            MoveGrab(ground);
        }

        void BeginVehicleEdit()
        {
            if (!moving && grabbed.root.TryGetComponent<VehicleController>(out var car))
            {
                grabbedBody = car.GetComponent<Rigidbody>();
                wasKinematic = grabbedBody.isKinematic;
                if (car.TryGetComponent<ArticulatedBus>(out var bus)) bus.SetEditing(true);
                else grabbedBody.isKinematic = true;
            }
        }

        void MoveGrab(Vector3 ground)
        {
            var point = dragAxis >= 0 ? ground : SnapPoint(ground + grabOffset);
            if (!InsideMap(point)) return;
            if (dragAxis < 0 && !grabbed.space)
            {
                if (!grabbed.item.manualHeight && ((Model)grabbed.item.model == Model.Crate || IsTyre((Model)grabbed.item.model))) point.y = ground.y;
                point = ObjectGround(point, grabbed.item);
            }
            if (grabbed.crateBody)
            {
                dragSupport = dragAxis >= 0 ? null : FindCrateUnder(point, grabbed);
                if (dragSupport != null) point = StackPoint(dragSupport, point, OffsetCrate);
                MoveStack(grabbed, point, grabbed.item.Angles, false);
                moving = true;
                return;
            }
            BeginVehicleEdit();
            if (grabbed.root.TryGetComponent<ArticulatedBus>(out var movingBus))
                movingBus.SetPose(point, grabbed.root.transform.rotation);
            grabbed.root.transform.position = point;
            if (grabbedBody) grabbedBody.position = point;
            moving = true;
        }

        void EndGrab(bool cancel)
        {
            if (grabbed == null) return;
            if (!grabbed.root) { grabbed = null; return; }
            if (grabbedBody)
            {
                if (grabbed.root.TryGetComponent<ArticulatedBus>(out var bus)) bus.SetEditing(false);
                else grabbedBody.isKinematic = wasKinematic;
                grabbedBody = null;
            }
            if (tool == Tool.Rotate && moving)
            {
                // Commit once on release so a drag creates one undo entry.
                bool commit = !cancel && previewAngles != grabbed.item.Angles;
                if (commit) RememberObjectState(grabbed, grabStart);
                var angles = commit ? previewAngles : grabbed.item.Angles;
                if (grabbed.crateBody) MoveStack(grabbed, grabStart, angles, commit);
                else
                {
                    grabbed.item.Angles = angles;
                    SetPose(grabbed, grabStart, angles);
                }
                if (commit) Save();
            }
            else if (grabbed.crateBody && moving)
            {
                if (cancel) MoveStack(grabbed, grabStart, grabbed.item.Angles, false);
                else
                {
                    RememberObjectState(grabbed);
                    if (dragAxis >= 0) grabbed.item.manualHeight = true;
                    MoveStack(grabbed, grabbed.root.transform.position, grabbed.item.Angles, true);
                    AttachCrate(grabbed, dragSupport);
                    Save();
                }
                dragSupport = null;
            }
            else if (cancel) SetPose(grabbed, grabStart, grabbed.item.Angles);
            else if (moving)
            {
                RememberObjectState(grabbed, grabStart);
                if (dragAxis >= 0) grabbed.item.manualHeight = true;
                Vector3 position = grabbed.root.transform.position;
                grabbed.item.position = grabbed.space ? grabbed.space.InverseTransformPoint(position) : position;
                SetPose(grabbed, position, grabbed.item.Angles);
                Save();
            }
            grabbed = null;
            moving = false;
        }

        bool TryGround(Ray ray, out Vector3 point)
        {
            var hits = Physics.RaycastAll(ray, 1000, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            point = default;
            foreach (var hit in hits)
            {
                if (hit.distance >= nearest || FindOwner(hit.transform) != null || hit.rigidbody ||
                    hit.normal.y < .75f || hit.point.y > .55f ||
                    !InsideMap(hit.point)) continue;
                nearest = hit.distance;
                point = hit.point + Vector3.up * .02f;
            }
            return nearest < float.PositiveInfinity;
        }

        PlacedObject Pick(Ray ray)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, pickHits, 1000, ~0, QueryTriggerInteraction.Collide)) == pickHits.Length)
                Array.Resize(ref pickHits, pickHits.Length * 2);
            float nearest = 1000f;
            PlacedObject picked = null;
            for (int i = 0; i < count; i++)
            {
                var hit = pickHits[i];
                if (hit.distance >= nearest) continue;
                var owner = FindOwner(hit.collider.transform);
                if (owner == null || hit.collider.isTrigger && (Model)owner.item.model is not (Model.StreetLamp or Model.Lilac)) continue;
                nearest = hit.distance;
                picked = owner;
            }

            // Some visible parts (foliage, rails, bench boards) have no picking collider.
            foreach (var placed in objects)
            {
                if (!placed.root || !placed.root.activeInHierarchy || placed == picked) continue;
                var root = placed.root.transform;
                if (!placed.localPickBounds.HasValue) placed.localPickBounds = MeasureLocalBounds(placed);
                var localRay = new Ray(root.InverseTransformPoint(ray.origin),
                    root.worldToLocalMatrix.MultiplyVector(ray.direction));
                if (!placed.localPickBounds.Value.IntersectRay(localRay)) continue;
                placed.root.GetComponentsInChildren(false, pickRenderers);
                // The snow mesh spans the whole rink, including the empty playing area.
                var rinkSnow = (Model)placed.item.model == Model.HockeyRink && root.TryGetComponent<CourtyardPropSnow>(out var snow)
                    ? snow.CoverRenderer : null;
                foreach (var part in pickRenderers)
                {
                    if (part == rinkSnow) continue;
                    if (!PickableRenderer(part) || !part.bounds.IntersectRay(ray, out float distance) ||
                        distance >= nearest || FindOwner(part.transform) != placed) continue;
                    var partRay = new Ray(part.worldToLocalMatrix.MultiplyPoint3x4(ray.origin),
                        part.worldToLocalMatrix.MultiplyVector(ray.direction));
                    if (!part.localBounds.IntersectRay(partRay, out float along)) continue;
                    distance = Vector3.Distance(ray.origin, part.localToWorldMatrix.MultiplyPoint3x4(partRay.GetPoint(along)));
                    if (distance >= nearest) continue;
                    nearest = distance;
                    picked = placed;
                }
            }
            return picked;
        }

        static bool PickableRenderer(Renderer part) =>
            part.enabled && (part is MeshRenderer || part is SkinnedMeshRenderer);

        Bounds MeasureLocalBounds(PlacedObject placed)
        {
            var root = placed.root.transform;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            placed.root.GetComponentsInChildren(false, pickRenderers);
            foreach (var part in pickRenderers)
            {
                if (!PickableRenderer(part) || FindOwner(part.transform) != placed) continue;
                var matrix = root.worldToLocalMatrix * part.localToWorldMatrix;
                var local = part.localBounds;
                for (int i = 0; i < 8; i++)
                    bounds.Encapsulate(matrix.MultiplyPoint3x4(BoundsCorner(local, i)));
            }
            return bounds;
        }

        static Vector3 BoundsCorner(Bounds bounds, int i) => bounds.center + Vector3.Scale(bounds.extents,
            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));

        bool TryScreenBounds(PlacedObject placed, out Rect rect)
        {
            rect = default;
            if (!placed.root || !placed.root.activeInHierarchy) return false;
            Bounds bounds = placed.localPickBounds ?? MeasureLocalBounds(placed);
            placed.localPickBounds = bounds;
            Vector2 lo = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 hi = new(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                var screen = view.WorldToScreenPoint(placed.root.transform.TransformPoint(BoundsCorner(bounds, i)));
                if (screen.z <= 0) return false;
                Vector2 pt = new(screen.x, Screen.height - screen.y);
                lo = Vector2.Min(lo, pt);
                hi = Vector2.Max(hi, pt);
            }
            rect = Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
            return rect.width > 0 && rect.height > 0;
        }

        PlacedObject FindOwner(Transform hit)
        {
            for (var part = hit; part && part != courtyard; part = part.parent)
                if (byRoot.TryGetValue(part, out var placed)) return placed;
            return null;
        }

        void OnGUI()
        {
            if (CityDialog || restoringCity) return;
            if (!cameraMode || !SceneModeSwitch.InterfaceVisible || (!streets && !cameraMode.FreeMode)) return;
            using var flatButtons = FlatButtons.Use();
            // Keep one control order for layout, input and repaint. While the
            // menu is open its scroll wheel and clicks belong only to the list.
            var input = Event.current;
            bool capture = paintMenu && (input.isMouse || input.type == EventType.ScrollWheel);
            var eventType = input.type;
            if (capture) input.type = EventType.Ignore;
            DrawPlacementPanel();
            if (tool == Tool.Rotate && moving && grabbed != null && eventType == EventType.Repaint)
                DrawAngleLabel(input.mousePosition);
            if (capture) input.type = eventType;
            if (paintMenu && selected?.root != paintMenu.gameObject) paintMenu = null;
            if (paintMenu) DrawPaintMenu();
            if (capture && input.type != EventType.Used) input.Use();
        }

        void SwitchTab(EditorTab next)
        {
            selecting = false;
            if (next == activeTab) return;
            CancelFence();
            EndGrab(cancel: false);
            CancelTerrainAction();
            activeTab = next;
            tool = Tool.Select;
            status = null;
            scroll = Vector2.zero;
        }

        internal void ChooseTool(Tool next)
        {
            CancelFence();
            selecting = false;
            scatterStroke = null;
            EndGrab(cancel: false);
            if (terrainMode) SwitchTab(EditorTab.Objects);
            HideCratePreview();
            HideTerrainPreview();
            clearFieldFocus = true;
            hovered = null;
            status = null;
            tool = next;
        }

        internal void DrawToolbar()
        {
            GUI.enabled &= !paintMenu && !driver.IsTransitioning;
            var bar = new SceneModeSwitch.CityToolbar(4, 7);
            if (bar.Button("Объекты", !terrainMode) && terrainMode) SwitchTab(EditorTab.Objects);
            if (bar.Button("Ландшафт", terrainMode))
            {
                if (streets) EnterRoads();
                else SwitchTab(EditorTab.Terrain);
            }
            bar.ObjectTools(this, terrainMode ? null : tool);
            bar.GridTools(this);
            bar.Lighting(this);
            if (streets && library != null)
            {
                if (bar.Button("Города")) ShowCities();
                if (bar.Button("Сохранить"))
                {
                    EndGrab(cancel: false);
                    Save();
                    if (!cityWriteFailed && !cityReadFailed) status = "Сохранено · " + library.Find(cityId).name;
                }
            }
            else
            {
                if (bar.Button("Открыть")) ImportLayout();
                if (bar.Button("Сохранить")) ExportLayout();
            }
        }

        void DrawObjectTabs()
        {
            var row = GUILayoutUtility.GetRect(new GUIContent(YardTabs[0]), GUI.skin.button, GUILayout.ExpandWidth(true));
            const float gap = 4;
            // Leave room for the longer plants label by keeping the NPC tab compact.
            float step = (row.width + gap) / YardTabs.Length;
            float left = row.x;
            for (int i = 0; i < YardTabs.Length; i++)
            {
                var tab = (EditorTab)i;
                float width = step + (tab == EditorTab.Npc ? -18 : tab == EditorTab.Plants ? 18 : 0);
                var rect = new Rect(left, row.y, width - gap, row.height);
                left += width;
                if (SceneModeSwitch.CityToolbar.TextButton(rect, YardTabs[i], activeTab == tab))
                    SwitchTab(tab);
            }
        }

        void DrawPlacementPanel()
        {
            if (!open && streets)
            {
                bool previous = GUI.enabled;
                GUI.enabled = previous && !driver.IsTransitioning && !SceneModeSwitch.IsPaused;
                if (GUI.Button(ToggleRect, "Расстановка объектов · B")) SetPlacement(!open);
                if (GUI.Button(RoadsRect, "Редактор дорог")) EnterRoads();
                GUI.enabled = previous;
            }
            else if (!open && GUI.Button(ToggleRect, "Расстановка объектов · B")) SetOpen(!open);
            if (!open) return;
            if (clearFieldFocus) { GUI.FocusControl(null); GUIUtility.keyboardControl = 0; clearFieldFocus = false; }
            if (!terrainMode && tool is not (Tool.StartPoint or Tool.Destination))
            {
                DrawSelection();
                if (Event.current.type == EventType.Repaint) HandlesAt(Event.current.mousePosition, true, out _);
            }
            if (!terrainMode) DrawSceneList();
            textFieldActive = EditingSeedField();
            HandleUndoKey();
            if (!terrainMode)
            {
                HandleClipboardKeys();
                HandleDeleteKey(Event.current);
            }
            GUILayout.BeginArea(PanelRect, GUI.skin.box);
            if (tool is Tool.Place or Tool.Scatter)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(DrawingFence ? FenceHint : tool == Tool.Scatter ? "Веди кистью · ЛКМ" : model == Model.Crate ? "Ящик · Shift — сдвиг" : "Ставим · " + ModelNames[(int)model]);
                if (GUILayout.Button("Завершить · Esc", GUILayout.Width(130))) ChooseTool(Tool.Select);
                GUILayout.EndHorizontal();
                if (model == Model.Crate) DrawScatterControls();
            }
            if (!terrainMode)
            {
                if (tool is Tool.Select or Tool.Move or Tool.Rotate) DrawLampWireButton();
                DrawCatalogHeader();
            }
            scroll = GUILayout.BeginScrollView(scroll);
            if (terrainMode)
            {
                DrawTerrainTools();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }
            DrawCatalog();

            if (selected != null && selected.root && selected.root.activeInHierarchy && !Locked(selected))
            {
                GUILayout.Space(6);
                GUILayout.Label(SelectionLabel(selected));
                bool pallet = selected.crateBody && selected.item.crate.pallet;
                bool ignore = GUILayout.Toggle(selected.item.noCollisions,
                    pallet ? "Закрепить палет и сохранить снег" : "Не участвовать в коллизиях");
                if (ignore != selected.item.noCollisions)
                {
                    RememberSettings(selected);
                    selected.item.noCollisions = ignore;
                    savePending = true;
                }
                if (selected.item.model == (int)Model.Grandmother && GUILayout.Button("Сменить наряд"))
                    ChangeGrandmotherOutfit();
                // Reveal the controls once. Further placements keep the current slider in view.
                if (revealSettings && Event.current.type == EventType.Repaint)
                {
                    scroll.y = GUILayoutUtility.GetLastRect().y;
                    revealSettings = false;
                }
                if ((Model)selected.item.model == Model.Fence) DrawFenceSettings();
                if ((Model)selected.item.model == Model.Car &&
                    selected.root.TryGetComponent<VehicleInteractions>(out var panels))
                    DrawVehicleSetup(panels);
                if (selected.item.model == (int)Model.Car &&
                    selected.root.TryGetComponent<VehicleSnowCover>(out var cover))
                {
                    int percent = cover.InitialPercent;
                    GUILayout.Label(selected.item.source == BusSource ? $"Шапка снега · {percent}%" : $"Снег на машине · {percent}%");
                    int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(percent, 0, 100));
                    if (next != percent)
                    {
                        RememberSettings(selected);
                        cover.SetInitialPercent(next);
                        selected.item.CaptureSnow(selected.root);
                        savePending = true;
                    }
                }
                if (selected.root.TryGetComponent<KhrushchevkaWorkshop>(out var house) && house.DrawModelSettings(false))
                {
                    RememberSettings(selected);
                    selected.localPickBounds = null;
                    selected.item.house = house.CaptureSettings();
                    savePending = true;
                }
                if (selected.root.TryGetComponent<VehiclePaint>(out var paint) && paint.palette?.Length > 1)
                    DrawPaintPicker(paint);
                if (selected.root.TryGetComponent<ShellGarage>(out var shell) &&
                    shell.DrawWear(GUI.skin.label, out float shellWear))
                {
                    RememberSettings(selected);
                    selected.item.shellWear = shellWear;
                    shell.SetWear(shellWear);
                    savePending = true;
                }
                if (selected.root.TryGetComponent<PhoneBooth>(out var booth) &&
                    booth.DrawOpening(GUI.skin.label, out float opening))
                    SetSelectedBoothOpening(opening);
                if (selected.root.TryGetComponent<MetalGarage>(out var garage) &&
                    garage.Draw(GUI.skin.button, GUI.skin.label, out var garageSettings))
                {
                    RememberSettings(selected);
                    selected.item.garage = garageSettings;
                    garage.Apply(garageSettings);
                    selected.localPickBounds = null;
                    savePending = true;
                }
                if (selected.root.TryGetComponent<GarageDents>(out var dents) &&
                    dents.Draw(GUI.skin.label, GUI.skin.button, out int count, out int dentSeed))
                {
                    RememberSettings(selected);
                    selected.item.dentSeed = dentSeed;
                    selected.item.dentCount = count;
                    dents.Apply(selected.item.dentSeed, count);
                    editedDents.Add(dents);
                    savePending = true;
                }
                if ((Model)selected.item.model == Model.Kiosk)
                {
                    var settings = selected.item.kiosk;
                    if (settings.Draw(GUI.skin.button, GUI.skin.label))
                    {
                        RememberSettings(selected);
                        selected.item.kiosk = settings;
                        ApplySettings(selected);
                        savePending = true;
                    }
                }
                if ((Model)selected.item.model == Model.StreetLamp)
                    DrawLampSettings();
                if ((Model)selected.item.model == Model.TrafficLight)
                {
                    GUILayout.Label("Сигнал светофора");
                    SetSelectedSignal((SignalColour)GUILayout.SelectionGrid((int)selected.item.signal, TrafficLightModel.Labels, 3));
                    if (selected.item.signalSettings.Normalized().Draw(GUI.skin.label, GUI.skin.button, out var signalSettings))
                        SetSelectedSignalSettings(signalSettings);
                    DrawSignalSnow();
                }
                if ((Model)selected.item.model is Model.LargeSpruce or Model.NewYearSpruce)
                    DrawSpruceHeight();
                if ((Model)selected.item.model is Model.Linden or Model.Rowan) DrawTreeHeight();
                if ((Model)selected.item.model == Model.Crate)
                    DrawCrateSettings();
                if ((Model)selected.item.model is Model.Bench or Model.Sandbox)
                {
                    GUILayout.Label($"Разрушение {selected.item.damage}%");
                    int percent = Mathf.RoundToInt(GUILayout.HorizontalSlider(selected.item.damage, 0, 100));
                    if (percent != selected.item.damage)
                    {
                        RememberSettings(selected);
                        ApplyDamage(selected, percent);
                        if (selected.root.TryGetComponent<BenchMetalWear>(out var bench))
                            selected.item.bench = BenchSettings.Capture(bench);
                        savePending = true;
                    }
                }
                if (selected.root.TryGetComponent<BenchMetalWear>(out var benchFinish))
                    DrawBenchSettings(benchFinish);
                // Like paint and snow, dirt can change while the player occupies the car.
                if ((Model)selected.item.model == Model.Car && selected.root.TryGetComponent<VehicleGrime>(out var grime))
                {
                    GUILayout.Label($"Грязь {grime.Percent}%");
                    int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(grime.Percent, 0, 100));
                    if (next != grime.Percent) SetSelectedGrime(next);
                    var tint = grime.Tinting.DrawControls(GUI.skin.label);
                    if (!tint.Matches(grime.Tinting)) SetSelectedTint(tint);
                }
                bool uiEnabled = GUI.enabled;
                GUI.enabled = uiEnabled && SafeToEdit(selected);
                if (selected.item.source == BusSource && selected.root.TryGetComponent<VehicleGrime>(out var busFinish))
                {
                    GUILayout.Label($"Снег на стёклах и днище {busFinish.BusSnowPercent}%");
                    int snow = Mathf.RoundToInt(GUILayout.HorizontalSlider(busFinish.BusSnowPercent, 0, 100));
                    if (snow != busFinish.BusSnowPercent)
                    {
                        RememberSettings(selected);
                        busFinish.BusSnowPercent = snow;
                        selected.item.CaptureSnow(selected.root);
                        savePending = true;
                    }
                }
                if (GUILayout.Button("Копировать")) CopySelected();
                if (GUILayout.Button("Удалить · ⌫")) DeleteSelected();
                GUI.enabled = uiEnabled;
            }
            if (clipboard != null && GUILayout.Button("Вставить рядом")) PasteOnce();
            GUILayout.Label(status ?? (tool switch
            {
                Tool.Select => "ЛКМ — клик или рамка · Shift — добавить · Ctrl — переключить",
                Tool.Move => "Тяни за стрелку, квадрат плоскости или объект",
                Tool.Rotate => "Тяни за кольцо оси · Shift — шаг 5°",
                _ => "ЛКМ по земле — поставить · Esc — завершить"
            }));
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            if (CityDestination is Vector3 goal)
            {
                var pin = view.WorldToScreenPoint(goal);
                if (pin.z > 0) GUI.Box(new Rect(pin.x - 55, Screen.height - pin.y - 22, 110, 22), "Цель маршрута");
            }
            if (hasStartPoint)
            {
                var marker = view.WorldToScreenPoint(startPoint);
                if (marker.z > 0) GUI.Box(new Rect(marker.x - 42, Screen.height - marker.y - 22, 84, 22), "Старт");
            }
            if (selected == null || !selected.root || !selected.root.activeInHierarchy) return;
            if (tool is Tool.Move or Tool.Rotate || selecting) return;
            float height = (Model)selected.item.model switch { Model.House => 11f, Model.StreetLamp => 6.8f, _ => 1.05f };
            Vector3 label = view.WorldToScreenPoint(selected.root.transform.position + Vector3.up * height);
            if (label.z > 0)
                GUI.Box(new Rect(label.x - 55, Screen.height - label.y - 25, 110, 23), SelectionLabel(selected));
        }

        VehiclePaint paintMenu;
        Vector2 paintAnchor, paintScroll;
        const int PaintRow = 25;
        float paintWidth;

        static void DrawPaintSample(Rect row, Material material)
        {
            if (!material || Event.current.type != EventType.Repaint) return;
            var swatch = new Rect(row.x + 8, row.center.y - 7, 22, 14);
            GUI.DrawTexture(swatch, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Color.gray, 0, 2);
            var colour = material.HasProperty("_Color") ? material.color : Color.white;
            colour.a = 1;
            GUI.DrawTexture(new Rect(swatch.x+1, swatch.y+1, 20, 12), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, colour, 0, 1);
            if (material.HasProperty("_LowerBody") && material.GetVector("_LowerBody").x > 0)
                GUI.DrawTexture(new Rect(swatch.x+1, swatch.y+9, 20, 4), Texture2D.whiteTexture,
                    ScaleMode.StretchToFill, true, 0, material.GetColor("_StripeColor"), 0, 1);
        }

        void DrawPaintPicker(VehiclePaint paint)
        {
            var row = GUILayoutUtility.GetRect(1, PaintRow, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                paintAnchor = GUIUtility.GUIToScreenPoint(row.position);
                paintWidth = row.width;
            }
            if (GUI.Button(row, "Цвет · " + paint.ColourName))
            {
                paintMenu = paint;
                paintScroll = new Vector2(0, Mathf.Max(0, paint.colourIndex - 3) * PaintRow);
            }
            DrawPaintSample(row, paint.palette[paint.colourIndex]);
            GUI.Label(new Rect(row.xMax - 22, row.y + 2, 20, 22), paintMenu ? "▴" : "▾");
        }

        // Draw outside the panel's scroll clip. Open upwards near the bottom
        // of the screen and keep long factory palettes independently scrollable.
        void DrawPaintMenu()
        {
            var origin = GUIUtility.ScreenToGUIPoint(paintAnchor);
            float below = Screen.height - origin.y - PaintRow - 6;
            float above = origin.y - PanelRect.y;
            float full = paintMenu.palette.Length * PaintRow;
            bool up = below < full && above > below;
            float height = Mathf.Min(full, Mathf.Max(PaintRow, up ? above : below));
            var menu = new Rect(origin.x, up ? origin.y - height : origin.y + PaintRow, paintWidth, height);
            var evt = Event.current;
            if (evt.type == EventType.MouseDown && !menu.Contains(evt.mousePosition))
            {
                paintMenu = null;
                evt.Use();
                return;
            }
            GUI.DrawTexture(menu, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                new Color(.09f,.11f,.14f), 0, 2);
            float width = paintWidth - (full > height ? GUI.skin.verticalScrollbar.fixedWidth + 4 : 0);
            paintScroll = GUI.BeginScrollView(menu, paintScroll, new Rect(0, 0, width, full));
            int choice = -1;
            for (int i = 0; i < paintMenu.palette.Length; i++)
            {
                var row = new Rect(0, i * PaintRow, width, PaintRow);
                bool current = paintMenu.colourIndex == i;
                if (current || row.Contains(evt.mousePosition))
                    GUI.DrawTexture(row, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                        current ? FlatButtons.Selected : new Color(.21f,.24f,.28f), 0, 0);
                DrawPaintSample(row, paintMenu.palette[i]);
                var previous = GUI.contentColor;
                if (current) GUI.contentColor = FlatButtons.Ink;
                GUI.Label(new Rect(36, row.y + 2, width - 60, 22), paintMenu.ColourNameAt(i));
                if (current) GUI.Label(new Rect(width - 22, row.y + 2, 22, 22), "✓");
                GUI.contentColor = previous;
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) choice = i;
            }
            GUI.EndScrollView();
            if (choice >= 0)
            {
                paintMenu = null;
                SetSelectedPaint(choice);
            }
        }

        internal void SetSelectedBrushGuard(bool installed)
        {
            if (selected == null || !selected.root || !SafeToEdit(selected) ||
                !selected.root.TryGetComponent<VehiclePaint>(out var paint) || !paint.SupportsBrushGuard ||
                installed == paint.BrushGuardInstalled) return;
            RememberSettings(selected);
            selected.item.brushGuard = installed;
            paint.BrushGuardInstalled = installed;
            selected.localPickBounds = null;
            Save();
        }

        internal void SetSelectedGrime(int percent) => SetSelectedFinish(percent, null);
        internal void SetSelectedTint(VehicleWindowTint tint) => SetSelectedFinish(null, tint);

        void SetSelectedFinish(int? percent, VehicleWindowTint? tint)
        {
            if (selected == null || !selected.root || Locked(selected) || (driver && driver.IsTransitioning) ||
                (Model)selected.item.model != Model.Car ||
                !selected.root.TryGetComponent<VehicleGrime>(out var grime)) return;
            int next = Mathf.Clamp(percent ?? grime.Percent, 0, 100);
            var windows = tint ?? grime.Tinting;
            windows.Clamp();
            if (next == grime.Percent && windows.Matches(grime.Tinting)) return;
            RememberFinish(selected, grime);
            grime.Percent = next;
            grime.Tinting = windows;
            selected.item.CaptureGrime(selected.root);
            savePending = true;
        }

        internal void SetSelectedPaint(int index)
        {
            if (selected == null || !selected.root || !selected.root.TryGetComponent<VehiclePaint>(out var paint) ||
                paint.palette == null || (uint)index >= paint.palette.Length || !paint.palette[index] ||
                index == paint.colourIndex) return;
            RememberSettings(selected);
            paint.Apply(index);
            selected.item.hasPaint = true;
            selected.item.paintIndex = paint.colourIndex;
            selected.localPickBounds = null;
            Save();
        }

        internal void HandleDeleteKey(Event evt)
        {
            if (textFieldActive || evt.type != EventType.KeyDown) return;
            if ((evt.keyCode is KeyCode.Backspace or KeyCode.Delete) && DeleteSelected()) evt.Use();
        }

        bool DeleteSelected()
        {
            if (selection.Count == 0) return false;
            var targets = selection.FindAll(p => p.root && SafeToEdit(p));
            if (targets.Count == 0)
            {
                status = "Выбранные объекты защищены от удаления";
                return false;
            }
            EndGrab(cancel: true);
            DeleteWithUndo(targets);
            hovered = null;
            status = selection.Count == 0 ? $"Удалено объектов: {targets.Count}" :
                $"Удалено: {targets.Count} · Защищено: {selection.Count}";
            Save();
            return true;
        }

        internal void SetDestinationSize(MarkerSize size)
        {
            if (size == DestinationSize) return;
            var previous = DestinationSize;
            RememberUndo(() => { DestinationSize = previous; return true; });
            DestinationSize = size;
            Save();
        }

        internal void SetDestination(Vector3? point)
        {
            var previous = CityDestination;
            RememberUndo(() => { CityDestination = previous; return true; });
            CityDestination = point;
            tool = Tool.Select;
            status = point.HasValue ? "Цель маршрута сохранена" : "Цель маршрута удалена";
            Save();
        }

        void SetStartPoint(Vector3 point)
        {
            bool hadPoint = hasStartPoint;
            Vector3 previous = startPoint;
            RememberUndo(() => { hasStartPoint = hadPoint; startPoint = previous; return true; });
            startPoint = point + Vector3.up * .03f;
            hasStartPoint = true;
            tool = Tool.Select;
            status = "Точка старта сохранена";
            Save();
        }

        static readonly string[] PanelLabels =
            { "Передняя левая", "Передняя правая", "Задняя левая", "Задняя правая", "Капот", "Багажник" };

        static int PanelMask(VehicleInteractions panels)
        {
            int mask = 0;
            for (int i = 0; i < PanelLabels.Length; i++)
                if (panels.IsPanelOpen(i)) mask |= 1 << i;
            return mask;
        }

        void DrawVehicleSetup(VehicleInteractions panels)
        {
            bool enabledBefore = GUI.enabled;
            GUI.enabled = enabledBefore && SafeToEdit(selected);
            var item = selected.item;
            bool running = item.hasVehicleSetup ? item.engineRunning : panels.EngineRunning;
            int mask = item.hasVehicleSetup ? item.openPanels : PanelMask(panels);
            bool lights = item.hasHeadlightSetting ? item.headlightsOn :
                panels.ResolveHeadlights(weather && weather.VehicleLightsOn);
            GUILayout.BeginHorizontal();
            bool nextRunning = GUILayout.Toggle(running, "Двигатель заведён");
            bool nextLights = GUILayout.Toggle(lights, "Фары включены");
            GUILayout.EndHorizontal();
            if (panels.TryGetComponent<VehiclePaint>(out var paint) && paint.SupportsBrushGuard)
                SetSelectedBrushGuard(GUILayout.Toggle(paint.BrushGuardInstalled, "Кенгурятник"));
            if (paint && paint.HasRemovableBeacon)
            {
                bool installed = GUILayout.Toggle(!item.beaconRemoved, "Мигалка на крыше");
                if (installed != !item.beaconRemoved)
                {
                    RememberSettings(selected);
                    item.beaconRemoved = !installed;
                    paint.SetBeaconInstalled(installed);
                    Save();
                }
            }
            GUILayout.Label("Открыто при старте");
            int nextMask = mask;
            bool editable = GUI.enabled;
            int count = panels.ikarus ? IkarusEquipment.DoorCount : PanelLabels.Length;
            for (int i = 0; i < count; i++)
            {
                if (i % 2 == 0) GUILayout.BeginHorizontal();
                GUI.enabled = editable && (panels.ikarus || i < panels.panels.Length && panels.panels[i] && panels.panels[i].gameObject.activeSelf);
                bool opened = (mask & (1 << i)) != 0;
                string label = panels.ikarus ? $"Дверь {i+1}" : PanelLabels[panels.PanelLabelIndex(i)];
                if (GUILayout.Toggle(opened, label, GUILayout.ExpandWidth(true)) != opened) nextMask ^= 1 << i;
                if (i % 2 == 1) GUILayout.EndHorizontal();
            }
            GUI.enabled = enabledBefore;
            if (running != nextRunning || mask != nextMask || nextLights != lights)
                SetSelectedVehicleSetup(nextRunning, nextMask, nextLights);
        }

        internal void SetSelectedVehicleSetup(bool running, int mask, bool? headlights = null)
        {
            if (selected == null || !selected.root || (Model)selected.item.model != Model.Car || !SafeToEdit(selected)) return;
            RememberSettings(selected);
            selected.item.hasVehicleSetup = true;
            selected.item.engineRunning = running;
            if (headlights.HasValue)
            {
                selected.item.hasHeadlightSetting = true;
                selected.item.headlightsOn = headlights.Value;
            }
            selected.item.openPanels = mask & 63;
            ApplySettings(selected);
            Save();
        }

        internal void ChooseModel(Model type, string source = null)
        {
            CancelFence();
            selecting = false;
            HideTerrainPreview();
            SelectOne(null);
            hovered = null;
            model = type;
            carSource = source;
            tool = Tool.Place;
            status = null;
        }

        static string SelectionLabel(PlacedObject placed) =>
            placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)
                ? house.IsSchool ? "Школа" : house.gazoprovod ? "Газопровод, 9к1" : $"Дом №{house.houseNumber}" : ModelNames[placed.item.model];

        static void SetPose(PlacedObject placed, Vector3 position, Vector3 angles)
        {
            var rotation = Quaternion.Euler(angles) * placed.baseRotation;
            if (placed.space) rotation = placed.space.rotation * rotation;
            if (placed.root.TryGetComponent<ArticulatedBus>(out var bus))
                bus.SetPose(position, rotation);
            placed.root.transform.SetPositionAndRotation(position, rotation);
            var body = placed.propBody;
            VehicleController car = null;
            if (!body)
            {
                if (!placed.root.TryGetComponent(out car)) return;
                body = car.GetComponent<Rigidbody>();
            }
            body.position = position;
            body.rotation = rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            if (car) car.CaptureSpawnPose();
            else if (!body.isKinematic) body.Sleep();
        }

        void DrawAngleLabel(Vector2 pointer)
        {
            angleLabel ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold,
                padding = new RectOffset(), normal = { textColor = Color.white }
            };
            const float width = 64, height = 30;
            float x = pointer.x + 16;
            if (x + width > Screen.width) x = pointer.x - width - 16;
            var rect = new Rect(x, Mathf.Clamp(pointer.y - 36, 0, Screen.height - height), width, height);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                RotationStep == 5 ? FlatButtons.Selected : new Color(.07f,.1f,.14f,.95f), 0, 6);
            angleLabel.normal.textColor = RotationStep == 5 ? FlatButtons.Ink : Color.white;
            GUI.Label(rect, $"{"XYZ"[RotationAxis]} {previewAngles[RotationAxis]:0}°", angleLabel);
        }

        internal void SetSelectedYaw(int degrees)
        {
            if (selected == null || !selected.root || !SafeToEdit(selected)) return;
            RememberSettings(selected);
            var angles = selected.item.Angles;
            angles.y = Mathf.Repeat(degrees, 360);
            if (selected.crateBody) MoveStack(selected, selected.item.position, angles, true);
            else
            {
                selected.item.Angles = angles;
                SetPose(selected, selected.root.transform.position, angles);
            }
            savePending = true;
        }
    }
}
