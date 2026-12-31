using System;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        [SerializeField] StreetWorkshop streets;
        GameObject dogPrefab, blackDogPrefab, pigeonPrefab;

        static bool IsDog(Model type) => type is Model.Dog or Model.BlackDog;

        internal bool BesideTaxi(Vector3 point)
        {
            foreach (var placed in objects)
            {
                if (placed.item.source != TaxiSource || !placed.root || !placed.root.activeInHierarchy) continue;
                var delta = point - placed.root.transform.position;
                if (delta.x * delta.x + delta.z * delta.z <= 4f * 4f) return true;
            }
            return false;
        }

        // Give each dog its own stable ID so moving or removing one survives a reload.
        void RestoreGarageDogs(Layout saved)
        {
            if (!streets) return;
            var home = new Vector2(-102f, -2.7f);
            bool hasCrates = saved.items.Exists(i => (Model)i.model == Model.Crate &&
                (new Vector2(i.position.x, i.position.z) - home).sqrMagnitude < 25);
            RestoreDog(Model.Dog, "dog:garages", home, 90);
            RestoreDog(Model.BlackDog, "dog:garages:black", home + new Vector2(2.4f, -2.1f), 25);

            void RestoreDog(Model type, string id, Vector2 point, float yaw)
            {
                if (!PlacementPrefab(type) || deleted.Contains(id)) return;
                var original = saved.items.Find(i => i.original == id && (Model)i.model == type);
                if (original != null) Spawn(original);
                else if (hasCrates)
                    Spawn(new Item { model = (int)type, original = id,
                        position = new Vector3(point.x, 0, point.y), yaw = yaw });
            }
        }

        // The original city may already be a local save. Like the garage dogs, give the
        // parked UAZ a stable identity so later moves and deletions survive a reload.
        void RestoreStartPatrol(Layout saved)
        {
            const string id = "car:uaz31512:start";
            if (!streets || !uazPrefab || deleted.Contains(id)) return;
            if (savedOriginals.TryGetValue(id, out var original))
            {
                if (original.source == UazSource && (Model)original.model == Model.Car) Spawn(original);
                return;
            }
            if (cityId != CityLibrary.Original || !hasStartPoint ||
                !saved.items.Exists(i => (Model)i.model == Model.Car) ||
                saved.items.Exists(i => i.source == UazSource)) return;

            // Look for a flat spot with the driver door facing the player. Wait until
            // the rest of the yard is restored so a parked car or wall can veto it.
            Physics.SyncTransforms();
            foreach (float yaw in new[] { 180f, 0f, 90f, -90f })
            {
                var rotation = Quaternion.Euler(0, yaw, 0);
                var position = OnGround(startPoint + rotation * new Vector3(2.35f, 0, -.25f), .08f);
                if (!StreetPlan.Inside(new Vector2(position.x, position.z))) continue;
                bool Flat(float x, float z) =>
                    Mathf.Abs(streets.HeightAt(position + rotation * new Vector3(x, 0, z)) - (position.y - .08f)) <= .07f;
                if (!Flat(-.72f, -1.19f) || !Flat(.72f, -1.19f) || !Flat(-.72f, 1.19f) || !Flat(.72f, 1.19f)) continue;
                var centre = position + rotation * new Vector3(-.3f, 1.16f, 0);
                if (Physics.CheckBox(centre, new Vector3(1.5f, 1f, 2.2f), rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                Spawn(new Item { model = (int)Model.Car, original = id, source = UazSource,
                    position = position, yaw = yaw, hasVehicleSetup = true, engineRunning = false,
                    hasSnowCover = true, snowCovered = streets.plan.cover != Streets.Cover.Dry, snowPercent = 100 });
                return;
            }
        }

        internal bool EditingYard => open || streets.enabled;

        [SerializeField] KhrushchevkaWorkshop houseTemplate;
        [SerializeField] GameObject treeTemplate, lampTemplate;
        const string TreeSource = "catalog:birch", LampSource = "catalog:lamp";
        internal const string LiveYardKey = "NewCourtyard.Layout.v1";
#if UNITY_EDITOR
        // SessionState survives EnterPlayMode domain reloads, but is local to this editor.
        internal const string TestYardSession = "Driving.TestYardSession";
        internal static string YardKey => UnityEditor.SessionState.GetString(TestYardSession, LiveYardKey);
#else
        internal static string YardKey => CityDriveBenchmark.Active ? CityDriveBenchmark.LayoutKey : LiveYardKey;
#endif
        const string YardFormat = "NewCourtyard.Layout";
        static readonly string[] YardTabs = { "Объекты", "Машины", "NPC", "Растения" };
        static Rect RoadsRect => new(222, 112, 134, 28);
        Cover lastCover;

        internal static string CityJson(string key, bool useDefault)
        {
            if (key == CityDriveBenchmark.LayoutKey && CityDriveBenchmark.Active)
                return System.IO.File.ReadAllText("CityPerfMap.json");
            // A deliberately cleared map is a valid save. Never merge it with the shipped layout.
            if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetString(key);
            if (!useDefault) return null;
            var city = Resources.Load<TextAsset>("DefaultCity");
            if (!city) throw new ArgumentException("Missing DefaultCity.json");
            return city.text;
        }

        static Layout ReadYard(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var layout = JsonUtility.FromJson<Layout>(json);
            if (layout == null || layout.version != 2 || layout.format != YardFormat || layout.streets == null ||
                layout.items == null || layout.items.Exists(i => i == null || i.model < 0 || i.model >= ModelNames.Length))
                throw new ArgumentException("Несовместимый файл двора");
            layout.streets.Validate();
            return layout;
        }

        bool InsideMap(Vector3 p) => streets ? StreetPlan.Inside(new Vector2(p.x, p.z)) : DeformableSnow.WithinMap(p.x, p.z);

        Vector3 OnGround(Vector3 p, float offset)
        {
            p.y = streets.HeightAt(p) + offset;
            return p;
        }

        Vector3 ObjectGround(Vector3 point, Item item)
        {
            if (item.manualHeight) return point;
            if ((Model)item.model is Model.Crate or Model.Pigeon || IsDog((Model)item.model) || IsTyre((Model)item.model))
                return CrateGround(point);
            if (!streets) return point;
            return OnGround(point, (Model)item.model == Model.Car
                ? .08f + (item.source == BusSource ? ArticulatedBus.GroundOffset : 0) : .02f);
        }

        Vector3 CrateGround(Vector3 point)
        {
            // A crate can be shorter than the snow cover. Set it just into the surface.
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (streets) point.y = streets.HeightAt(point);
            if (snow && (!streets || snow.HasStreetSnow))
                point.y = Mathf.Max(point.y, snow.SnowSurfaceY(new Vector2(point.x, point.z)) - .008f);
            return point;
        }

        void InitializeYard(Layout saved)
        {
            lastCover = streets.plan.cover;
            if (saved == null) weather.SetHouseSnowAmount(1);
            else if (lastCover != Cover.Dry)
            {
                // Ground old cars that were parked on top of the snow.
                // Attached benches use house-local coordinates and follow the house.
                foreach (var item in saved.items)
                {
                    if (!string.IsNullOrEmpty(item.original) || !string.IsNullOrEmpty(item.stackOn)) continue;
                    bool car = (Model)item.model == Model.Car;
                    var floor = ObjectGround(item.position, item);
                    if (car || (Model)item.model == Model.Crate || IsTyre((Model)item.model) || item.position.y < floor.y) item.position = floor;
                }
            }
            // Keep the player and vehicles on the finite mesh, including during test drives.
            const float edge = StreetPlan.Limit;
            foreach (var axis in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                var wall = streets.gameObject.AddComponent<BoxCollider>();
                wall.center = axis * (edge + .5f) + Vector3.up * 2;
                wall.size = axis.x == 0 ? new Vector3(2 * edge, 6, 1) : new Vector3(1, 6, 2 * edge);
            }
        }

        internal bool EditorNight { get; private set; }
        bool previewWeather, savedClearWeather, savedClock, savedTwilight;
        float savedHour;
        Transform weatherParent;

        void SetEditorWeather(bool editing)
        {
            if (!weather || previewWeather == editing) return;
            previewWeather = editing;
            var finish = GetComponent<CameraFinish>();
            if (editing)
            {
                savedHour = weather.hour;
                savedClock = weather.runClock;
                savedClearWeather = weather.ClearWeather;
                savedTwilight = finish && finish.WinterTwilight;
                if (finish) finish.SetWinterTwilight(false);
                weather.runClock = false;
                weather.hour = EditorNight ? 0 : 12;
            }
            else
            {
                weather.hour = savedHour;
                weather.runClock = savedClock;
                if (finish) finish.SetWinterTwilight(savedTwilight);
            }
            bool clear = editing || savedClearWeather;
            if (weather.ClearWeather == clear) weather.ApplyLighting();
            else weather.SetClearWeather(clear);
        }

        internal void SetEditorNight(bool night)
        {
            EditorNight = night;
            weather.hour = night ? 0 : 12;
            weather.ApplyLighting();
        }

        internal void SetPlacement(bool value)
        {
            if (driver.IsTransitioning || SceneModeSwitch.IsPaused) return;
            cameraMode.SetFreeMode(value);
            SetOpen(value);
        }

        internal void EnterRoads()
        {
            if (driver.IsTransitioning || SceneModeSwitch.IsPaused) return;
            // Capture the free view before leaving placement restores the follow camera.
            cameraMode.SetFreeMode(true);
            streets.EditRoads(true);
            SetPlacement(false);
            if (driver.vehicle) driver.vehicle.ParkWithCurrentSteering();
            // The gameplay root also owns the atmosphere. Keep it running for the road camera.
            weatherParent = weather.transform.parent;
            weather.transform.SetParent(streets.transform, true);
            driver.gameObject.SetActive(false);
        }

        internal void ExitRoads(bool placement)
        {
            streets.EditRoads(false);
            var walker = driver.walker;
            if (walker.IsWalking && !walker.IsFallen)
            {
                var p = walker.transform.position;
                var floor = OnGround(p, .03f);
                if (p.y < floor.y) walker.transform.position = floor;
            }
            driver.gameObject.SetActive(true);
            weather.transform.SetParent(weatherParent, true);
            if (placement)
                transform.SetPositionAndRotation(streets.view.transform.position, streets.view.transform.rotation);
            SetPlacement(placement);
            if (placement && streets.view.orthographic)
            {
                view.orthographic = true;
                view.orthographicSize = streets.view.orthographicSize;
            }
        }

        internal void OnStreetsChanged()
        {
            ClearTraffic();
            if ((lastCover == Cover.Dry) != (streets.plan.cover == Cover.Dry))
                weather.SetHouseSnowAmount(streets.plan.cover == Cover.Dry ? 0f : 1f);
            lastCover = streets.plan.cover;
            foreach (var placed in objects)
            {
                // Benches attached to a building use local coordinates. Live cars move with physics.
                if (!placed.root || placed.space || placed.below != null) continue;
                bool car = (Model)placed.item.model == Model.Car;
                placed.item.position = ObjectGround(placed.item.position, placed.item);
                if (!car) placed.root.transform.position = placed.item.position;
                else if (placed.root.TryGetComponent<TireMarks>(out var marks)) marks.enabled = streets.plan.cover == Cover.Dry;
                if (placed.crateBody) ReflowStack(placed);
            }
            ResetPropPhysics();
            if (hasStartPoint) startPoint = OnGround(startPoint, .05f);
            Save();
        }

    }
}
