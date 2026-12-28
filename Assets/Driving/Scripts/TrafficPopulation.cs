using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    public sealed class TrafficPopulation : MonoBehaviour
    {
        public TrafficDriver[] seeds;
        public VehicleInput driver;
        public WorldAtmosphere world;
        [Range(0,20)] public int desiredCount=20;
        public bool useRingTraffic;
        List<TrafficDriver> pool=new List<TrafficDriver>();
        VehicleController previousPlayer;
        CourtyardObjectEditor catalog;
        float nextRetry;
        readonly Collider[] spawnObstacles=new Collider[32];
        public int ActiveCount
        {
            get { int count=0; foreach(var ai in pool) if(ai&&(ai.gameObject.activeSelf || NearbyActors.IsSleeping(ai.gameObject))&&(!driver||ai.vehicle!=driver.vehicle)) count++; return count; }
        }
        void Start()=>SetCount(desiredCount);
        [SerializeField, HideInInspector] List<GameObject> pausedActors = new();
        [SerializeField, HideInInspector] VehicleController soloCar;
        VehicleController visibilityPlayer;
        [field: SerializeField] public bool SoloDriving { get; private set; }
        [field: SerializeField] public bool TrafficPaused { get; private set; }

        public void SetTrafficPaused(bool enabled)
        {
            if (enabled == TrafficPaused) return;
            TrafficPaused = enabled;
            ApplyVehicleVisibility();
        }

        public void SetSoloDriving(bool enabled)
        {
            if (enabled == SoloDriving) return;
            if (enabled && (!driver || !driver.vehicle || driver.IsTransitioning)) return;
            SoloDriving = enabled;
            soloCar = enabled ? driver.vehicle : null;
            ApplyVehicleVisibility();
        }

        void ApplyVehicleVisibility()
        {
            NearbyActors.RestoreAll();
            visibilityPlayer = driver ? driver.vehicle : null;
            // Restore only vehicles hidden by these switches before applying their combined state.
            foreach (var actor in pausedActors)
                if (actor) actor.SetActive(true);
            pausedActors.Clear();
            if (!SoloDriving && !TrafficPaused) return;

            var currentCar = driver ? driver.vehicle : null;
            foreach (var car in FindObjectsByType<VehicleController>(FindObjectsSortMode.None))
            {
                if (car.gameObject.scene != gameObject.scene || car == currentCar) continue;
                bool trafficCar = car.TryGetComponent<TrafficDriver>(out var ai) && ai.isActiveAndEnabled;
                if (!SoloDriving && !(TrafficPaused && trafficCar)) continue;
                pausedActors.Add(car.gameObject);
                car.gameObject.SetActive(false);
            }
        }

        void Update()
        {
            if (SoloDriving && (!driver || !soloCar || driver.vehicle != soloCar))
                SetSoloDriving(false);
            if (SoloDriving || TrafficPaused)
            {
                if (visibilityPlayer != (driver ? driver.vehicle : null)) ApplyVehicleVisibility();
                return;
            }
            if ((driver && previousPlayer != driver.vehicle) || (ActiveCount < desiredCount && Time.time >= nextRetry))
                SetCount(desiredCount);
        }
        bool PlaceSafely(TrafficDriver ai,int preferred)
        {
            var route=ai.waypoints;
            int start=((preferred / 2) * route.Length / 10 + (preferred % 2) * route.Length / 20) % route.Length;
            if (useRingTraffic)
            {
                float total = 0f;
                for (int i = 0; i < route.Length; i++)
                    total += Vector3.Distance(route[i], route[(i + 1) % route.Length]);
                float distance = Mathf.Repeat((preferred / 2) * .1f, 1f) * total;
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float remaining = Mathf.Repeat(distance + attempt * 14f, total);
                    for (int i = 0; i < route.Length; i++)
                    {
                        var segment = route[(i + 1) % route.Length] - route[i];
                        float length = segment.magnitude;
                        if (remaining <= length)
                        {
                            if (TryPlace(ai, route[i] + segment * (remaining / length), Quaternion.LookRotation(segment)))
                                return true;
                            break;
                        }
                        remaining -= length;
                    }
                }
                return false;
            }
            for(int offset=0;offset<route.Length;offset++)
            {
                int index=(start+offset)%route.Length;
                if (TryPlace(ai, route[index], Quaternion.LookRotation(route[(index+1)%route.Length]-route[index])))
                    return true;
            }
            return false;
        }

        bool TryPlace(TrafficDriver ai, Vector3 point, Quaternion rotation)
        {
            bool articulated = ai.TryGetComponent<ArticulatedBus>(out var bus);
            var probe = point + Vector3.up * (articulated ? 1.65f : .8f);
            int count = Physics.OverlapBoxNonAlloc(probe, articulated ? new Vector3(1.4f, 1.4f, 10f) : new Vector3(1.25f, .6f, 2.8f),
                spawnObstacles, rotation, ~0, QueryTriggerInteraction.Ignore);
            if (count == spawnObstacles.Length) return false;
            for (int i = 0; i < count; i++)
                if (!spawnObstacles[i].transform.IsChildOf(ai.transform)) return false;

            var car = ai.vehicle;
            car.ResetVehicle();
            if (!driver || car != driver.vehicle) car.AssignTrafficWear(Random.value);
            car.SpawnWithRunningEngine();
            var position = point + Vector3.up * SpawnHeight(car);
            car.transform.SetPositionAndRotation(position, rotation);
            car.body.position = position;
            car.body.rotation = rotation;
            if (articulated) bus.SetPose(position, rotation);
            if (car.TryGetComponent<VehicleInteractions>(out var controls)) controls.StartEngineWithHeadlights();
            car.CaptureSpawnPose();
            Physics.SyncTransforms();
            return true;
        }
        static float SpawnHeight(VehicleController car)=>car.GetComponent<ArticulatedBus>() ? ArticulatedBus.GroundOffset : car.GetComponent<VehicleInteractions>() ? .08f : .8f;
        public void SetCount(int count)
        {
            if (SoloDriving || TrafficPaused) return;
            desiredCount=Mathf.Clamp(count,0,20);
            if(pool.Count==0&&seeds!=null)
            {
                catalog = FindFirstObjectByType<CourtyardObjectEditor>(FindObjectsInactive.Include);
                pool.AddRange(seeds);
                foreach (var seed in pool)
                {
                    seed.vehicle.CaptureSpawnPose();
                    if (!useRingTraffic && seed.gameObject.activeSelf && (!driver || seed.vehicle != driver.vehicle))
                        seed.vehicle.AssignTrafficWear(Random.value);
                }
                if(useRingTraffic)
                    for(int i=0;i<pool.Count;i++)
                    {
                        pool[i].waypoints=RingRoad.TrafficRoute(i%2==1);
                        pool[i].FollowRingLane = true;
                        pool[i].cruisingSpeed = 54f;
                        if (!driver || pool[i].vehicle != driver.vehicle)
                            pool[i].gameObject.SetActive(false);
                    }
            }
            if(pool.Count==0) return;
            int wanted=desiredCount;
            foreach(var ai in pool) if(driver&&ai.vehicle==driver.vehicle) { wanted++; break; }
            while(pool.Count<wanted)
            {
                TrafficDriver ai;
                if (catalog && catalog.TrafficFleet.Count > 0)
                {
                    var fleet = catalog.TrafficFleet;
                    // The scene seeds already supply the 2107.
                    int slot = (pool.Count - seeds.Length + 1) % fleet.Count;
                    ai = fleet[slot].Create(Vector3.zero, Quaternion.identity, transform);
                    ai.gameObject.SetActive(false);
                    ai.waypoints = pool[0].waypoints;
                    ai.stopLines = pool[0].stopLines;
                }
                else
                {
                    ai = Instantiate(pool[0], transform);
                    ai.gameObject.SetActive(false);
                }
                var car = ai.vehicle;
                car.SetInput(0,0,false);
                if (useRingTraffic)
                {
                    ai.waypoints = RingRoad.TrafficRoute(pool.Count % 2 == 1);
                    ai.FollowRingLane = true;
                }
                int index=(pool.Count*ai.waypoints.Length/13)%ai.waypoints.Length;
                car.transform.SetPositionAndRotation(ai.waypoints[index]+Vector3.up*SpawnHeight(car),Quaternion.LookRotation(ai.waypoints[(index+1)%ai.waypoints.Length]-ai.waypoints[index]));
                car.body.position=car.transform.position; car.body.rotation=car.transform.rotation; car.body.linearVelocity=Vector3.zero; car.body.angularVelocity=Vector3.zero;
                ai.enabled=true; ai.cruisingSpeed=useRingTraffic ? 54f : 50+(pool.Count%4)*10; car.CaptureSpawnPose(); pool.Add(ai);
                if(driver) { var vehicles=new List<VehicleController>(driver.vehicles); vehicles.Add(car); driver.vehicles=vehicles.ToArray(); }
                if(world) world.RegisterVehicle(car);
            }
            Physics.SyncTransforms();
            nextRetry=Time.time+0.5f;
            int active=0;
            foreach(var ai in pool)
            {
                bool player=driver&&ai.vehicle==driver.vehicle;
                bool enable=player||active<desiredCount;
                if((ai.gameObject.activeSelf || NearbyActors.IsSleeping(ai.gameObject))!=enable)
                {
                    if(enable) enable=PlaceSafely(ai,pool.IndexOf(ai));
                    NearbyActors.Remove(ai.gameObject);
                    ai.gameObject.SetActive(enable);
                }
                if(!player&&enable) active++;
            }
            previousPlayer=driver?driver.vehicle:null;
        }
    }
}
