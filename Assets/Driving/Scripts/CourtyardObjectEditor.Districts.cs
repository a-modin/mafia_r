using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        // Only sleeping roots and as-yet unbuilt copies live in the grid. Moving
        // objects are indexed at their actual position when they go to sleep.
        internal const float DistrictSize = 32f;
        internal static Vector2Int District(Vector3 p) =>
            new(Mathf.FloorToInt(p.x / DistrictSize), Mathf.FloorToInt(p.z / DistrictSize));

        [SerializeField, HideInInspector] List<Item> unbuilt = new();
        readonly Dictionary<Vector2Int, List<PlacedObject>> sleepingDistricts = new();
        readonly Dictionary<Item, int> pendingSlots = new();
        readonly List<PlacedObject> awakeProps = new();
        // Keep only intact, stationary props warm. Cars, displaced crates and
        // destructible items still reload their authored state on return.
        const int SleepingKioskLimit = 6;
        readonly List<PlacedObject> sleepingKiosks = new(SleepingKioskLimit);
        const int SleepingCrateLimit = 24;
        readonly List<PlacedObject> sleepingCrates = new(SleepingCrateLimit);
        readonly List<Vector3> trafficFocus = new();
        readonly HashSet<Vector2Int> visitedDistricts = new();
        bool districtsReady;
        float nextDistrictCheck;
        Vector3 lastEye, lastFocus;
        float lastRadius;

        static bool LocalModel(Model model) => IsTyre(model) || model is Model.House or Model.Tree or Model.StreetLamp
            or Model.Car or Model.Spruce or Model.LargeSpruce or Model.NewYearSpruce or Model.Linden or Model.Rowan or Model.Lilac or Model.MetalGarage
            or Model.ShellGarage or Model.RuinedWall or Model.Substation or Model.Kiosk
            or Model.TrafficLight or Model.Dome or Model.Sandbox or Model.Slide or Model.Swing or Model.HockeyRink
            or Model.Bench or Model.Dumpster or Model.Crate or Model.PhoneBooth or Model.OpenPhoneBooth;

        static float Margin(Model type) => type switch
        {
            Model.House => 60f, Model.HockeyRink => 36f, Model.Car => 10f, _ => 5f
        };

        bool DeferDistantCopy(Item item)
        {
            var model = (Model)item.model;
            // Linked stacks, scene references and house benches need a complete roster.
            if (!streets || !Application.isPlaying || !LocalModel(model) ||
                model == Model.Crate || item.pile ||
                (model is Model.Car or Model.Tree or Model.StreetLamp && item.source?.StartsWith("catalog:") != true)) return false;
            Vector3 start = hasStartPoint ? startPoint : Vector3.zero;
            if (Within(item.position, start, 80 + Margin(model))) return false;
            // Prime expensive generators once during initial loading, never at a
            // district crossing. Identical buildings then share their disk recipe.
            if (model == Model.Car && item.source == BusSource) BusBellows.PrepareSnowGeometry();
            if (model is Model.MetalGarage or Model.ShellGarage) PrimeGarage(item, model);
            if (model == Model.Substation && snowAmount > 0)
            {
                string path = SubstationSnowPath(item);
                if (!System.IO.File.Exists(path))
                {
                    var scratch = Instantiate(substationPrefab, item.position, item.Rotation * substationPrefab.transform.rotation, courtyard);
                    try { scratch.GetComponent<CourtyardPropSnow>().InitialSubstation(path, SubstationSnowDepth * snowAmount, true); }
                    finally
                    {
                        scratch.SetActive(false);
                        Destroy(scratch);
                    }
                }
            }
            if (model == Model.Lilac && snowAmount > 0)
            {
                var path = CourtyardPropSnow.LilacPath(item.Rotation, item.plantScale, snowAmount);
                if (!System.IO.File.Exists(path))
                {
                    var scratch = Instantiate(lilacPrefab, item.position, item.Rotation * lilacPrefab.transform.rotation);
                    try
                    {
                        if (item.plantScale > 0) scratch.transform.localScale *= item.plantScale;
                        CourtyardPropSnow.InitialLilac(scratch, path, snowAmount);
                    }
                    finally
                    {
                        scratch.SetActive(false);
                        Destroy(scratch);
                    }
                }
            }
            if (model == Model.Sandbox && !System.IO.File.Exists(SandboxDamage.BakePath(item.sandboxSeed)))
                return false;
            if (model is (Model.LargeSpruce or Model.NewYearSpruce) && !largeSpruce) return false;
            if (model == Model.House && (item.house == null ||
                !System.IO.File.Exists(KhrushchevkaWorkshopModel.BakePath(item.house)))) return false;
            if (model == Model.House)
            {
                if (item.houseNumber < 30) item.houseNumber = nextHouseNumber;
                nextHouseNumber = Mathf.Max(nextHouseNumber, item.houseNumber + 1);
                KhrushchevkaWorkshopModel.PrimeBenches(item.house, item.houseNumber, benchPrefab, snowAmount);
            }
            if (model == Model.Bench && (item.damage != 0 || item.bench != null))
            {
                if (item.bench == null) return false;
                string recipe = BenchMetalWear.BoardRecipe(item.bench.seed, item.bench.missing, item.bench.broken);
                if (recipe != "intact" && !System.IO.File.Exists(CityBake.PathFor("bench1", recipe))) return false;
            }
            unbuilt.Add(item);
            return true;
        }

        const float SubstationSnowDepth = .12f;
        string SubstationSnowPath(Item item)
        {
            var q = item.Rotation;
            var p = item.position;
            return CityBake.PathFor("substationSnow1",
                $"{p.x:R}|{p.y:R}|{p.z:R}|{q.x:R}|{q.y:R}|{q.z:R}|{q.w:R}|{snowAmount * SubstationSnowDepth:R}");
        }

        void PrimeGarage(Item item, Model model)
        {
            bool shell = model == Model.ShellGarage;
            bool padlock = !shell && !item.garage.withoutLock && item.garage.opening == MetalGarage.Opening.Closed;
            bool makeDents = item.dentCount > 0 &&
                !System.IO.File.Exists(GarageDents.BakePath(shell, item.dentSeed, item.dentCount));
            bool makeSnow = snowAmount > 0 && !System.IO.File.Exists(CourtyardPropSnow.RoofPath(
                item.position, shell, padlock, snowAmount * BenchSnow.MaxDepth));
            if (!makeDents && !makeSnow) return;

            var prefab = PlacementPrefab(model);
            var scratch = Instantiate(prefab, item.position, item.Rotation * prefab.transform.rotation);
            try
            {
                if (makeDents) scratch.AddComponent<GarageDents>().ApplyInitial(item.dentSeed, item.dentCount);
                if (!makeSnow) return;
                if (!shell) scratch.GetComponent<MetalGarage>().Apply(item.garage, true);
                scratch.GetComponent<CourtyardPropSnow>().InitialRoof(snowAmount);
            }
            finally
            {
                scratch.SetActive(false);
                Destroy(scratch);
            }
        }

        static bool Within(Vector3 p, Vector3 focus, float distance)
        {
            float x = p.x - focus.x, z = p.z - focus.z;
            return x*x + z*z <= distance*distance;
        }

        void IndexSleeping(PlacedObject prop)
        {
            var key = District(prop.root ? prop.root.transform.position : prop.item.position);
            if (!sleepingDistricts.TryGetValue(key, out var list))
                sleepingDistricts.Add(key, list = new());
            list.Add(prop);
        }

        bool quitting;
        void OnApplicationQuit() => quitting = true;

        void RestoreDistricts(bool build)
        {
            snowRead = null;
            snowRequest = null;
            CancelVehicle();
            // The prepared house can already have been destroyed by Unity on
            // exit. Never publish it or wake sleeping roots during teardown.
            // Its item is still in unbuilt, which is included in pending saves.
            if (quitting)
            {
                (houseSteps as System.IDisposable)?.Dispose();
                houseSteps = null;
                return;
            }
            if (houseSteps != null)
            {
                while (houseSteps.MoveNext()) { }
                CompleteHouse();
            }
            requests.Clear();
            retiring.Clear();
            deferredProps = false;
            sleepingKiosks.Clear();
            sleepingCrates.Clear();
            districtsReady = false;
            awakeProps.Clear();
            sleepingDistricts.Clear();
            pendingSlots.Clear();
            foreach (var prop in objects)
            {
                if (!prop.asleep) continue;
                prop.asleep = false;
                if (prop.root) prop.root.SetActive(true);
            }
            if (build)
            {
                foreach (var item in unbuilt) Spawn(item);
                unbuilt.Clear();
            }
            if (weather) weather.RefreshLocalLights();
        }

        void RemovePending(Item item)
        {
            int index = pendingSlots[item];
            var last = unbuilt[^1];
            pendingSlots[last] = index;
            unbuilt[index] = last;
            unbuilt.RemoveAt(unbuilt.Count - 1);
            pendingSlots.Remove(item);
            var key = District(item.position);
            if (sleepingDistricts.TryGetValue(key, out var list))
            {
                list.RemoveAll(p => p.item == item);
                if (list.Count == 0) sleepingDistricts.Remove(key);
            }
        }

        internal static float GroundRadius(Camera camera, ref Vector3 centre)
        {
            // Cover the actual ground under an oblique overhead view, plus room
            // to prepare the next block before it enters the frame.
            var bounds = new Bounds(centre, Vector3.zero);
            for (int i = 0; i < 4; i++)
            {
                var ray = camera.ViewportPointToRay(new Vector3(i & 1, i >> 1, 0));
                if (ray.direction.y >= -.05f) return 120;
                bounds.Encapsulate(ray.origin - ray.direction * (ray.origin.y / ray.direction.y));
            }
            centre = bounds.center;
            var span = bounds.extents;
            return Mathf.Clamp(Mathf.Sqrt(span.x*span.x + span.z*span.z) + 35, 48, 260);
        }

        readonly List<(Item item, float distance)> requests = new();
        readonly Queue<PlacedObject> retiring = new();
        System.Collections.IEnumerator houseSteps;
        KhrushchevkaWorkshop staging;
        Item pendingHouse;

        // Clone heavy parked vehicles under a disabled parent. No suspension,
        // sounds or traffic registration until the supporting road is ready.
        AsyncInstantiateOperation<GameObject> vehicleLoad;
        GameObject vehicleStage;
        Item pendingVehicle;
        static readonly Unity.Profiling.ProfilerMarker parkedMarker = new("Driving.CompleteParkedVehicle");
        static readonly Unity.Profiling.ProfilerMarker spawnMarker = new("Driving.SpawnCityProp");
