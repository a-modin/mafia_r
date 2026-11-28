using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    public sealed class TrafficPopulation : MonoBehaviour
    {
        public TrafficDriver[] seeds;
        public VehicleInput driver;
        public WorldAtmosphere world;
        [Range(0,12)] public int desiredCount=4;
        readonly List<TrafficDriver> pool=new List<TrafficDriver>();
        VehicleController previousPlayer;
        GameObject prototype;
        float nextRetry;
        readonly Collider[] spawnObstacles=new Collider[32];
        public int ActiveCount
        {
            get { int count=0; foreach(var ai in pool) if(ai&&ai.gameObject.activeSelf&&(!driver||ai.vehicle!=driver.vehicle)) count++; return count; }
        }
        void Start()=>SetCount(desiredCount);
        void Update() { if((driver&&previousPlayer!=driver.vehicle)||(ActiveCount<desiredCount&&Time.time>=nextRetry)) SetCount(desiredCount); }
        bool PlaceSafely(TrafficDriver ai,int preferred)
        {
            var route=ai.waypoints;
            int start=preferred*route.Length/13;
            for(int offset=0;offset<route.Length;offset++)
            {
                int index=(start+offset)%route.Length;
                var position=route[index]+Vector3.up*0.8f;
                var rotation=Quaternion.LookRotation(route[(index+1)%route.Length]-route[index]);
                int count=Physics.OverlapBoxNonAlloc(position,new Vector3(1.25f,0.6f,2.8f),spawnObstacles,rotation,~0,QueryTriggerInteraction.Ignore);
                bool occupied=count==spawnObstacles.Length;
                for(int i=0;i<count;i++) if(!spawnObstacles[i].transform.IsChildOf(ai.transform)) { occupied=true; break; }
                if(occupied) continue;
                var car=ai.vehicle; car.ResetVehicle(); position.y=route[index].y+SpawnHeight(car); car.transform.SetPositionAndRotation(position,rotation);
                car.body.position=position; car.body.rotation=rotation; car.CaptureSpawnPose(); Physics.SyncTransforms(); return true;
            }
            return false;
        }
        static float SpawnHeight(VehicleController car)=>car.GetComponent<VehicleInteractions>() ? .08f : .8f;
        public void SetCount(int count)
        {
            desiredCount=Mathf.Clamp(count,0,12);
            if(pool.Count==0&&seeds!=null) pool.AddRange(seeds);
            if(pool.Count==0) return;
            if(!prototype)
            {
                prototype=Instantiate(pool[0].gameObject); prototype.name="Pristine traffic template"; prototype.SetActive(false); prototype.transform.SetParent(transform);
            }
            int wanted=desiredCount;
            foreach(var ai in pool) if(driver&&ai.vehicle==driver.vehicle) { wanted++; break; }
            while(pool.Count<wanted)
            {
                var clone=Instantiate(prototype,transform); clone.name=pool[0].name.Split('·')[0].Trim()+" · traffic "+pool.Count;
                var paint=clone.GetComponent<VehiclePaint>(); if(paint) paint.Apply(pool.Count+2);
                var ai=clone.GetComponent<TrafficDriver>(); var car=ai.vehicle; car.SetInput(0,0,false);
                int index=(pool.Count*ai.waypoints.Length/13)%ai.waypoints.Length;
                car.transform.SetPositionAndRotation(ai.waypoints[index]+Vector3.up*SpawnHeight(car),Quaternion.LookRotation(ai.waypoints[(index+1)%ai.waypoints.Length]-ai.waypoints[index]));
                car.body.position=car.transform.position; car.body.rotation=car.transform.rotation; car.body.linearVelocity=Vector3.zero; car.body.angularVelocity=Vector3.zero;
                ai.enabled=true; ai.cruisingSpeed=50+(pool.Count%4)*10; car.CaptureSpawnPose(); pool.Add(ai);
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
                if(ai.gameObject.activeSelf!=enable)
                {
                    if(enable) enable=PlaceSafely(ai,pool.IndexOf(ai));
                    ai.gameObject.SetActive(enable);
                }
                if(!player&&enable) active++;
            }
            previousPlayer=driver?driver.vehicle:null;
        }
    }
}
