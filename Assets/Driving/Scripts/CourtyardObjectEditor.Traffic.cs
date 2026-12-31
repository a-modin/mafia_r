using System.Collections.Generic;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        const int MaxStreetCars = 8;
        [SerializeField, HideInInspector] List<TrafficDriver> streetCars = new();
        StreetLanes streetLanes;
        readonly List<(StreetLanes.Lane lane, float at)> carStarts = new();
        readonly List<float> routeWidths = new(), routeOffsets = new();
        Vector2 startCentre;
        float nextCar;
        int trafficLaunchFrame = -1;
        [SerializeField] GameObject standardMercedes, cleanMercedes;
        internal void ConfigureTrafficMercedes(GameObject standard, GameObject clean)
        {
            standardMercedes = standard;
            cleanMercedes = clean;
        }

        internal readonly struct TrafficModel
        {
            internal readonly GameObject prefab;
            internal readonly bool patrol;
            internal readonly string id;
            internal TrafficModel(GameObject prefab, bool patrol = false, string id = null)
            {
                this.prefab = prefab;
                this.patrol = patrol;
                this.id = id;
            }

            internal TrafficDriver Create(Vector3 position, Quaternion rotation, Transform parent)
            {
                var root = Instantiate(prefab, position, rotation, parent);
                root.name = prefab.name + (patrol ? " · Милиция" : " · traffic");
                if (root.TryGetComponent<ParkedVehicle>(out var parked)) parked.enabled = false;
                if (root.TryGetComponent<VehicleSnowCover>(out var snow)) snow.covered = false;
                if (root.TryGetComponent<VehiclePaint>(out var paint))
                {
                    if (paint.HasRemovableBeacon) paint.SetBeaconInstalled(false);
                    if (patrol) paint.ApplyLightbarPaint();
                }
                var ai = root.AddComponent<TrafficDriver>();
                if (!string.IsNullOrEmpty(id) && root.TryGetComponent<VehicleGrime>(out var grime))
                    grime.KeepTrafficBindings();
                ai.trafficId = id;
                ai.vehicle = root.GetComponent<VehicleController>();
                return ai;
            }
        }

        List<TrafficModel> fleet;
        internal List<TrafficModel> TrafficFleet
        {
            get
            {
                if (fleet != null) return fleet;
                fleet = new()
                {
                    new(vazPrefab), new(vaz2109Prefab), new(volgaPrefab), new(vaz2106Prefab, true),
                    new(mercedesPrefab), new(vaz2106Prefab), new(taxiPrefab), new(vaz2109Prefab, true),
                    new(standardMercedes), new(cleanMercedes)
                };
                fleet.RemoveAll(model => !model.prefab);
                return fleet;
            }
        }
        internal static IEnumerable<(string id, string label)> TrafficEntries()
        {
            foreach (var item in CatalogItems)
                if (item.type == Model.Car && item.source != BusSource)
                    yield return (item.source, item.caption);
            yield return (Vaz2106Source + "-patrol", "ВАЗ-2106 · Милиция");
            yield return (Vaz2109Source + "-patrol", "ВАЗ-2109 · Милиция");
        }

        // The playground keeps its scripted fleet. City roads use the car catalog.
        List<TrafficModel> cityFleet;
        int mercedesVariants;
        internal List<TrafficModel> CityFleet
        {
            get
            {
                if (cityFleet != null) return cityFleet;
                cityFleet = new();
                foreach (var (id, _) in TrafficEntries())
                {
                    bool patrol = id.EndsWith("-patrol", System.StringComparison.Ordinal);
                    var source = patrol ? id.Substring(0, id.Length - "-patrol".Length) : id;
                    if (copySources.TryGetValue(source, out var prefab) && prefab)
                        cityFleet.Add(new TrafficModel(prefab, patrol, id));
                    if (id != MercedesSource) continue;
                    if (standardMercedes) cityFleet.Add(new TrafficModel(standardMercedes, false, id));
                    if (cleanMercedes) cityFleet.Add(new TrafficModel(cleanMercedes, false, id));
                }
                mercedesVariants = cityFleet.FindAll(model => model.id == MercedesSource).Count;
                return cityFleet;
            }
        }

        internal int PickCityCar(TrafficProfile profile, float sample)
        {
            var models = CityFleet;
            return TrafficProfile.Pick(models.Count, i =>
            {
                string id = models[i].id;
                return (profile ? profile.Weight(id) : 1f) / (id == MercedesSource ? mercedesVariants : 1);
            }, sample);
        }

        // Prewarm each variant once. Keep a bounded overflow for simultaneous duplicates.
        internal bool PrepareNextStreetCar()
        {
            if (!streets || !Application.isPlaying || !copySources.ContainsKey(VazSource) ||
                streetCars.Count >= CityFleet.Count ||
                !streets.plan.items.Exists(s => !s.Area && s.kind == Feature.Road && s.width >= 3f)) return false;
            var model = CityFleet[streetCars.Count];
            var car = model.Create(Vector3.zero, Quaternion.identity, streets.transform);
            try
            {
                car.citySlot = streetCars.Count;
                car.PrepareForStreet();
                car.gameObject.SetActive(false);
                streetCars.Add(car);
            }
            catch
            {
                Destroy(car.gameObject);
                throw;
            }
            return true;
        }

        void ClearTraffic()
        {
            pedestrians?.Clear();
            pedestrians = null;
            ClearStreetCars();
        }

        internal void ClearStreetCars()
        {
            if (streetLanes == null) return;
            foreach (var ai in streetCars)
                if (ai && (!driver || !driver.vehicle || ai.vehicle != driver.vehicle)) ai.gameObject.SetActive(false);
            streetLanes = null;
            carStarts.Clear();
            nextCar = 0;
        }

        static readonly Unity.Profiling.ProfilerMarker carStartsMarker = new("Driving.TrafficStarts");
        static readonly Unity.Profiling.ProfilerMarker carRouteMarker = new("Driving.TrafficRoute");
        static readonly Unity.Profiling.ProfilerMarker carCreateMarker = new("Driving.TrafficCreate");
        static readonly Unity.Profiling.ProfilerMarker carReuseMarker = new("Driving.TrafficReuse");
        static readonly Unity.Profiling.ProfilerMarker carLaunchMarker = new("Driving.TrafficLaunch");
        void UpdateStreetCars()
        {
#if UNITY_EDITOR
            using var measureStreetTraffic = DriveMarkers.Measure(DrivePart.StreetTraffic);
#elif UNITY_STANDALONE_WIN
            using var measureStreetTraffic = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.StreetTraffic);