#if UNITY_EDITOR
        static readonly Unity.Profiling.ProfilerMarker[] spawnByModel =
            System.Array.ConvertAll(System.Enum.GetNames(typeof(Model)), name => new Unity.Profiling.ProfilerMarker("Driving.Spawn." + name));
#endif
        static readonly Unity.Profiling.ProfilerMarker houseMarker = new("Driving.StreamHouse");
        static readonly Unity.Profiling.ProfilerMarker evictMarker = new("Driving.EvictCityProp");

        void BeginVehicle(Item item)
        {
            var template = copySources[item.source];
            vehicleStage = new GameObject("Preparing parked vehicle");
            vehicleStage.SetActive(false);
            vehicleStage.transform.SetParent(courtyard, false);
            var tilt = Quaternion.Inverse(Quaternion.Euler(0, template.transform.eulerAngles.y, 0)) * template.transform.rotation;
            pendingVehicle = item;
            vehicleLoad = InstantiateAsync(template, 1, vehicleStage.transform, item.position, item.Rotation * tilt);
        }

        void CancelVehicle()
        {
            if (vehicleLoad != null && !vehicleLoad.isDone) vehicleLoad.Cancel();
            if (vehicleStage) Destroy(vehicleStage);
            vehicleStage = null;
            pendingVehicle = null;
            vehicleLoad = null;
        }

        void CompleteVehicle()
        {
            using var measure = parkedMarker.Auto();
            var item = pendingVehicle;
            if (pendingSlots.ContainsKey(item) && vehicleLoad.Result is { Length: > 0 } &&
                (streets.Ground == null || streets.Ground.Supported(item.position, 10)))
            {
                var root = vehicleLoad.Result[0];
                root.SetActive(false);
                root.transform.SetParent(courtyard, true);
                awakeProps.Add(FinishSceneCopy(item, copySources[item.source], root));
                RemovePending(item);
            }
            CancelVehicle();
        }

        void CompleteHouse()
        {
            awakeProps.Add(FinishHouse(pendingHouse, staging));
            RemovePending(pendingHouse);
            pendingHouse = null;
            staging = null;
            houseSteps = null;
        }

        // A single outstanding read bounds memory even when the map changes
        // quickly. No scene objects or Unity APIs are accessed by the worker.
        Item snowRequest;
        float requestedAmount;
        System.Threading.Tasks.Task<byte[]> snowRead;

        bool NeedsSnowBake(Item item) => snowAmount > 0 && (Model)item.model is Model.Lilac or Model.Substation;

        void PrefetchSnow()
        {
            if (snowRead != null)
            {
                if (!snowRead.IsCompleted) return;
                if (requestedAmount == snowAmount && requests.Exists(p => p.item == snowRequest)) return;
                snowRead = null;
                snowRequest = null;
            }
            float distance = float.PositiveInfinity;
            foreach (var request in requests)
                if (request.distance < distance && NeedsSnowBake(request.item))
                {
                    snowRequest = request.item;
                    distance = request.distance;
                }
            if (snowRequest == null) return;
            requestedAmount = snowAmount;
            string path = snowRequest.model == (int)Model.Substation ? SubstationSnowPath(snowRequest) :
                CourtyardPropSnow.LilacPath(snowRequest.Rotation, snowRequest.plantScale, snowAmount);
            snowRead = System.Threading.Tasks.Task.Run(() =>
            {
                try { return System.IO.File.ReadAllBytes(path); }
                catch (System.IO.IOException) { return System.Array.Empty<byte>(); }
                catch (System.UnauthorizedAccessException) { return System.Array.Empty<byte>(); }
            });
        }

        bool deferredProps;
        void StreamDistricts(double until)
        {
#if UNITY_EDITOR
            using var measureStreamObjects = DriveMarkers.Measure(DrivePart.StreamObjects);
#elif UNITY_STANDALONE_WIN
            using var measureStreamObjects = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.StreamObjects);
