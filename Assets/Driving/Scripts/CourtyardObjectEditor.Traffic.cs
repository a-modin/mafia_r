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
        readonly List<float> routeWidths = new();
        Vector2 startCentre;
        float nextCar;

        void StartTrafficView()
        {
            streetLanes = new StreetLanes(streets.plan);
            if (!streetLanes.TryLongestRoadView(out var point, out var axis)) return;

            var eye = OnGround(new Vector3(point.x, 0, point.y), 1.65f);
            cameraMode.SetFreeMode(true);
            transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(axis.x, -.08f, axis.y)));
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

        void UpdateStreetCars()
        {
            if (Time.time < nextCar || !vazPrefab) return;
            nextCar = Time.time + .6f;
            var focus = cameraMode.FreeMode ? transform.position :
                driver.vehicle ? driver.vehicle.transform.position : driver.walker.transform.position;
            var centre = new Vector2(focus.x, focus.z);
            if (streetLanes == null || (centre - startCentre).sqrMagnitude > 100)
            {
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
            TrafficDriver free = null;
            foreach (var ai in streetCars)
            {
                if (!ai) continue;
                if (ai.gameObject.activeSelf && (ai.Arrived || (ai.transform.position - focus).sqrMagnitude > 155 * 155))
                    ai.gameObject.SetActive(false);
                if (ai.gameObject.activeSelf) count++;
                else if (!free) free = ai;
            }
            if (carStarts.Count == 0 || count >= Mathf.Clamp(carStarts.Count / 5, 1, MaxStreetCars)) return;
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
                var rotation = Quaternion.LookRotation(new Vector3(axis.x, 0, axis.y));
                spawn.y = streets.HeightAt(spawn) + .1f;
                if (Physics.CheckBox(spawn + Vector3.up * .86f, new Vector3(1.15f, .65f, 6f),
                    rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                var route = streetLanes.Route(lane, at, routeWidths);
                if (route.Length < 6) continue;
                if (!free)
                {
                    var model = (streetCars.Count % 3) switch
                    {
                        1 when vaz2109Prefab => vaz2109Prefab,
                        2 when vaz2106Prefab => vaz2106Prefab,
                        _ => vazPrefab
                    };
                    var root = Instantiate(model, spawn, rotation, streets.transform);
                    root.GetComponent<ParkedVehicle>().enabled = false;
                    root.GetComponent<VehicleSnowCover>().covered = false;
                    free = root.AddComponent<TrafficDriver>();
                    free.vehicle = root.GetComponent<VehicleController>();
                    streetCars.Add(free);
                    RegisterVehicle(free.vehicle);
                }
                else
                {
                    free.transform.SetPositionAndRotation(spawn, rotation);
                    free.gameObject.SetActive(true);
                    streets.BindVehicle(free.vehicle);
                    free.vehicle.body.position = spawn;
                    free.vehicle.body.rotation = rotation;
                    free.vehicle.CaptureSpawnPose();
                    free.vehicle.ResetVehicle();
                }
                var car = free.vehicle;
                var speeds = TrafficDriver.StreetSpeeds(route, routeWidths, Random.value);
                free.FollowStreet(route, speeds[0], speeds, routeWidths.ToArray());
                // Parked prefabs can start with lights explicitly off. Restore the
                // normal driving mode on both first spawn and pool reuse.
                car.SpawnWithRunningEngine();
                if (car.TryGetComponent<VehicleInteractions>(out var controls)) controls.StartEngineWithHeadlights();
                car.SetInput(0, 0, false);
                float speed = free.SpawnSpeedMps();
                car.body.linearVelocity = free.transform.forward * speed;
                car.MatchRollingGear(speed);
                return;
            }
        }
    }
}
