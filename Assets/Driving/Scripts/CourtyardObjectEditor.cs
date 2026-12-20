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
        internal enum Model { Bench, Dome, Sandbox, Slide, Tree, Car, StreetLamp, House, Swing, Kiosk, RuinedWall, FireCube, Substation, Dumpster, Gopnik, Woman, Crate }
        enum Tool { Select, Place, StartPoint }

        [Serializable]
        sealed class Item
        {
            public string original, source, copyId;
            public int houseNumber, paintIndex;
            public bool hasPaint;
            // Older layouts inherit each car's own scene or prefab setting.
            public bool hasSnowCover, snowCovered;
            public bool hasVehicleSetup, engineRunning;
            public bool hasHeadlightSetting, headlightsOn;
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

            public void CaptureSnow(GameObject root)
            {
                if (model != (int)Model.Car || !root.TryGetComponent<VehicleSnowCover>(out var cover)) return;
                hasSnowCover = true;
                snowCovered = cover.covered;
            }
            public KhrushchevkaWorkshop.ModelSettings house;
            public BenchSettings bench;
            public StreetLampSettings lamp;
            public CrateSettings crate;
            public string stackOn;
            public int sandboxSeed;
            public int model;
            public Vector3 position;
            public float yaw;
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
            public List<string> deleted = new();
            public List<GroundEdit> terrain = new();
            public Streets.StreetPlan streets;
            public int version;
            public string format;
            public HouseEnvironment houseEnvironment;
            public bool hasStartPoint;
            public Vector3 startPoint;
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
            public MeshCollider[] sandboxColliders;
            public Bounds? localPickBounds;
        }

        const string KioskLampId = "lamp:kiosk";
        const string SaveKey = "DrivingPlayground.PlacedObjects.v1";
        static readonly string[] ModelNames = { "Скамейка", "Паутинка", "Песочница", "Горка", "Дерево", "Машина", "Фонарь", "Дом", "Качели-лодочка", "Ларёк", "Разрушенная кирпичная стена", "Куб с огнём", "Трансформаторная подстанция", "Мусорный контейнер", "Гопник", "Женщина", "Деревянный ящик" };
        static readonly Model[] NpcModels = { Model.Gopnik, Model.Woman };
        static readonly Model[] PlaceableModels = { Model.House, Model.Tree, Model.StreetLamp, Model.Bench, Model.Crate, Model.Dome, Model.Sandbox, Model.Slide, Model.Swing, Model.Kiosk, Model.RuinedWall, Model.Substation, Model.Dumpster };
        GameObject cratePrefab;
        [SerializeField] GameObject benchPrefab, domePrefab, sandboxPrefab, slidePrefab, swingPrefab, kioskPrefab, ruinedWallPrefab;
        [SerializeField] GameObject substationPrefab;
        [SerializeField] GameObject dumpsterPrefab;
        [SerializeField] GameObject gopnikPrefab;
        GameObject womanPrefab;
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
        enum EditorTab { Objects, Cars, Npc, Terrain }
        static readonly string[] EditorTabs = { "Объекты", "Машины", "NPC", "Дороги и снег" };
        EditorTab activeTab;
        bool terrainMode => activeTab == EditorTab.Terrain;

        const string VazSource = "catalog:vaz2107", Vaz2106Source = "catalog:vaz2106",
            Vaz2109Source = "catalog:vaz2109", MercedesSource = "catalog:w140";
        internal const string BusSource = "catalog:ikarus280";
        [SerializeField] GameObject vazPrefab, vaz2106Prefab, vaz2109Prefab, mercedesPrefab;
        [SerializeField] GameObject busPrefab;
        string carSource;
        bool hasStartPoint;
        Vector3 startPoint;
        internal void ConfigureBus(GameObject prefab) => busPrefab = prefab;

        internal void ConfigureCars(GameObject vaz2107, GameObject vaz2106, GameObject vaz2109, GameObject mercedes)
        {
            vazPrefab = vaz2107;
            vaz2106Prefab = vaz2106;
            vaz2109Prefab = vaz2109;
            mercedesPrefab = mercedes;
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
            womanPrefab = Resources.Load<GameObject>("BoxingGrandma");
            cratePrefab = Resources.Load<GameObject>("MarketCrate/Crate");
            if (vazPrefab) copySources[VazSource] = vazPrefab;
            if (vaz2106Prefab) copySources[Vaz2106Source] = vaz2106Prefab;
            if (vaz2109Prefab) copySources[Vaz2109Source] = vaz2109Prefab;
            if (mercedesPrefab) copySources[MercedesSource] = mercedesPrefab;
            if (busPrefab) copySources[BusSource] = busPrefab;
            if (streets)
            {
                copySources[TreeSource] = treeTemplate;
                copySources[LampSource] = lampTemplate;
            }
        }

        void OnEnable()
        {
#if UNITY_EDITOR
            // Hot reload restores the placed objects but not lookup dictionaries.
            if (streets && cameraMode && !copySources.ContainsKey(TreeSource))
            {
                RegisterTemplates();
                foreach (var placed in objects)
                {
                    if (!placed.root) continue;
                    byRoot[placed.root.transform] = placed;
                    if (!string.IsNullOrEmpty(placed.item.original)) generated[placed.item.original] = placed;
                }
                selected = hovered = grabbed = null;
                weather.HouseSnowChanged += SetSnowAmount;
                weather.HouseObjectsChanged += QueueWorldObjects;
            }
#endif
            if (streets && open && cameraMode) cameraMode.SetFreeMode(true);
            if (Application.isPlaying && gameObject.scene.path == SceneModeSwitch.GamePath)
                StreetLitter.EnsureInScene(gameObject.scene);
        }

        void Start()
        {
            cameraMode = GetComponent<TopDownCamera>();
            view = GetComponent<Camera>();
            courtyard = GameObject.Find(CourtyardHouseLayout.PlaygroundName)?.transform;
            if (!courtyard || !benchPrefab || !domePrefab || !sandboxPrefab || !domeMaterial || !slidePrefab)
            {
                enabled = false;
                return;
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
            Restore();
            if (streets)
            {
                driver.walker.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
                var spawn = hasStartPoint ? startPoint : Vector3.zero;
                driver.walker.SetWalking(true, OnGround(spawn, .05f));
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
                if (selected == old) selected = null;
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

        bool SafeToEdit(PlacedObject placed) => (Model)placed.item.model != Model.Car ||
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
            if (type == Model.Crate)
            {
                placed.snow.SetDepth(placed.above != null || placed.crateBody.Loose ? 0f : placed.item.crate.Depth(snowAmount));
                placed.localPickBounds = null;
                return;
            }
            if (type == Model.Bench)
            {
                placed.root.GetComponent<BenchMetalWear>().SetSnowDepth(snowAmount * BenchSnow.MaxDepth);
                return;
            }
            if (type is not (Model.Dome or Model.Sandbox or Model.Slide or Model.Swing or Model.RuinedWall or Model.Substation or Model.Dumpster)) return;
            if (!placed.snow) placed.snow = placed.root.GetComponent<CourtyardPropSnow>() ?? placed.root.AddComponent<CourtyardPropSnow>();
            if (geometryChanged) { placed.localPickBounds = null; placed.snow.Rebuild(); }
            float maxDepth = type switch { Model.Dome => .028f, Model.Swing => BenchSnow.MaxDepth, Model.RuinedWall => .025f, Model.Substation => .12f, _ => .045f };
            placed.snow.SetDepth(snowAmount * maxDepth);
        }

        void OnDestroy()
        {
            if (cratePreviewMaterial) Destroy(cratePreviewMaterial);
            if (cratePreview) Destroy(cratePreview.gameObject);
            if (terrainPreviewMaterial) Destroy(terrainPreviewMaterial);
            if (!weather) return;
            weather.HouseSnowChanged -= SetSnowAmount;
            weather.HouseObjectsChanged -= QueueWorldObjects;
        }

        PlacedObject Track(GameObject root, Item item, Transform space = null)
        {
            if (item.house == null && root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                item.house = house.CaptureSettings();
            var placed = new PlacedObject {
                root = root, item = item, space = space,
                baseRotation = Quaternion.Inverse(Quaternion.Euler(0, item.yaw, 0)) *
                    (space ? Quaternion.Inverse(space.rotation) * root.transform.rotation : root.transform.rotation)
            };
            objects.Add(placed);
            byRoot.Add(root.transform, placed);
            return placed;
        }

        GameObject PlacementPrefab(Model type) => type switch
        {
            Model.House => houseTemplate ? houseTemplate.gameObject : null,
            Model.Tree => treeTemplate,
            Model.StreetLamp => lampTemplate,
            Model.Bench => benchPrefab,
            Model.Crate => cratePrefab,
            Model.Dome => domePrefab,
            Model.Sandbox => sandboxPrefab,
            Model.Slide => slidePrefab,
            Model.Swing => swingPrefab,
            Model.Kiosk => kioskPrefab,
            Model.RuinedWall => ruinedWallPrefab,
            Model.Substation => substationPrefab,
            Model.Dumpster => dumpsterPrefab,
            Model.Gopnik => gopnikPrefab,
            Model.Woman => womanPrefab,
            _ => null
        };

        bool CanSpawn(Item item) => (Model)item.model switch
        {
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

        void Restore()
        {
            Layout saved;
            try
            {
                saved = streets ? ReadYard(PlayerPrefs.GetString(YardKey)) : ReadCurrentLayout<Layout>();
            }
            catch (ArgumentException)
            {
                status = "Не удалось прочитать сохранённую расстановку";
                saved = null;
            }
            if (streets) InitializeYard(saved);
            if (saved?.items == null) return;
            // An explicit marker distinguishes a saved zero from a missing legacy object.
            if (saved.houseEnvironment?.version == 1)
            {
                houseEnvironment = saved.houseEnvironment;
                restoreHouseEnvironmentPending = true;
            }
            hasStartPoint = saved.hasStartPoint && ValidStartPoint(saved.startPoint) && InsideMap(saved.startPoint);
            startPoint = saved.startPoint;
            if (saved.deleted != null) deleted.UnionWith(saved.deleted);
            if (saved.terrain != null) terrainEdits.AddRange(saved.terrain);

            var originals = new Dictionary<string, PlacedObject>();
            foreach (var existing in objects) originals.Add(existing.item.original, existing);

            foreach (var item in saved.items)
            {
                if (item == null || item.model < 0 || item.model >= ModelNames.Length) continue;
                // Legacy layouts omitted house snapshots. JsonUtility can materialize
                // those as zero-filled settings; captured houses always have 3–8 entrances.
                if (item.house != null && item.house.entrances < 3) item.house = null;
                if (string.IsNullOrEmpty(item.original))
                {
                    if (CanSpawn(item)) Spawn(item);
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
        }

        void RestoreItem(PlacedObject placed, Item item)
        {
            if (placed.crateBody)
            {
                MoveStack(placed, item.position, item.yaw, true);
                if (placed.item.stackOn != item.stackOn)
                    AttachCrate(placed, objects.Find(p => p.crateBody && p.item.copyId == item.stackOn));
            }
            if (placed.item.position != item.position || !Mathf.Approximately(placed.item.yaw, item.yaw))
                SetPose(placed, placed.space ? placed.space.TransformPoint(item.position) : item.position, item.yaw);
            if (placed.item.damage != item.damage && item.bench == null) ApplyDamage(placed, item.damage);
            placed.item = item;
            ApplySettings(placed);
        }

        PlacedObject Spawn(Item item)
        {
            var type = (Model)item.model;
            if (type == Model.House) return SpawnHouse(item);
            if (type is Model.Car or Model.Tree or Model.StreetLamp or Model.FireCube) return SpawnSceneCopy(item);

            var prefab = PlacementPrefab(type);
            var root = Instantiate(prefab, item.position, Quaternion.Euler(0, item.yaw, 0) * prefab.transform.rotation, courtyard);
            root.name = item.source == BusSource ? "Икарус-280" : ModelNames[item.model];
            if (type == Model.Crate)
            {
                if (string.IsNullOrEmpty(item.copyId)) item.copyId = Guid.NewGuid().ToString("N");
                if (item.crate.rows == 0) item.crate = CrateSettings.Default;
                root.AddComponent<MarketCrate>().Initialize(item.crate.seed);
                root.AddComponent<BoxCollider>();
            }
            if (type is Model.Gopnik or Model.Woman)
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
            if (root.TryGetComponent<BenchMetalWear>(out var bench))
            {
                bench.variantSeed = Mathf.RoundToInt(item.position.x * 173 + item.position.z * 59);
                bench.Apply();
            }
            Track(root, item);
            var placed = byRoot[root.transform];
            if (item.bench == null) ApplyDamage(placed, item.damage);
            ApplySettings(placed);
            if (type is not (Model.Sandbox or Model.Crate)) ApplySnow(placed);
            return placed;
        }

        PlacedObject SpawnHouse(Item item)
        {
            var template = houseTemplate ? houseTemplate : houses.GetComponentInChildren<KhrushchevkaWorkshop>(true);
            if (item.houseNumber < 30) item.houseNumber = nextHouseNumber;
            nextHouseNumber = Mathf.Max(nextHouseNumber, item.houseNumber + 1);
            var root = new GameObject($"Courtyard House {item.houseNumber}");
            root.SetActive(false);
            root.transform.SetParent(courtyard, false);
            root.transform.SetPositionAndRotation(item.position, Quaternion.Euler(0, item.yaw, 0));
            var house = root.AddComponent<KhrushchevkaWorkshop>();
            house.placedInWorld = true;
            house.houseNumber = item.houseNumber;
            house.palette = template.palette;
            house.courtyardBenchPrefab = template.courtyardBenchPrefab;
            house.snowAmount = snowAmount;
            house.night = weather ? weather.NightAmount : 0f;
            house.ApplyModelSettings(item.house ?? template.CaptureSettings());
            var placed = Track(root, item);
            root.SetActive(true);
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
            var root = Instantiate(template, item.position, Quaternion.Euler(0, item.yaw, 0) * baseRotation, courtyard);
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

        void ApplySettings(PlacedObject placed)
        {
            var item = placed.item;
            if ((Model)item.model == Model.Crate) ApplyCrate(placed);
            if ((Model)item.model == Model.StreetLamp && weather)
                weather.ApplyStreetLampSettings(placed.root, item.lamp);
            if (item.house != null && placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                house.ApplyModelSettings(item.house);
            if (item.bench != null && placed.root.TryGetComponent<BenchMetalWear>(out var bench))
                item.bench.Apply(bench);
            if (item.hasPaint && placed.root.TryGetComponent<VehiclePaint>(out var paint))
                paint.Apply(item.paintIndex);
            if (item.model == (int)Model.Car && item.hasVehicleSetup &&
                placed.root.TryGetComponent<VehicleInteractions>(out var panels))
            {
                panels.GetComponent<VehicleController>().SetEngineRunning(item.engineRunning);
                panels.RestoreParkedPanels(item.openPanels);
                if (item.hasHeadlightSetting) panels.SetParkedHeadlights(item.headlightsOn);
            }
            if (item.model == (int)Model.Car && item.hasSnowCover &&
                placed.root.TryGetComponent<VehicleSnowCover>(out var cover))
                cover.covered = item.snowCovered;
        }

        void Remove(PlacedObject placed, bool keepForUndo = false)
        {
            if (placed.crateBody) RemoveFromStack(placed);
            objects.Remove(placed);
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
                    bench.SetMissingBoards(missing);
                    bench.SetBrokenBoards(affected - missing);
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
                        placed.sandbox.Initialize(0, placed.item.sandboxSeed);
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

        void Save()
        {
            // During a script reload Unity can discard the runtime tracking collections.
            if (!streets && Application.isPlaying && objects.Count == 0)
            {
                savePending = false;
                Debug.LogWarning("Список объектов двора пуст. Сохранение пропущено. Перезапусти сцену.");
                return;
            }
            var layout = CaptureLayout();
            PlayerPrefs.SetString(LayoutKey, JsonUtility.ToJson(layout));
            PlayerPrefs.Save();
            savePending = false;
        }

        Layout CaptureLayout()
        {
            CaptureChangedHouseSettings();
            var layout = new Layout { version = 2, format = CurrentFormat,
                streets = streets ? streets.plan : null, deleted = new List<string>(deleted),
                houseEnvironment = houseEnvironment, hasStartPoint = hasStartPoint, startPoint = startPoint };
            layout.items.AddRange(deferredCopies);
            layout.terrain.AddRange(terrainEdits);
            foreach (var placed in objects)
            {
                if (string.IsNullOrEmpty(placed.item.original)) layout.items.Add(placed.item);
                else savedOriginals[placed.item.original] = placed.item;
            }
            layout.items.AddRange(savedOriginals.Values);
            return layout;
        }

        void CaptureChangedHouseSettings()
        {
            CaptureHouseEnvironment();
            foreach (var placed in objects)
            {
                if (!placed.root || !placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)) continue;
                var saved = placed.item.house;
                if (saved != null && saved.seed == house.seed && saved.entrances == house.Sections &&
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
        internal bool MenuOpen => enabled && open && cameraMode && cameraMode.FreeMode && SceneModeSwitch.InterfaceVisible;
        internal bool PointerOverMenu(Vector2 pointer) => enabled && cameraMode && SceneModeSwitch.InterfaceVisible &&
            ((streets || cameraMode.FreeMode) && ToggleRect.Contains(pointer) || streets && RoadsRect.Contains(pointer) ||
             cameraMode.FreeMode && open && PanelRect.Contains(pointer));

        void SetOpen(bool value)
        {
            EndGrab(cancel: false);
            CancelTerrainAction();
            hovered = null;
            open = value;
            ResetCratePhysics();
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
        bool trafficViewPending = true;

        void OnDisable()
        {
            HideCratePreview();
            ClearTraffic();
            EndGrab(cancel: false);
            CaptureChangedHouseSettings();
            if (savePending) Save();
        }

        void Update()
        {
            // Both the saved layout and the follow camera are initialized in Start, in either order.
            if (streets && trafficViewPending)
            {
                trafficViewPending = false;
                StartTrafficView();
            }
            if (streets && (open || streets.enabled || !driver || !driver.isActiveAndEnabled))
                ClearTraffic();
            else if (streets && !SceneModeSwitch.IsPaused)
            {
                UpdateStreetCars();
                if (gopnikPrefab && womanPrefab)
                {
                    pedestrians ??= new PedestrianPopulation(streets, driver, residents, gopnikPrefab, womanPrefab);
                    pedestrians.Update(Time.deltaTime);
                }
            }
            if (!SceneModeSwitch.IsPaused) residents.Advance(driver, Time.deltaTime);
            RestoreHouseEnvironment();
            if (worldObjectsDirty) SyncWorldObjects();
            CaptureChangedHouseSettings();
            if (selected != null && (!selected.root || !selected.root.activeInHierarchy)) selected = null;
            if (!DesktopInput.LeftHeld)
            {
                settingsUndoTarget = null;
                if (savePending) Save();
            }
            if (streets && SceneModeSwitch.InterfaceVisible && DesktopInput.Pressed(Key.B) && (!open || !textFieldActive))
                SetPlacement(!open);
            if (!cameraMode || !cameraMode.FreeMode || !SceneModeSwitch.InterfaceVisible)
            {
                if (open) SetOpen(false);
                return;
            }
            if (!streets && DesktopInput.Pressed(Key.B)) SetOpen(!open);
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
                if (terrainMode && (hasRoadStart || brushing))
                {
                    CancelTerrainAction();
                    status = null;
                }
                else if (grabbed != null) EndGrab(cancel: true);
                else if (tool != Tool.Select) { tool = Tool.Select; status = null; }
                else if (streets) SetPlacement(false);
                else SetOpen(false);
                return;
            }

            Vector2 pointer = new(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y);
            var overUi = PointerOverMenu(pointer) || SceneModeSwitch.ToolbarArea.Contains(pointer) ||
                new Rect(Screen.width * .5f - 235, 72, 470, 28).Contains(pointer) ||
                new Rect(12, 12, 80, 28).Contains(pointer);
            hovered = null;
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
            if (overUi || Cursor.lockState == CursorLockMode.Locked || DesktopInput.RightHeld)
                return;

            var ray = view.ScreenPointToRay(DesktopInput.Position);
            if (DesktopInput.LeftPressed) ClickMap(ray, pointer, OffsetCrate);
            else if (tool == Tool.Select) hovered = Pick(ray);
            else if (tool == Tool.Place && model == Model.Crate && StackTarget(ray, OffsetCrate, out var support, out var point))
                ShowCratePreview(point, support.item.yaw);
        }

        internal void ClickMap(Ray ray, Vector2 pointer, bool offset = false)
        {
            clearFieldFocus = true;
            status = null;
            if (tool == Tool.Place && model == Model.Crate && StackTarget(ray, offset, out var support, out var target))
            {
                PlaceObject(Model.Crate, target, null, support);
                HideCratePreview();
                return;
            }
            if (tool == Tool.Select || (tool == Tool.Place && selected != null && Pick(ray) == selected))
            {
                if (tool == Tool.Select) selected = Pick(ray);
                if (selected != null && SafeToEdit(selected) && TryGround(ray, out var ground))
                    BeginGrab(pointer, ground);
                return;
            }
            if (!TryGround(ray, out var point))
            {
                status = "Кликни по земле";
                return;
            }

            if (tool == Tool.StartPoint)
            {
                SetStartPoint(point);
                return;
            }
            Place(model, point, carSource);
        }

        static (Model, string) PlacementKey(Model type, string source) =>
            (type, type == Model.Car ? source : null);

        void RememberDefaults(Item item)
        {
            placementDefaults[PlacementKey((Model)item.model, item.source)] = item;
        }

        internal void Place(Model type, Vector3 point, string source = null) => PlaceObject(type, point, source, null);

        void PlaceObject(Model type, Vector3 point, string source, PlacedObject support)
        {
            placementDefaults.TryGetValue(PlacementKey(type, source), out var previous);
            var item = previous?.Copy() ?? new Item { model = (int)type };
            item.position = point;
            item.source = item.original = item.copyId = null;
            item.houseNumber = 0;
            bool usePreview = support != null && cratePreview && cratePreview.gameObject.activeSelf &&
                previewSource.Equals(item.crate);
            if (type == Model.Crate)
            {
                item.stackOn = null;
                if (usePreview) item.crate.seed = cratePreview.LayoutSeed;
                if (support == null) item.position = ObjectGround(point, item);
                else item.yaw = support.item.yaw;
            }
            if (type == Model.Sandbox) item.sandboxSeed = Guid.NewGuid().GetHashCode();
            if (type == Model.Bench && item.bench != null) item.bench = item.bench.Variant(benchPrefab.GetComponent<BenchMetalWear>());
            if (type == Model.Tree) item.source = TreeSource;
            if (type == Model.StreetLamp) item.source = LampSource;
            if (type == Model.House)
            {
                item.copyId = Guid.NewGuid().ToString("N");
                if (item.house != null) item.house = item.house.Variant();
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
            selected = Spawn(item);
            if (support != null) AttachCrate(selected, support);
            if (type == Model.Crate && previous != null && !usePreview)
            {
                var crate = selected.root.GetComponent<MarketCrate>();
                crate.ShuffleDamage();
                item.crate.seed = crate.LayoutSeed;
            }
            RememberDefaults(item);
            RememberPlacement(selected);
            model = type;
            carSource = source;
            tool = Tool.Place;
            Save();
        }

        void BeginGrab(Vector2 pointer, Vector3 ground)
        {
            grabbed = selected;
            grabPointer = pointer;
            grabStart = grabbed.root.transform.position;
            grabOffset = grabStart - ground;
            moving = false;
        }

        void Drag(Vector2 pointer)
        {
            if (!moving && (pointer - grabPointer).sqrMagnitude < 16f) return;
            if (!TryGround(view.ScreenPointToRay(DesktopInput.Position), out var ground)) return;
            MoveGrab(ground);
        }

        void MoveGrab(Vector3 ground)
        {
            var point = ground + grabOffset;
            if (!InsideMap(point)) return;
            if (!grabbed.space)
            {
                if ((Model)grabbed.item.model == Model.Crate) point.y = ground.y;
                point = ObjectGround(point, grabbed.item);
            }
            if (grabbed.crateBody)
            {
                dragSupport = FindCrateUnder(point, grabbed);
                if (dragSupport != null) point = StackPoint(dragSupport, point, OffsetCrate);
                MoveStack(grabbed, point, grabbed.item.yaw, false);
                moving = true;
                return;
            }
            if (!moving && grabbed.root.TryGetComponent<VehicleController>(out var car))
            {
                grabbedBody = car.GetComponent<Rigidbody>();
                wasKinematic = grabbedBody.isKinematic;
                if (car.TryGetComponent<ArticulatedBus>(out var bus)) bus.SetEditing(true);
                else grabbedBody.isKinematic = true;
            }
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
            if (grabbed.crateBody && moving)
            {
                if (cancel) MoveStack(grabbed, grabStart, grabbed.item.yaw, false);
                else
                {
                    RememberObjectState(grabbed);
                    MoveStack(grabbed, grabbed.root.transform.position, grabbed.item.yaw, true);
                    AttachCrate(grabbed, dragSupport);
                    Save();
                }
                dragSupport = null;
            }
            else if (cancel) SetPose(grabbed, grabStart, grabbed.item.yaw);
            else if (moving)
            {
                RememberObjectState(grabbed, grabStart);
                Vector3 position = grabbed.root.transform.position;
                grabbed.item.position = grabbed.space ? grabbed.space.InverseTransformPoint(position) : position;
                SetPose(grabbed, position, grabbed.item.yaw);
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
                if (owner == null || hit.collider.isTrigger && (Model)owner.item.model != Model.StreetLamp) continue;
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
                foreach (var part in pickRenderers)
                {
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

        void DrawSelectionFrame(PlacedObject placed, Color color)
        {
            if (placed == null || !placed.root || !placed.root.activeInHierarchy || Event.current.type != EventType.Repaint) return;
            Bounds bounds = placed.localPickBounds ?? MeasureLocalBounds(placed);
            placed.localPickBounds = bounds;
            Vector2 lo = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 hi = new(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                var screen = view.WorldToScreenPoint(placed.root.transform.TransformPoint(BoundsCorner(bounds, i)));
                if (screen.z <= 0) return;
                Vector2 pt = new(screen.x, Screen.height - screen.y);
                lo = Vector2.Min(lo, pt);
                hi = Vector2.Max(hi, pt);
            }
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(lo.x,lo.y,hi.x-lo.x,2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(lo.x,hi.y,hi.x-lo.x,2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(lo.x,lo.y,2,hi.y-lo.y), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(hi.x,lo.y,2,hi.y-lo.y), Texture2D.whiteTexture);
            GUI.color = old;
        }

        PlacedObject FindOwner(Transform hit)
        {
            for (var part = hit; part && part != courtyard; part = part.parent)
                if (byRoot.TryGetValue(part, out var placed)) return placed;
            return null;
        }

        void OnGUI()
        {
            if (!cameraMode || !SceneModeSwitch.InterfaceVisible || (!streets && !cameraMode.FreeMode)) return;
            // Keep one control order for layout, input and repaint. While the
            // menu is open its scroll wheel and clicks belong only to the list.
            var input = Event.current;
            bool capture = paintMenu && (input.isMouse || input.type == EventType.ScrollWheel);
            var eventType = input.type;
            if (capture) input.type = EventType.Ignore;
            DrawPlacementPanel();
            if (capture) input.type = eventType;
            if (paintMenu && selected?.root != paintMenu.gameObject) paintMenu = null;
            if (paintMenu) DrawPaintMenu();
            if (capture && input.type != EventType.Used) input.Use();
        }

        void DrawPlacementPanel()
        {
            if (streets)
            {
                bool previous = GUI.enabled;
                GUI.enabled = previous && !driver.IsTransitioning && !SceneModeSwitch.IsPaused;
                if (GUI.Button(ToggleRect, open ? "В игру · B" : "Расстановка объектов · B")) SetPlacement(!open);
                if (GUI.Button(RoadsRect, "Редактор дорог")) EnterRoads();
                GUI.enabled = previous;
            }
            else if (GUI.Button(ToggleRect, open ? "Закрыть расстановку · B" : "Расстановка объектов · B")) SetOpen(!open);
            if (!open) return;
            if (clearFieldFocus) { GUI.FocusControl(null); GUIUtility.keyboardControl = 0; clearFieldFocus = false; }
            if (!terrainMode && tool != Tool.StartPoint)
            {
                DrawSelectionFrame(selected, new Color(1f,.78f,.2f));
                if (hovered != selected) DrawSelectionFrame(hovered, new Color(.35f,.92f,1f));
            }
            textFieldActive = EditingSeedField();
            HandleUndoKey();
            if (!terrainMode)
            {
                HandleClipboardKeys();
                var evt = Event.current;
                if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Backspace &&
                    !EditingSeedField() && DeleteSelected()) evt.Use();
            }
            GUILayout.BeginArea(PanelRect, GUI.skin.box);
            if (tool == Tool.Place)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(model == Model.Crate ? "Ящик · Shift — сдвиг" : "Ставим · " + ModelNames[(int)model]);
                if (GUILayout.Button("Завершить · Esc", GUILayout.Width(130))) { tool = Tool.Select; status = null; }
                GUILayout.EndHorizontal();
            }
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Сохранить JSON")) ExportLayout();
            if (GUILayout.Button("Открыть JSON")) ImportLayout();
            GUILayout.EndHorizontal();
            var nextTab = (EditorTab)GUILayout.Toolbar((int)activeTab, streets ? YardTabs : EditorTabs);
            if (nextTab != activeTab)
            {
                EndGrab(cancel: false);
                CancelTerrainAction();
                activeTab = nextTab;
                tool = Tool.Select;
                status = null;
                scroll = Vector2.zero;
            }
            if (terrainMode)
            {
                DrawTerrainTools();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }
            if (activeTab == EditorTab.Cars)
            {
                GUILayout.Label("Добавить на карту");
                if (vazPrefab && GUILayout.Button("ВАЗ-2107")) ChooseCar(VazSource);
                if (vaz2106Prefab && GUILayout.Button("ВАЗ-2106")) ChooseCar(Vaz2106Source);
                if (vaz2109Prefab && GUILayout.Button("ВАЗ-2109")) ChooseCar(Vaz2109Source);
                if (mercedesPrefab && GUILayout.Button("Mercedes W140")) ChooseCar(MercedesSource);
                if (busPrefab && GUILayout.Button("Икарус-280")) ChooseCar(BusSource);
            }
            else
            {
                if (activeTab == EditorTab.Objects && GUILayout.Button("Точка старта игрока"))
                {
                    tool = Tool.StartPoint;
                    status = "Кликни по земле, где герой появится при запуске";
                }
                GUILayout.Label("Добавить на карту");
                foreach (var option in activeTab == EditorTab.Npc ? NpcModels : PlaceableModels)
                    if (PlacementPrefab(option) && GUILayout.Button(ModelNames[(int)option]))
                    {
                        ChooseModel(option);
                    }
            }

            if (selected != null && selected.root && selected.root.activeInHierarchy)
            {
                GUILayout.Space(6);
                GUILayout.Label(SelectionLabel(selected));
                // Reveal the controls once. Further placements keep the current slider in view.
                if (revealSettings && Event.current.type == EventType.Repaint)
                {
                    scroll.y = GUILayoutUtility.GetLastRect().y;
                    revealSettings = false;
                }
                if ((Model)selected.item.model == Model.Car &&
                    selected.root.TryGetComponent<VehicleInteractions>(out var panels))
                    DrawVehicleSetup(panels);
                if (selected.item.model == (int)Model.Car &&
                    selected.root.TryGetComponent<VehicleSnowCover>(out var cover))
                {
                    bool covered = GUILayout.Toggle(cover.covered, "Машина покрыта снегом");
                    if (covered != cover.covered)
                    {
                        RememberSettings(selected);
                        cover.covered = covered;
                        selected.item.CaptureSnow(selected.root);
                        Save();
                    }
                }
                if (selected.root.TryGetComponent<KhrushchevkaWorkshop>(out var house) && house.DrawModelSettings(false))
                {
                    RememberSettings(selected);
                    selected.localPickBounds = null;
                    selected.item.house = house.CaptureSettings();
                    savePending = true;
                }
                if (selected.root.TryGetComponent<VehiclePaint>(out var paint) && paint.palette?.Length > 0)
                    DrawPaintPicker(paint);
                if ((Model)selected.item.model == Model.StreetLamp)
                    DrawLampSettings();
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
                bool uiEnabled = GUI.enabled;
                GUI.enabled = uiEnabled && SafeToEdit(selected);
                DrawRotation();
                if (GUILayout.Button("Копировать")) CopySelected();
                if (GUILayout.Button("Удалить · ⌫")) DeleteSelected();
                GUI.enabled = uiEnabled;
            }
            if (clipboard != null && GUILayout.Button("Вставить рядом")) PasteOnce();
            GUILayout.Label(status ?? (tool == Tool.Select
                ? "ЛКМ — выбрать или перетащить · ⌘C / ⌘V / ⌘Z"
                : "ЛКМ по земле — поставить · Esc — завершить"));
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            if (hasStartPoint)
            {
                var marker = view.WorldToScreenPoint(startPoint);
                if (marker.z > 0) GUI.Box(new Rect(marker.x - 42, Screen.height - marker.y - 22, 84, 22), "Старт");
            }
            if (selected == null || !selected.root || !selected.root.activeInHierarchy) return;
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
                        current ? new Color(.10f,.35f,.34f) : new Color(.21f,.24f,.28f), 0, 0);
                DrawPaintSample(row, paintMenu.palette[i]);
                GUI.Label(new Rect(36, row.y + 2, width - 60, 22), paintMenu.ColourNameAt(i));
                if (current) GUI.Label(new Rect(width - 22, row.y + 2, 22, 22), "✓");
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) choice = i;
            }
            GUI.EndScrollView();
            if (choice >= 0)
            {
                paintMenu = null;
                SetSelectedPaint(choice);
            }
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

        bool DeleteSelected()
        {
            if (selected == null || !selected.root || !SafeToEdit(selected)) return false;
            EndGrab(cancel: true);
            DeleteWithUndo(selected);
            selected = hovered = null;
            Save();
            return true;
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
            GUILayout.Label("Открыто при старте");
            int nextMask = mask;
            bool editable = GUI.enabled;
            for (int i = 0; i < PanelLabels.Length; i++)
            {
                if (i % 2 == 0) GUILayout.BeginHorizontal();
                GUI.enabled = editable && i < panels.panels.Length && panels.panels[i] && panels.panels[i].gameObject.activeSelf;
                bool opened = (mask & (1 << i)) != 0;
                if (GUILayout.Toggle(opened, PanelLabels[i], GUILayout.ExpandWidth(true)) != opened) nextMask ^= 1 << i;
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

        void ChooseCar(string source) => ChooseModel(Model.Car, source);

        internal void ChooseModel(Model type, string source = null)
        {
            selected = hovered = null;
            model = type;
            carSource = source;
            tool = Tool.Place;
            status = null;
        }

        static string SelectionLabel(PlacedObject placed) =>
            placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)
                ? $"Дом №{house.houseNumber}" : ModelNames[placed.item.model];

        static void SetPose(PlacedObject placed, Vector3 position, float yaw)
        {
            var rotation = Quaternion.Euler(0, yaw, 0) * placed.baseRotation;
            if (placed.space) rotation = placed.space.rotation * rotation;
            if (placed.root.TryGetComponent<ArticulatedBus>(out var bus))
                bus.SetPose(position, rotation);
            placed.root.transform.SetPositionAndRotation(position, rotation);
            if (!placed.root.TryGetComponent<VehicleController>(out var car)) return;
            var body = car.GetComponent<Rigidbody>();
            body.position = position;
            body.rotation = rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            car.CaptureSpawnPose();
        }

        void DrawRotation()
        {
            int angle = Mathf.RoundToInt(Mathf.Repeat(selected.item.yaw, 360)) % 360;
            GUILayout.Label($"Поворот · {angle}°   (колесо ±1°)");
            int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(angle, 0, 359));
            // Narrow panels may have fewer than 360 pixels. The wheel can
            // still reach every degree without scrolling the object list.
            var evt = Event.current;
            if (GUI.enabled && evt.type == EventType.ScrollWheel && evt.delta.y != 0 &&
                GUILayoutUtility.GetLastRect().Contains(evt.mousePosition))
            {
                next = (angle + (evt.delta.y < 0 ? 1 : 359)) % 360;
                evt.Use();
            }
            if (next != angle && GUI.enabled) SetSelectedYaw(next);
        }

        internal void SetSelectedYaw(int degrees)
        {
            if (selected == null || !selected.root || !SafeToEdit(selected)) return;
            RememberSettings(selected);
            float yaw = Mathf.Repeat(degrees, 360);
            if (selected.crateBody) MoveStack(selected, selected.item.position, yaw, true);
            else
            {
                selected.item.yaw = yaw;
                SetPose(selected, selected.root.transform.position, yaw);
            }
            savePending = true;
        }
    }
}
