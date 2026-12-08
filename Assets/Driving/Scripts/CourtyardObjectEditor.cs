using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(TopDownCamera), typeof(Camera))]
    public sealed partial class CourtyardObjectEditor : MonoBehaviour
    {
        enum Model { Bench, Dome, Sandbox, Slide, Tree, Car, StreetLamp, House }
        enum Tool { Select, Place, Paste }

        [Serializable]
        sealed class Item
        {
            public string original, source, copyId;
            public int houseNumber, paintIndex;
            public bool hasPaint;
            public KhrushchevkaWorkshop.ModelSettings house;
            public BenchSettings bench;
            public int model;
            public Vector3 position;
            public float yaw;
            public int damage;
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
            public int version;
            public string format;
            public HouseEnvironment houseEnvironment;
        }

        sealed class PlacedObject
        {
            public GameObject root;
            public Item item;
            public Quaternion baseRotation;
            public Transform space;
            public SandboxDamage sandbox;
            public CourtyardPropSnow snow;
            public MeshCollider[] sandboxColliders;
        }

        const string SaveKey = "DrivingPlayground.PlacedObjects.v1";
        static readonly string[] ModelNames = { "Скамейка", "Паутинка", "Песочница", "Горка", "Дерево", "Машина", "Фонарь", "Дом" };
        [SerializeField] GameObject benchPrefab, domePrefab, sandboxPrefab, slidePrefab;
        [SerializeField] Material domeMaterial;

        readonly HashSet<string> deleted = new();
        readonly Dictionary<string, Item> savedOriginals = new();
        readonly Dictionary<string, PlacedObject> generated = new();
        readonly Dictionary<string, GameObject> copySources = new();
        readonly List<Item> deferredCopies = new();
        Item clipboard;
        int nextHouseNumber = 30;
        Transform houses;
        bool worldObjectsDirty;
        const int PlaceableModelCount = (int)Model.Slide + 1;
        readonly List<PlacedObject> objects = new();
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
        PlacedObject selected;
        bool open, savePending;
        Tool tool;
        Model model;
        string status;
        Vector2 scroll;

        internal void Configure(GameObject bench, GameObject dome, GameObject sandbox, Material metal, GameObject slide)
        {
            benchPrefab = bench;
            domePrefab = dome;
            sandboxPrefab = sandbox;
            domeMaterial = metal;
            slidePrefab = slide;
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
                else if (child.name == "Half-broken sandbox") type = Model.Sandbox;
                else continue;

                Track(child.gameObject, new Item {
                    original = child.name, model = (int)type, position = child.position,
                    yaw = child.eulerAngles.y, damage = type == Model.Sandbox ? 30 : 0
                });
            }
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
            Restore();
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
                    var lamp = RegisterGenerated(post.gameObject, Model.StreetLamp, $"lamp:{point.x}:{point.y}:{point.z}");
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
            if (type == Model.Bench)
            {
                placed.root.GetComponent<BenchMetalWear>().SetSnowDepth(snowAmount * BenchSnow.MaxDepth);
                return;
            }
            if (type is not (Model.Dome or Model.Sandbox or Model.Slide)) return;
            if (!placed.snow) placed.snow = placed.root.AddComponent<CourtyardPropSnow>();
            if (geometryChanged) placed.snow.Rebuild();
            placed.snow.SetDepth(snowAmount * (type == Model.Dome ? .028f : .045f));
        }

        void OnDestroy()
        {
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

        bool CanSpawn(Item item) => item.model < PlaceableModelCount ||
            ((Model)item.model == Model.House && houses) ||
            (!string.IsNullOrEmpty(item.source) && copySources.TryGetValue(item.source, out var source) && source);

        void Restore()
        {
            if (!PlayerPrefs.HasKey(SaveKey)) return;
            Layout saved;
            try { saved = JsonUtility.FromJson<Layout>(PlayerPrefs.GetString(SaveKey)); }
            catch (ArgumentException) { status = "Не удалось прочитать сохранённую расстановку"; return; }
            if (saved?.items == null) return;
            // An explicit marker distinguishes a saved zero from a missing legacy object.
            if (saved.houseEnvironment?.version == 1)
            {
                houseEnvironment = saved.houseEnvironment;
                restoreHouseEnvironmentPending = true;
            }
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
        }

        void RestoreItem(PlacedObject placed, Item item)
        {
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
            if (type is Model.Car or Model.Tree or Model.StreetLamp) return SpawnSceneCopy(item);

            var prefab = type switch {
                Model.Bench => benchPrefab,
                Model.Dome => domePrefab,
                Model.Sandbox => sandboxPrefab,
                Model.Slide => slidePrefab,
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            };
            var root = Instantiate(prefab, item.position, Quaternion.Euler(0, item.yaw, 0) * prefab.transform.rotation, courtyard);
            root.name = ModelNames[item.model];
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
            if (type != Model.Sandbox) ApplySnow(placed);
            return placed;
        }

        PlacedObject SpawnHouse(Item item)
        {
            var template = houses.GetComponentInChildren<KhrushchevkaWorkshop>(true);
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

        PlacedObject SpawnSceneCopy(Item item)
        {
            var template = copySources[item.source];
            var baseRotation = Quaternion.Inverse(Quaternion.Euler(0, template.transform.eulerAngles.y, 0)) * template.transform.rotation;
            var root = Instantiate(template, item.position, Quaternion.Euler(0, item.yaw, 0) * baseRotation, courtyard);
            root.name = ModelNames[item.model];
            var placed = Track(root, item);
            root.SetActive(true);
            if (root.TryGetComponent<VehicleController>(out var car))
            {
                if (driver)
                {
                    Array.Resize(ref driver.vehicles, (driver.vehicles?.Length ?? 0) + 1);
                    driver.vehicles[^1] = car;
                }
                car.CaptureSpawnPose();
                if (weather) weather.RegisterVehicle(car);
            }
            else if ((Model)item.model == Model.StreetLamp && weather)
                weather.RegisterCopiedLamp(root);
            ApplySettings(placed);
            return placed;
        }

        void ApplySettings(PlacedObject placed)
        {
            var item = placed.item;
            if (item.house != null && placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                house.ApplyModelSettings(item.house);
            if (item.bench != null && placed.root.TryGetComponent<BenchMetalWear>(out var bench))
                item.bench.Apply(bench);
            if (item.hasPaint && placed.root.TryGetComponent<VehiclePaint>(out var paint))
                paint.Apply(item.paintIndex);
        }

        void Remove(PlacedObject placed)
        {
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
            // Scene systems keep references to lamps, cars and the generated house hierarchy.
            bool retainOriginal = !string.IsNullOrEmpty(placed.item.original) &&
                (Model)placed.item.model is Model.Car or Model.StreetLamp or Model.Tree or Model.House;
            if (!retainOriginal && !placed.space) Destroy(placed.root);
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
                        placed.sandbox.Initialize(0);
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
            var layout = CaptureLayout();
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(layout));
            PlayerPrefs.Save();
            savePending = false;
        }

        Layout CaptureLayout()
        {
            CaptureChangedHouseSettings();
            var layout = new Layout { version = 2, format = LayoutFormat, deleted = new List<string>(deleted),
                houseEnvironment = houseEnvironment };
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
                    saved.glazing == house.glazing && saved.grilles == house.grilles && saved.wear == house.wear &&
                    saved.litWindows == house.litWindows && saved.roofWear == house.roofWear &&
                    saved.downpipeWear == house.downpipeWear && saved.icicleAmount == house.icicleAmount) continue;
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
        static Rect PanelRect => new(16, 144, 280, Mathf.Max(72, Mathf.Min(375, Screen.height - 154)));
        internal bool MenuOpen => enabled && open && cameraMode && cameraMode.FreeMode && SceneModeSwitch.InterfaceVisible;
        internal bool PointerOverMenu(Vector2 pointer) => enabled && cameraMode && cameraMode.FreeMode &&
            SceneModeSwitch.InterfaceVisible && (ToggleRect.Contains(pointer) || open && PanelRect.Contains(pointer));

        void SetOpen(bool value)
        {
            EndGrab(cancel: false);
            CancelTerrainAction();
            open = value;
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

        void OnDisable()
        {
            EndGrab(cancel: false);
            CaptureChangedHouseSettings();
            if (savePending) Save();
        }

        void Update()
        {
            RestoreHouseEnvironment();
            if (worldObjectsDirty) SyncWorldObjects();
            CaptureChangedHouseSettings();
            if (selected != null && (!selected.root || !selected.root.activeInHierarchy)) selected = null;
            if (savePending && !Input.GetMouseButton(0)) Save();
            if (!cameraMode || !cameraMode.FreeMode || !SceneModeSwitch.InterfaceVisible)
            {
                if (open) SetOpen(false);
                return;
            }
            if (Input.GetKeyDown(KeyCode.B)) SetOpen(!open);
            if (!open) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (terrainMode && (hasRoadStart || brushing))
                {
                    CancelTerrainAction();
                    status = null;
                }
                else if (grabbed != null) EndGrab(cancel: true);
                else if (tool != Tool.Select) { tool = Tool.Select; status = null; }
                else SetOpen(false);
                return;
            }

            Vector2 pointer = new(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool overUi = PointerOverMenu(pointer) || pointer.y < 108;
            if (terrainMode)
            {
                UpdateTerrainPointer(overUi);
                return;
            }
            if (grabbed != null)
            {
                if (!Input.GetMouseButton(0)) EndGrab(cancel: false);
                else if (!overUi && !Input.GetMouseButton(1)) Drag(pointer);
                return;
            }
            if (!Input.GetMouseButtonDown(0) || overUi || Cursor.lockState == CursorLockMode.Locked || Input.GetMouseButton(1))
                return;

            var ray = view.ScreenPointToRay(Input.mousePosition);
            status = null;
            if (tool == Tool.Select)
            {
                selected = Pick(ray);
                if (selected != null && SafeToEdit(selected) && TryGround(ray, out var ground))
                    BeginGrab(pointer, ground);
                return;
            }
            if (!TryGround(ray, out var point))
            {
                status = "Кликни по земле";
                return;
            }

            if (tool == Tool.Paste)
            {
                if (!PasteAt(point)) return;
            }
            else selected = Spawn(new Item { model = (int)model, position = point });
            tool = Tool.Select;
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
            if (!TryGround(view.ScreenPointToRay(Input.mousePosition), out var ground)) return;
            MoveGrab(ground);
        }

        void MoveGrab(Vector3 ground)
        {
            var point = ground + grabOffset;
            if (!DeformableSnow.WithinMap(point.x, point.z)) return;
            if (!moving && grabbed.root.TryGetComponent<VehicleController>(out var car))
            {
                grabbedBody = car.GetComponent<Rigidbody>();
                wasKinematic = grabbedBody.isKinematic;
                grabbedBody.isKinematic = true;
            }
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
                grabbedBody.isKinematic = wasKinematic;
                grabbedBody = null;
            }
            if (cancel) SetPose(grabbed, grabStart, grabbed.item.yaw);
            else if (moving)
            {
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
                    !DeformableSnow.WithinMap(hit.point.x, hit.point.z)) continue;
                nearest = hit.distance;
                point = hit.point + Vector3.up * .02f;
            }
            return nearest < float.PositiveInfinity;
        }

        PlacedObject Pick(Ray ray)
        {
            var hits = Physics.RaycastAll(ray, 1000, ~0, QueryTriggerInteraction.Collide);
            float nearest = float.PositiveInfinity;
            PlacedObject picked = null;
            foreach (var hit in hits)
            {
                if (hit.distance >= nearest) continue;
                var owner = FindOwner(hit.transform);
                if (hit.collider.isTrigger && (owner == null || (Model)owner.item.model != Model.StreetLamp)) continue;
                nearest = hit.distance;
                picked = owner;
            }
            return picked;
        }

        PlacedObject FindOwner(Transform hit)
        {
            for (var part = hit; part && part != courtyard; part = part.parent)
                if (byRoot.TryGetValue(part, out var placed)) return placed;
            return null;
        }

        void OnGUI()
        {
            if (!cameraMode || !cameraMode.FreeMode || !SceneModeSwitch.InterfaceVisible) return;
            if (GUI.Button(ToggleRect, open ? "Закрыть расстановку · B" : "Расстановка объектов · B")) SetOpen(!open);
            if (!open) return;
            if (!terrainMode) HandleClipboardKeys();
            GUILayout.BeginArea(PanelRect, GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Сохранить JSON")) ExportLayout();
            if (GUILayout.Button("Открыть JSON")) ImportLayout();
            GUILayout.EndHorizontal();
            bool terrainTab = GUILayout.Toolbar(terrainMode ? 1 : 0, EditorTabs) == 1;
            if (terrainTab != terrainMode)
            {
                EndGrab(cancel: false);
                CancelTerrainAction();
                terrainMode = terrainTab;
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
            GUILayout.Label("Добавить на карту");
            for (int i = 0; i < PlaceableModelCount; i++)
                if (GUILayout.Button(ModelNames[i]))
                {
                    model = (Model)i;
                    tool = Tool.Place;
                    status = null;
                }

            if (selected != null && selected.root && selected.root.activeInHierarchy)
            {
                GUILayout.Space(6);
                GUILayout.Label(SelectionLabel(selected));
                if (selected.root.TryGetComponent<KhrushchevkaWorkshop>(out var house) && house.DrawModelSettings(false))
                {
                    selected.item.house = house.CaptureSettings();
                    savePending = true;
                }
                if (selected.root.TryGetComponent<VehiclePaint>(out var paint) && paint.palette?.Length > 0 &&
                    GUILayout.Button("Цвет · " + paint.ColourName))
                {
                    paint.Apply(paint.colourIndex + 1);
                    selected.item.hasPaint = true;
                    selected.item.paintIndex = paint.colourIndex;
                    Save();
                }
                if ((Model)selected.item.model is Model.Bench or Model.Sandbox)
                {
                    GUILayout.Label($"Разрушение {selected.item.damage}%");
                    int percent = Mathf.RoundToInt(GUILayout.HorizontalSlider(selected.item.damage, 0, 100));
                    if (percent != selected.item.damage)
                    {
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
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("↶ 15°")) Rotate(-15);
                if (GUILayout.Button("↷ 15°")) Rotate(15);
                GUILayout.EndHorizontal();
                if (GUILayout.Button("Удалить"))
                {
                    Remove(selected);
                    selected = null;
                    tool = Tool.Select;
                    Save();
                }
                GUI.enabled = uiEnabled;
            }
            GUILayout.Label(status ?? (tool == Tool.Select
                ? "ЛКМ — выбрать или перетащить · ⌘C / ⌘V"
                : "ЛКМ по земле · Esc — отмена"));
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            if (selected == null || !selected.root || !selected.root.activeInHierarchy) return;
            float height = (Model)selected.item.model switch { Model.House => 11f, Model.StreetLamp => 6.8f, _ => 1.05f };
            Vector3 label = view.WorldToScreenPoint(selected.root.transform.position + Vector3.up * height);
            if (label.z > 0)
                GUI.Box(new Rect(label.x - 55, Screen.height - label.y - 25, 110, 23), SelectionLabel(selected));
        }

        static string SelectionLabel(PlacedObject placed) =>
            placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house)
                ? $"Дом №{house.houseNumber}" : ModelNames[placed.item.model];

        static void SetPose(PlacedObject placed, Vector3 position, float yaw)
        {
            var rotation = Quaternion.Euler(0, yaw, 0) * placed.baseRotation;
            if (placed.space) rotation = placed.space.rotation * rotation;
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

        void Rotate(float degrees)
        {
            selected.item.yaw = Mathf.Repeat(selected.item.yaw + degrees, 360);
            SetPose(selected, selected.root.transform.position, selected.item.yaw);
            Save();
        }
    }
}
