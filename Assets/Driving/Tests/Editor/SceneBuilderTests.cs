using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class SceneBuilderTests
    {
        [Test] public void RebuildingAndReopeningSceneKeepsParkedAndTrafficFleetWired()
        {
            DrivingSceneBuilder.Build(); DrivingSceneBuilder.Build();
            EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            var cars=Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            var driver=Object.FindFirstObjectByType<VehicleInput>();
            Assert.That(cars.Length,Is.EqualTo(15));
            Assert.That(Object.FindObjectsByType<WheelCollider>(FindObjectsSortMode.None).Length,Is.EqualTo(60));
            var models=cars.Select(c=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(c.gameObject)).ToArray();
            Assert.That(models.Count(path=>path=="Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"),Is.EqualTo(13));
            Assert.That(models.Count(path=>path=="Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab"),Is.EqualTo(2));
            Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            var ground=GameObject.Find("Ground").GetComponent<Renderer>();
            var asphalt=GameObject.Find("Asphalt").GetComponent<Renderer>();
            Assert.That(ground.bounds.max.y,Is.LessThan(asphalt.bounds.min.y),"Ground must stay below the asphalt to avoid z-fighting.");
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            foreach(var car in cars)
            {
                var sound=car.GetComponent<VehicleAudio>();
                Assert.That(sound,Is.Not.Null);
                Assert.That(sound.vehicle,Is.SameAs(car));
                foreach(var source in new[]{sound.idleEngine,sound.loadedEngine,sound.tireSlip,sound.brakeFriction})
                {
                    Assert.That(source,Is.Not.Null); Assert.That(source.clip,Is.Not.Null);
                    bool bankEngine=sound.engineBank && (source==sound.idleEngine || source==sound.loadedEngine);
                    if(bankEngine) Assert.That(source.clip.samples,Is.Positive);
                    else Assert.That(source.clip.length,Is.GreaterThan(1f));
                    bool worldEngine = (car.GetComponent<VehicleInteractions>().useZhiguliDrivingPose || sound.ignitionClip) &&
                        (source == sound.loadedEngine || source == sound.idleEngine);
                    Assert.That(source.spatialBlend,Is.EqualTo(car == driver.vehicle && !worldEngine ? 0f : 1f));
                }
                Assert.That(car.GetComponent<VehicleDamage>(),Is.Not.Null);
                Assert.That(car.GetComponent<SnowWheelTracks>(),Is.Not.Null);
                Assert.That(car.body,Is.Not.Null);
                foreach(var wheel in car.wheels) Assert.That(wheel,Is.Not.Null);
            }
            var traffic=Object.FindFirstObjectByType<TrafficPopulation>().seeds;
            var population=Object.FindFirstObjectByType<TrafficPopulation>();
            Assert.That(population.desiredCount,Is.EqualTo(20));
            Assert.That(population.useRingTraffic,Is.True);
            var colours=new System.Collections.Generic.HashSet<Material>();
            foreach(var ai in traffic)
            {
                Assert.That(ai.cruisingSpeed,Is.InRange(50f,80f));
                var paint=ai.GetComponent<VehiclePaint>();
                colours.Add(paint.palette[paint.colourIndex]);
                foreach(var other in traffic) if(other!=ai) Assert.That(Vector3.Distance(ai.transform.position,other.transform.position),Is.GreaterThan(25f));
            }
            var clockwise=RingRoad.TrafficRoute(true);
            var counterClockwise=RingRoad.TrafficRoute(false);
            Assert.That(traffic.Count(ai=>ai.waypoints.SequenceEqual(clockwise)),Is.EqualTo(2));
            Assert.That(traffic.Count(ai=>ai.waypoints.SequenceEqual(counterClockwise)),Is.EqualTo(2));
            Assert.That(colours.Count,Is.EqualTo(4));
            var inputs=Object.FindObjectsByType<VehicleInput>(FindObjectsSortMode.None);
            Assert.That(inputs.Length,Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None).Length,Is.EqualTo(14));
            var rowPaints=cars.Where(c=>!c.GetComponent<TrafficDriver>()).Select(c=>c.GetComponent<VehiclePaint>()).Where(p=>p).ToArray();
            Assert.That(rowPaints.Select(p=>p.ColourName).Distinct().Count(),Is.EqualTo(6));
            foreach(var paint in rowPaints)
                Assert.That(paint.GetComponentsInChildren<MeshRenderer>().Any(r=>r.sharedMaterials.Contains(paint.palette[paint.colourIndex])),Is.True);
            Assert.That(cars.Count(c=>c.GetComponent<VehicleSnowCover>().covered),Is.EqualTo(8));
            var parkedFleet=driver.vehicles.Take(15).ToArray();
            foreach(var parked in parkedFleet)
                Assert.That(new SerializedObject(parked.GetComponent<VehicleInteractions>())
                    .FindProperty("startEngineOff").boolValue,Is.True);
            Assert.That(parkedFleet.Count(c=>SnowRoadNetwork.PracticeLot.Contains(
                new Vector2(c.transform.position.x,c.transform.position.z))),Is.EqualTo(5));
            Assert.That(parkedFleet.Count(c=>Mathf.Abs(c.transform.position.x-10.5f)<.1f),Is.EqualTo(5));
            Assert.That(parkedFleet.Count(c=>Mathf.Abs(c.transform.position.x+31.5f)<.1f),Is.EqualTo(4));
            var fire = Object.FindFirstObjectByType<ParkingFire>();
            Assert.That(fire, Is.Not.Null);
            Assert.That(fire.GetComponent<BoxCollider>().bounds.size, Is.EqualTo(Vector3.one));
            var mercedes = cars.Single(c => c.GetComponent<VehicleSnowCover>().covered &&
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(c.gameObject) ==
                "Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            var entrance = GameObject.Find("Courtyard House 14").transform.TransformPoint(5.25f, 0f, -5.37f);
            Assert.That(Vector3.Distance(mercedes.transform.position, entrance), Is.InRange(4f, 6f));
            Assert.That(mercedes.GetComponent<VehicleInteractions>().AccessDoor(driver.walker.transform.position), Is.Zero);
            Assert.That(Vector3.Distance(driver.walker.transform.position, mercedes.transform.position), Is.InRange(1.4f, 2.1f));
            Assert.That(mercedes.GetComponent<VehicleAudio>().ignitionClip, Is.Not.Null);
            Assert.That(mercedes.GetComponent<VehicleAudio>().useSharedImpactSounds, Is.True);
            Assert.That(cars.Min(c => Vector3.Distance(c.transform.position, fire.transform.position)), Is.GreaterThan(30f));
            var wall=GameObject.Find("Practice lot brick crash wall").GetComponent<BoxCollider>();
            Assert.That(wall.isTrigger,Is.False);
            var first=driver.vehicle;
            var follow=Object.FindFirstObjectByType<TopDownCamera>();
            Assert.That(follow.target,Is.SameAs(driver.walker.transform));
            var hud=Object.FindFirstObjectByType<DrivingHUD>();
            for(int i=1;i<=cars.Length;i++)
            {
                driver.SwitchVehicle();
                Assert.That(driver.vehicle,Is.SameAs(driver.vehicles[i%cars.Length]));
                Assert.That(follow.target,Is.SameAs(driver.vehicle.transform));
                Assert.That(hud.vehicle,Is.SameAs(driver.vehicle));
                var ai=driver.vehicle.GetComponent<TrafficDriver>();
                if(ai) Assert.That(ai.enabled,Is.False);
            }
            Assert.That(driver.vehicle,Is.SameAs(first));
            Assert.That(driver.walker,Is.Not.Null);
            Assert.That(Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None),Is.Empty);
        }
    }
}