#endif
            if (Time.time < nextCar || !vazPrefab || VehicleDamage.ImpactThisFrame) return;
            nextCar = Time.time + .6f;
            var focus = cameraMode.FreeMode ? transform.position :
                driver.vehicle ? driver.vehicle.transform.position : driver.walker.transform.position;
            var centre = new Vector2(focus.x, focus.z);
            if (streetLanes == null || (centre - startCentre).sqrMagnitude > 100)
            {
                using var measure = carStartsMarker.Auto();
                streetLanes ??= new StreetLanes(streets.plan);
                startCentre = centre;
                carStarts.Clear();
                foreach (var lane in streetLanes.lanes)
                for (float at = 3; at < lane.Length - 3; at += 9)
                {
                    float distance = (lane.Point(at) - centre).sqrMagnitude;
                    if (distance > 18 * 18 && distance < 125 * 125) carStarts.Add((lane, at));
                }
            }

            int count = 0;
            foreach (var ai in streetCars)
            {
                if (!ai) continue;
                if (!ai.enabled || ai.vehicle == driver.vehicle) continue;
                if (ai.gameObject.activeSelf && (ai.Arrived || (ai.transform.position - focus).sqrMagnitude > 155 * 155))
                    ai.gameObject.SetActive(false);
                if (ai.gameObject.activeSelf) count++;
            }
            if (carStarts.Count == 0 || count >= Mathf.Clamp(carStarts.Count / 5, 1, MaxStreetCars)) return;
            int slot = PickCityCar(TrafficProfile.City, Random.value);
            if (slot < 0) return;
            var model = CityFleet[slot];
            TrafficDriver free = null;
            foreach (var candidate in streetCars)
                if (candidate && candidate.citySlot == slot && !candidate.gameObject.activeSelf &&
                    candidate.vehicle != driver.vehicle)
                {
                    free = candidate;
                    break;
                }
            bool bus = model.prefab == busPrefab;
            int first = Random.Range(0, carStarts.Count);
            // Prefer a long approach, but keep short streets usable on small maps.
            int attempts = Mathf.Min(12, carStarts.Count);
            for (int i = 0; i < attempts; i++)
            {
                var (lane, at) = carStarts[(first + i) % carStarts.Count];
                var point = lane.Point(at);
                var axis = lane.Direction(at);
                float minDistance = i < attempts * 3 / 4 ? 40f : 18f;
                if ((point - centre).sqrMagnitude < minDistance * minDistance || axis.sqrMagnitude < .5f) continue;
                var spawn = new Vector3(point.x, 0, point.y);
                if (streets.Ground != null && !streets.Ground.Supported(spawn, 10)) continue;
                var rotation = Quaternion.LookRotation(new Vector3(axis.x, 0, axis.y));
                spawn.y = streets.HeightAt(spawn) + (bus ? ArticulatedBus.GroundOffset : .1f);
                var half = bus ? new Vector3(1.4f, 1.3f, 10f) : new Vector3(1.15f, .65f, 6f);
                if (Physics.CheckBox(spawn + Vector3.up * .86f, half, rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3[] route;
                using (carRouteMarker.Auto()) route = streetLanes.Route(lane, at, routeWidths, routeOffsets);
                if (route.Length < 6) continue;
                if (bus)
                {
                    // The articulated bus needs a straight, wide run and room for both sections.
                    int end = 0;
                    while (end < route.Length && routeWidths[end] >= 6f &&
                        Mathf.Abs(Vector3.Dot(route[end] - route[0], rotation * Vector3.right)) < .75f) end++;
                    if (end < 2 || Vector3.Distance(route[0], route[end - 1]) < 36f) continue;
                    System.Array.Resize(ref route, end);
                    routeWidths.RemoveRange(end, routeWidths.Count - end);
                    routeOffsets.RemoveRange(end, routeOffsets.Count - end);
                }
                // Only wake a block after checking the route. Replanning for
                // every rejected candidate would repeatedly scan the same area.
                if (!districtsReady || !Within(spawn, lastEye, lastRadius - 12))
                {
                    RefreshDistricts(spawn);
                    if (Physics.CheckBox(spawn + Vector3.up * .86f, half, rotation, ~0, QueryTriggerInteraction.Ignore)) return;
                }
                if (AwaitingObstacle(spawn)) return;
                if (!free)
                {
                    using var measure = carCreateMarker.Auto();
                    free = model.Create(spawn, rotation, streets.transform);
                    free.citySlot = slot;
                    if (streetCars.Count >= CityFleet.Count + MaxStreetCars)
                    {
                        for (int j = CityFleet.Count; j < streetCars.Count; j++)
                        {
                            var old = streetCars[j];
                            if (old && (old.gameObject.activeSelf || old.vehicle == driver.vehicle)) continue;
                            if (old && weather) weather.UnregisterVehicle(old.vehicle);
                            if (old) Destroy(old.gameObject);
                            streetCars.RemoveAt(j);
                            break;
                        }
                    }
                    streetCars.Add(free);
                    RegisterVehicle(free.vehicle);
                }
                else
                {
                    using var measure = carReuseMarker.Auto();
                    free.transform.SetPositionAndRotation(spawn, rotation);
                    free.gameObject.SetActive(true);
                    free.vehicle.body.position = spawn;
                    free.vehicle.body.rotation = rotation;
                    free.RefreshCityDriver();
                    if (free.awaitingFirstTrip)
                    {
                        RegisterVehicle(free.vehicle);
                        free.awaitingFirstTrip = false;
                    }
                    else
                    {
                        streets.BindVehicle(free.vehicle);
                        free.vehicle.CaptureSpawnPose();
                        free.vehicle.ResetVehicle();
                    }
                }
                using var measureLaunch = carLaunchMarker.Auto();
                var car = free.vehicle;
                var speeds = TrafficDriver.StreetSpeeds(route, routeWidths, Random.value);
                free.FollowStreet(route, speeds[0], speeds, routeWidths.ToArray(), routeOffsets.ToArray());
                // Parked prefabs can start with lights explicitly off. Restore the
                // normal driving mode on both first spawn and pool reuse.
                car.SpawnWithRunningEngine();
                if (car.TryGetComponent<VehicleInteractions>(out var controls)) controls.StartEngineWithHeadlights();
                car.SetInput(0, 0, false);
                float speed = free.SpawnSpeedMps();
                car.body.linearVelocity = free.transform.forward * speed;
                if (bus) free.GetComponent<ArticulatedBus>().trailer.linearVelocity = car.body.linearVelocity;
                car.MatchRollingGear(speed);
                trafficLaunchFrame = Time.frameCount;
                return;
            }
        }
    }
}