#endif
            if (!districtsReady) return;
            if (requests.Count != 0) PrefetchSnow();
            // Never start a second prefab in the same frame. A single native
            // operation (mesh upload, Instantiate) cannot itself be preempted.
            // Road uploads and props share one time slice. Give props a turn
            // after one deferral even if road work keeps overrunning.
            // A street launch has already activated a full vehicle hierarchy.
            // Give the next frame to the deferred prop instead of stacking both.
            if (VehicleDamage.ImpactThisFrame || trafficLaunchFrame == Time.frameCount || Time.realtimeSinceStartupAsDouble >= until)
            {
                if (!deferredProps)
                {
                    deferredProps = retiring.Count > 0 || requests.Count > 0 ||
                        houseSteps != null || vehicleLoad != null;
                    return;
                }
                until = Time.realtimeSinceStartupAsDouble + .0005;
            }
            deferredProps = false;
            // Activating a hierarchy can be expensive. Do not combine it with
            // destroying other hierarchies or a house assembly step.
            if (vehicleLoad != null && vehicleLoad.isDone)
            {
                CompleteVehicle();
                return;
            }
            for (int i = 0; i < 2 && retiring.Count > 0; i++)
            {
                Evict(retiring.Dequeue());
                if (Time.realtimeSinceStartupAsDouble >= until) return;
            }
            if (requests.Count != 0)
            {
                int best = -1;
                for (int i = 0; i < requests.Count; i++)
                {
                    if (houseSteps != null && requests[i].item.model == (int)Model.House) continue;
                    var itemType = (Model)requests[i].item.model;
                    if (NeedsSnowBake(requests[i].item) && (snowRequest != requests[i].item ||
                        requestedAmount != snowAmount || !snowRead.IsCompleted)) continue;
                    if (itemType == Model.Car && pendingVehicle != null) continue;
                    if (itemType is Model.Car or Model.Crate or Model.Bench or Model.Dumpster or Model.PhoneBooth or Model.OpenPhoneBooth &&
                        streets.Ground != null && !streets.Ground.Supported(requests[i].item.position, itemType == Model.Car ? 10 : 5))
                        continue;
                    if (best < 0 || requests[i].distance < requests[best].distance) best = i;
                }
                if (best >= 0)
                {
                    var item = requests[best].item;
                    requests.RemoveAt(best);
                    if (!pendingSlots.ContainsKey(item)) return;
                    if (item.model == (int)Model.Car) BeginVehicle(item);
                    else if (item.model == (int)Model.House)
                    {
                        staging = CreateHouse(item, false);
                        pendingHouse = item;
                        houseSteps = staging.PrepareCityHouse();
                    }
                    else
                    {
                        using var measure = spawnMarker.Auto();
#if UNITY_EDITOR
                        using var measureModel = spawnByModel[item.model].Auto();
#endif
                        byte[] ready = null;
                        if (item == snowRequest && snowRead.IsCompleted)
                        {
                            if (snowRead.IsFaulted) Debug.LogWarning(snowRead.Exception.Message);
                            else if (requestedAmount == snowAmount) ready = snowRead.Result;
                            snowRead = null;
                            snowRequest = null;
                        }
                        var restored = SpawnWithSnow(item, false, ready);
                        if (LocalModel((Model)item.model)) awakeProps.Add(restored);
                        if (restored.crateBody) PrintCrateBase(restored);
                        RemovePending(item);
                    }
                }
            }
            while (houseSteps != null && Time.realtimeSinceStartupAsDouble < until)
            {
                using var measure = houseMarker.Auto();
                if (!houseSteps.MoveNext()) { CompleteHouse(); break; }
                if (houseSteps.Current is int step && step < 0) break;
            }
        }

        void RetireOrKeep(PlacedObject prop, Model model)
        {
            if (!CanRelease(prop, model)) return;
            if (model == Model.Kiosk) Keep(prop, sleepingKiosks, SleepingKioskLimit);
            else if (model == Model.Crate && prop.crateBody && !prop.crateBody.Loose &&
                     !prop.crateBody.Burning && prop.root.activeSelf &&
                     (prop.root.transform.position - prop.item.position).sqrMagnitude < .0001f)
                Keep(prop, sleepingCrates, SleepingCrateLimit);
            else retiring.Enqueue(prop);
        }

        void Keep(PlacedObject prop, List<PlacedObject> cache, int capacity)
        {
            if (cache.Count == capacity)
            {
                retiring.Enqueue(cache[0]);
                cache.RemoveAt(0);
            }
            cache.Add(prop);
        }

        static bool CanRelease(PlacedObject prop, Model model)
        {
            // Generated originals, stacks and linked objects have scene references.
            if (!string.IsNullOrEmpty(prop.item.original) || prop.item.pile || prop.space ||
                prop.above != null || prop.below != null) return false;
            if (model is Model.Car or Model.Tree or Model.StreetLamp)
                return prop.item.source?.StartsWith("catalog:") == true;
            return LocalModel(model);
        }

        bool AwaitingObstacle(Vector3 spawn)
        {
            if (pendingVehicle != null && Within(pendingVehicle.position, spawn, 22)) return true;
            if (pendingHouse != null && Within(pendingHouse.position, spawn, 72)) return true;
            foreach (var request in requests)
                if (Within(request.item.position, spawn, Margin((Model)request.item.model) + 12)) return true;
            return false;
        }

        // A placed pedestrian has a map entry. Retire only the runtime instance,
        // so the normal district loader can spawn a healthy replacement on return.
        internal bool RetireFallenResident(WalkingPlayer walker)
        {
            if (!districtsReady || !byRoot.TryGetValue(walker.transform, out var prop) ||
                !string.IsNullOrEmpty(prop.item.original) || prop.space) return false;
            awakeProps.Remove(prop);
            walker.gameObject.SetActive(false);
            UnloadCopy(prop);
            return true;
        }

        void Evict(PlacedObject prop)
        {
            using var measure = evictMarker.Auto();
            if (!prop.asleep || !prop.root || !CanRelease(prop, (Model)prop.item.model)) return;
            // An older eviction may still be queued after a wake/sleep cycle.
            if (sleepingKiosks.Contains(prop) || sleepingCrates.Contains(prop)) return;
            var root = prop.root;
            if (root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
            {
                prop.item.house = house.CaptureSettings();
                for (int i = objects.Count - 1; i >= 0; i--)
                {
                    var child = objects[i];
                    if (child.space != root.transform) continue;
                    if (savedOriginals.ContainsKey(child.item.original))
                        savedOriginals[child.item.original] = child.item;
                    generated.Remove(child.item.original);
                    if (child.root) byRoot.Remove(child.root.transform);
                    objects.RemoveAt(i);
                }
            }
            if (prop.item.model == (int)Model.StreetLamp && weather)
                weather.UnregisterStreetLamp(root.GetComponentInChildren<Light>(true));
            if (root.TryGetComponent<VehicleController>(out var car))
            {
                if (driver && driver.vehicles != null)
                    driver.vehicles = System.Array.FindAll(driver.vehicles, other => other && other != car);
                if (weather) weather.UnregisterVehicle(car);
            }
            var key = District(root.transform.position);
            if (sleepingDistricts.TryGetValue(key, out var bucket))
            {
                bucket.Remove(prop);
                if (bucket.Count == 0) sleepingDistricts.Remove(key);
            }
            if ((Model)prop.item.model == Model.StreetLamp) lampPosts.Remove(LampId(prop.item));
            UnloadCopy(prop);
        }

        void UnloadCopy(PlacedObject prop)
        {
            var root = prop.root;
            objects.Remove(prop);
            byRoot.Remove(root.transform);
            pendingSlots.Add(prop.item, unbuilt.Count);
            unbuilt.Add(prop.item);
            IndexSleeping(new PlacedObject { item = prop.item });
            prop.root = null;
            Destroy(root);
        }

        static bool TransientProp(Model model) => model is Model.Car or Model.Crate or Model.PhoneBooth
            or Model.OpenPhoneBooth or Model.Dumpster or Model.Bench || IsTyre(model);

        void ResetRetainedProp(PlacedObject prop, Model model)
        {
            var item = prop.item;
            if (prop.crateBody)
            {
                if (!prop.crateBody.Loose && !prop.crateBody.Burning && prop.root.activeSelf) return;
                prop.crateBody.ResetPose(item.position, item.Rotation * prop.baseRotation, item.noCollisions);
                ApplySnow(prop);
            }
            else if (model == Model.Car && prop.root.TryGetComponent<VehicleController>(out var car))
            {
                SetPose(prop, item.position, item.Angles);
                car.ResetVehicle();
                car.ParkWithCurrentSteering();
                ApplySettings(prop);
            }
            else if (prop.propBody) SetPose(prop, item.position, item.Angles);
        }

        void RefreshDistricts(Vector3? spawn = null)
        {
#if UNITY_EDITOR
            using var measureDistricts = DriveMarkers.Measure(DrivePart.Districts);
#elif UNITY_STANDALONE_WIN
            using var measureDistricts = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.Districts);
#endif
            if (!streets || !view || !driver || !cameraMode || !Application.isPlaying) return;
            if (open || streets.enabled)
            {
                if (districtsReady || unbuilt.Count > 0) RestoreDistricts(true);
                return;
            }

            var eye = view.transform.position;
            float radius = GroundRadius(view, ref eye);
            var focus = driver.vehicle ? driver.vehicle.transform.position :
                driver.walker ? driver.walker.transform.position : eye;

            if (!spawn.HasValue && streets.Ground != null)
            {
                // Traffic can update lastEye earlier in this frame, before
                // the road pass. Check actual residency even after a camera cut.
                streets.Ground.EnsureSupport(view.transform.position, 5);
                streets.Ground.EnsureSupport(focus, 10);
                streets.Ground.StreamRoads(eye, radius, focus, trafficFocus,
                    VehicleDamage.ImpactThisFrame || deferredProps || trafficLaunchFrame == Time.frameCount ||
                    (vehicleLoad != null && vehicleLoad.isDone));
            }
            if (!spawn.HasValue && districtsReady && Time.unscaledTime < nextDistrictCheck &&
                Within(eye, lastEye, 5) && Within(focus, lastFocus, 5) && Mathf.Abs(radius - lastRadius) < 4) return;
            nextDistrictCheck = Time.unscaledTime + .15f;
            lastEye = eye;
            lastFocus = focus;
            lastRadius = radius;
            bool lightsChanged = !districtsReady;
            if (!districtsReady)
            {
                foreach (var prop in objects)
                {
                    if (!prop.root || prop.space || !LocalModel((Model)prop.item.model)) continue;
                    if (prop.asleep) IndexSleeping(prop);
                    else if (prop.root.activeSelf) awakeProps.Add(prop);
                }
                for (int i = 0; i < unbuilt.Count; i++)
                {
                    pendingSlots[unbuilt[i]] = i;
                    IndexSleeping(new PlacedObject { item = unbuilt[i] });
                }
                districtsReady = true;
            }

            requests.Clear();
            trafficFocus.Clear();
            foreach (var ai in streetCars)
                if (ai && ai.isActiveAndEnabled) trafficFocus.Add(ai.transform.position);
            if (spawn.HasValue) trafficFocus.Add(spawn.Value);
            for (int i = awakeProps.Count - 1; i >= 0; i--)
            {
                var prop = awakeProps[i];
                if (prop.root)
                {
                    var model = (Model)prop.item.model;
                    if (prop.item.falling || prop.hidden || (!prop.root.activeSelf && !prop.crateBody)) continue;
                    var position = prop.root.transform.position;
                    if (TransientProp(model))
                    {
                        if (Within(position, focus, NearbyActors.SleepDistance) ||
                            cameraMode.SphereReachesView(position, Margin(model) + 8f) || NearTraffic(position, Margin(model) + 4f)) continue;
                        if (model == Model.Car && (driver.IsTransitioning ||
                            driver.vehicle && driver.vehicle.gameObject == prop.root ||
                            driver.TransitionVehicle && driver.TransitionVehicle.gameObject == prop.root)) continue;
                        // Stacks and scene originals have external references. Keep their roots
                        // but put them back before indexing the sleeping district.
                        if (!CanRelease(prop, model)) ResetRetainedProp(prop, model);
                    }
                    else
                    {
                        if (Needed(position, Margin(model) + 14f)) continue;
                        if (prop.root.TryGetComponent<Rigidbody>(out var body) && !body.isKinematic &&
                            (body.linearVelocity.sqrMagnitude > .25f || body.angularVelocity.sqrMagnitude > .25f)) continue;
                    }
                    prop.asleep = true;
                    RetireOrKeep(prop, model);
                    prop.root.SetActive(false);
                    IndexSleeping(prop);
                    lightsChanged |= model == Model.StreetLamp;
                }
                awakeProps.RemoveAt(i);
            }
            visitedDistricts.Clear();
            Visit(eye, radius);
            Visit(focus, 48);
            foreach (var point in trafficFocus) Visit(point, 24);
            if (lightsChanged && weather) weather.RefreshLocalLights();

            bool Needed(Vector3 p, float margin)
            {
                return Within(p, eye, radius + margin) || Within(p, focus, 48 + margin) || NearTraffic(p, margin);
            }

            bool NearTraffic(Vector3 p, float margin)
            {
                foreach (var point in trafficFocus)
                    if (Within(p, point, 24 + margin)) return true;
                return false;
            }

            void Visit(Vector3 centre, float reach)
            {
                var pad = Vector3.one * (reach + 60);
                var from = District(centre - pad);
                var to = District(centre + pad);
                for (int x = from.x; x <= to.x; x++)
                for (int z = from.y; z <= to.y; z++)
                {
                    var key = new Vector2Int(x,z);
                    if (!visitedDistricts.Add(key) || !sleepingDistricts.TryGetValue(key, out var list)) continue;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        var prop = list[i];
                        var model = (Model)prop.item.model;
                        var position = prop.root ? prop.root.transform.position : prop.item.position;
                        if (!Needed(position, Margin(model))) continue;
                        if (TransientProp(model) && !Within(position, focus, NearbyActors.SleepDistance - 8f) &&
                            !cameraMode.SphereReachesView(position, Margin(model) + 4f) && !NearTraffic(position, Margin(model))) continue;
                        if (!prop.root)
                        {
                            var item = prop.item;
                            if (!pendingSlots.ContainsKey(item)) { list.RemoveAt(i); continue; }
                            if (pendingHouse != item && pendingVehicle != item)
                            {
                                var delta = item.position - eye;
                                requests.Add((item, Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z) - Margin(model)));
                            }
                            continue;
                        }
                        if (model is Model.Car or Model.Crate or Model.Bench or Model.Dumpster or Model.PhoneBooth or Model.OpenPhoneBooth &&
                            streets.Ground != null && !streets.Ground.Supported(prop.root.transform.position, model == Model.Car ? 10 : 5))
                            continue;
                        prop.asleep = false;
                        if (model == Model.Kiosk) sleepingKiosks.Remove(prop);
                        prop.root.SetActive(true);
                        if (model == Model.Crate && sleepingCrates.Remove(prop))
                        {
                            prop.crateBody.ResetPose(prop.item.position, prop.item.Rotation * prop.baseRotation, prop.item.noCollisions);
                            PrintCrateBase(prop);
                        }
                        awakeProps.Add(prop);
                        list.RemoveAt(i);
                        lightsChanged |= model == Model.StreetLamp;
                    }
                    if (list.Count == 0) sleepingDistricts.Remove(key);
                }
            }
        }
    }
}
