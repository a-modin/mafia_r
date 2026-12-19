using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class PlayerAndTrafficTests
    {
        [TestCase(34, false)]
        [TestCase(24, true)]
        [TestCase(34, true)]
        public void OpposingStreetCarsPassAtSharpCourtyardBend(int speed, bool useVaz)
        {
            var plan = new Streets.StreetPlan();
            plan.items.Add(new Streets.Street(Streets.Feature.Road, new(-57.5f,42.5f), new(58.3f,41.2f)) { width = 8.6f });
            plan.items.Add(new Streets.Street(Streets.Feature.Road, new(21.9f,-35.1f), new(58.3f,41.2f)) { width = 8f });
            var roads = new Streets.StreetLanes(plan);
            var drivers = new TrafficDriver[2];
            for (int i = 0; i < drivers.Length; i++)
            {
                var lane = roads.lanes[i * 2];
                var route = roads.Route(lane, lane.Length - 32);
                Assert.IsEmpty(roads.Route(lane, lane.Length - 6), "Skip spawns inside the turn");
                VehicleController car;
                if (useVaz)
                {
                    var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
                    var root = Object.Instantiate(prefab, route[0] + Vector3.up * .1f, Quaternion.identity);
                    root.GetComponent<ParkedVehicle>().enabled = false;
                    car = root.GetComponent<VehicleController>();
                    car.SetEngineRunning(true);
                }
                else car = DrivingSceneBuilder.CreateHatchback(route[0] + Vector3.up * .8f);
                car.transform.rotation = Quaternion.LookRotation(route[1] - route[0]);
                var ai = drivers[i] = car.gameObject.AddComponent<TrafficDriver>();
                ai.vehicle = car;
                ai.FollowStreet(route, speed);
            }
            Physics.SyncTransforms();
            float closest = float.MaxValue;
            for (int i = 0; i < 800; i++)
            {
                foreach (var ai in drivers)
                {
                    if (i >= 100) ai.DriveStep();
                    Tick.Invoke(ai.vehicle, null);
                }
                Physics.Simulate(.02f);
                closest = Mathf.Min(closest, Vector3.Distance(drivers[0].transform.position, drivers[1].transform.position));
            }
            TestContext.WriteLine($"Positions {drivers[0].transform.position} {drivers[1].transform.position}, clearance between centres {closest}");
            Assert.Greater(closest, 2.5f);
            Assert.Less(drivers[0].transform.position.z, 20f);
            Assert.Less(drivers[1].transform.position.x, 35f);
        }
        static readonly MethodInfo Tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.NonPublic|BindingFlags.Instance);
        SimulationMode mode;
        [SetUp] public void Setup()
        {
            mode=Physics.simulationMode; Physics.simulationMode=SimulationMode.Script;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position=new Vector3(0,-0.5f,0); floor.transform.localScale=new Vector3(400,1,400);
        }
        [TearDown] public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single); Physics.simulationMode=mode;
        }
        [Test] public void PassengerSideDoesNotBlockAnotherCarsDriverDoor()
        {
            var driver = new GameObject("Driver").AddComponent<VehicleInput>();
            driver.walker = new GameObject("Walker").AddComponent<WalkingPlayer>();
            var left = DrivingSceneBuilder.CreateVehicle(new Vector3(-1.3f,.65f,0));
            var right = DrivingSceneBuilder.CreateVehicle(new Vector3(1.7f,.65f,0));
            left.gameObject.AddComponent<VehicleInteractions>();
            right.gameObject.AddComponent<VehicleInteractions>();
            driver.vehicles = new[] { left, right };
            Assert.That(driver.NearestVehicle(), Is.SameAs(right));
            right.gameObject.SetActive(false);
            Assert.That(driver.NearestVehicle(), Is.SameAs(left));
            Assert.That(driver.BeginEnterNearestVehicle(), Is.False);
            Assert.That(driver.Hint, Does.Contain("левой передней двери"));
        }
        [Test] public void HoldingBrakeAndGasSpinsRearWheelsWhileFrontBrakesHoldCar()
        {
            var car = DrivingSceneBuilder.CreateVehicle(new Vector3(0, .65f, 0));
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++) { Tick.Invoke(car, null); Physics.Simulate(.02f); }
            Vector3 start = car.body.position;
            car.SetInput(1f, 0f, false, false, 1f);
            float wheelRpm = 0f, engineRpm = 0f;
            for (int i = 0; i < 250; i++)
            {
                Tick.Invoke(car, null);
                Physics.Simulate(.02f);
                if (i < 200) continue;
                wheelRpm += Mathf.Abs(car.wheels[2].rpm) / 50f;
                engineRpm += car.EngineRpm / 50f;
            }
            Assert.That(car.SpeedKph, Is.LessThan(1f));
            Assert.That(Vector3.Distance(start, car.body.position), Is.LessThan(.5f));
            Assert.That(wheelRpm, Is.GreaterThan(80f));
            Assert.That(car.wheels[0].brakeTorque, Is.GreaterThan(0f));
            Assert.That(car.wheels[2].brakeTorque, Is.Zero);
            Assert.That(engineRpm, Is.GreaterThan(1500f));
            car.SetInput(0f, 0f, false);
            Tick.Invoke(car, null);
            Assert.That(car.BrakeAmount, Is.Zero);
        }

        [Test] public void ExitWalkAndEnterReturnsControlToVehicle()
        {
            var car=DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.65f,0));
            var driver=car.gameObject.AddComponent<VehicleInput>(); driver.vehicle=car; driver.vehicles=new[]{car};
            var hero=new GameObject("Hero"); var capsule=hero.AddComponent<CharacterController>(); var walker=hero.AddComponent<WalkingPlayer>();
            walker.controller=capsule; walker.controller.height=1.8f; walker.controller.radius=0.3f; walker.controller.center=Vector3.up*0.9f;
            walker.visual=new GameObject("Hero visual").transform; walker.visual.SetParent(hero.transform,false); driver.walker=walker;
            var camera=new GameObject("Camera").AddComponent<Camera>().gameObject.AddComponent<TopDownCamera>(); camera.target=car.transform; camera.targetBody=car.body;
            Physics.SyncTransforms(); Assert.That(driver.ExitVehicle(),Is.True);
            Assert.That(driver.vehicle,Is.Null); Assert.That(walker.IsWalking,Is.True);
            Assert.That(camera.target,Is.SameAs(hero.transform));
            var start=hero.transform.position; walker.Move(new Vector2(0,1),0.2f);
            Assert.That(hero.transform.position.z,Is.GreaterThan(start.z+0.3f));
            Assert.That(driver.EnterNearestVehicle(),Is.True);
            Assert.That(driver.vehicle,Is.SameAs(car)); Assert.That(walker.IsWalking,Is.False);
            Assert.That(camera.target,Is.SameAs(car.transform));
        }
        [Test] public void WalkerCompressesWaistDeepSnowButCannotRunThroughHigherSnow()
        {
            var snow=new GameObject("Bank").AddComponent<DeformableSnow>();
            typeof(DeformableSnow).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(snow,null);
            var walker=new GameObject("Walker").AddComponent<WalkingPlayer>();
            var capsule=walker.GetComponent<CharacterController>();
            capsule.height=1.8f; capsule.radius=.29f; capsule.center=Vector3.up*.9f;
            walker.SetWalking(true,Vector3.up*.025f); Physics.SyncTransforms();
            snow.SetSnowHeight(.04f);
            walker.Move(Vector2.up,.1f);
            Assert.That(snow.SnowSurfaceY(Vector2.zero),Is.EqualTo(.04f).Within(.001f));
            snow.SetSnowHeight(.95f);
            for(int i=0;i<25;i++) walker.Move(Vector2.up,.02f);
            Assert.That(walker.transform.position.z,Is.GreaterThan(1.5f));
            Assert.That(snow.SnowSurfaceY(new Vector2(.093f,1)),Is.LessThan(.15f));
            Assert.That(snow.SnowSurfaceY(new Vector2(1,1)),Is.EqualTo(.95f).Within(.001f));
            snow.SetSnowHeight(1.3f);
            var start=walker.transform.position;
            walker.MoveWithStick(Vector2.up,Quaternion.identity,.25f,true);
            Assert.That(walker.transform.position.z,Is.EqualTo(start.z).Within(.01f));
            Assert.That(walker.MovementAmount,Is.Zero);
            Assert.That(snow.SnowSurfaceY(new Vector2(start.x,start.z)),Is.EqualTo(1.3f).Within(.001f));
        }
        [Test] public void WalkingUsesHeadingAndTurnsWithoutStrafing()
        {
            var walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.GetComponent<CharacterController>().height=1.8f;
            walker.GetComponent<CharacterController>().center=Vector3.up*0.9f;
            walker.SetWalking(true,new Vector3(0,0.04f,0));
            walker.transform.rotation=Quaternion.Euler(0,90,0);
            Physics.SyncTransforms();
            walker.Move(Vector2.up,0.2f);
            Assert.That(walker.transform.position.x,Is.GreaterThan(0.5f),"Position="+walker.transform.position+" heading="+walker.transform.eulerAngles);
            Assert.That(Mathf.Abs(walker.transform.position.z),Is.LessThan(0.05f));
            var before=walker.transform.position;
            walker.Move(Vector2.right,0.25f);
            Assert.That(Vector2.Distance(new Vector2(before.x,before.z),new Vector2(walker.transform.position.x,walker.transform.position.z)),Is.LessThan(0.02f));
            Assert.That(Quaternion.Angle(Quaternion.Euler(0,90,0),walker.transform.rotation),Is.InRange(40f,50f));
            var forward=walker.transform.forward; before=walker.transform.position;
            walker.Move(Vector2.down,0.2f);
            Assert.That(Vector3.Dot(walker.transform.position-before,forward),Is.LessThan(-0.5f));
        }
        [TestCase(false)]
        [TestCase(true)]
        public void KeyboardDiagonalUsesCameraYawAndPreservesFirstPersonHeading(bool firstPerson)
        {
            var walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.GetComponent<CharacterController>().center = Vector3.up;
            walker.SetWalking(true, Vector3.up * .04f);
            walker.transform.rotation = Quaternion.Euler(0, 90, 0);
            Physics.SyncTransforms();
            var camera = Quaternion.Euler(60, 90, 0);
            var direction = (Vector3.right + Vector3.back).normalized;
            for (int i = 0; i < 12; i++)
                walker.MoveKeyboard(Vector2.one, camera, .02f, false, firstPerson, false);
            Assert.That(Vector3.Distance(walker.GroundVelocity, direction * walker.walkSpeed), Is.LessThan(.01f));
            Assert.That(Vector3.Dot(walker.transform.forward, firstPerson ? Vector3.right : direction), Is.GreaterThan(.999f));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void KeyboardReversalEasesIntoTurnAndShortensStride(int fps)
        {
            var walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.GetComponent<CharacterController>().center = Vector3.up;
            walker.SetWalking(true, Vector3.up * .04f);
            Physics.SyncTransforms();
            float dt = 1f / fps;
            float previous = 180f;
            for (int frame = 1; frame <= fps; frame++)
            {
                walker.MoveKeyboard(Vector2.down, Quaternion.identity, dt, false, false, false);
                float remaining = Vector3.Angle(walker.transform.forward, Vector3.back);
                Assert.That(remaining, Is.LessThanOrEqualTo(previous + .01f));
                if (frame == 1)
                {
                    Assert.That(previous - remaining, Is.InRange(.01f, walker.playerTurnSpeed * dt * .5f));
                    Assert.That(walker.GroundVelocity.z, Is.InRange(-.25f * walker.walkSpeed, -.01f));
                }
                if (frame == fps / 3) Assert.That(remaining, Is.InRange(70f, 95f));
                if (remaining < .1f)
                {
                    Assert.That(frame * dt, Is.InRange(.54f, .68f));
                    Assert.That(walker.GroundVelocity.z, Is.EqualTo(-walker.walkSpeed).Within(.01f));
                    return;
                }
                previous = remaining;
            }
            Assert.Fail("The player did not complete the turn.");
        }

        [TestCase(60f), TestCase(90f)] public void StickMovesInCameraDirectionRegardlessOfPlayerHeading(float pitch)
        {
            var walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.GetComponent<CharacterController>().center=Vector3.up;
            walker.SetWalking(true,new Vector3(0,.04f,0));
            walker.transform.rotation=Quaternion.Euler(0,180,0);
            Physics.SyncTransforms();
            walker.MoveWithStick(Vector2.up,Quaternion.Euler(pitch,90,0),.2f);
            Assert.That(walker.transform.position.x,Is.GreaterThan(.5f));
            Assert.That(Mathf.Abs(walker.transform.position.z),Is.LessThan(.02f));
            Assert.That(Vector3.Angle(walker.transform.forward, Vector3.right), Is.InRange(20f, 30f));
            walker.MoveWithStick(Vector2.up, Quaternion.Euler(pitch,90,0), .2f);
            Assert.That(Vector3.Dot(walker.transform.forward,Vector3.right),Is.GreaterThan(.99f));
            var before=walker.transform.position;
            walker.MoveWithStick(Vector2.right*.5f,Quaternion.Euler(pitch,90,0),.2f);
            Assert.That(before.z-walker.transform.position.z,Is.InRange(.30f,.35f));
            before=walker.transform.position;
            var rotation=walker.transform.rotation;
            walker.MoveWithStick(Vector2.zero,Quaternion.identity,.2f);
            Assert.That(before.z-walker.transform.position.z,Is.InRange(.10f,.30f));
            Assert.That(walker.transform.position.x,Is.EqualTo(before.x).Within(.01f));
            Assert.That(Quaternion.Angle(rotation,walker.transform.rotation),Is.LessThan(.01f));
        }
        [Test] public void NewInputAndControlLockCancelTheFinishingStep()
        {
            var walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
            walker.controller = walker.GetComponent<CharacterController>();
            walker.controller.center = Vector3.up;
            walker.SetWalking(true, Vector3.up * .04f);
            Physics.SyncTransforms();
            for (int i = 0; i < 20; i++)
                walker.MoveKeyboard(Vector2.up, Quaternion.identity, .02f, false, false, false);
            walker.MoveWithStick(Vector2.zero, Quaternion.identity, .05f);
            Assert.Greater(walker.GroundVelocity.z, 0f);
            walker.MoveKeyboard(Vector2.left, Quaternion.identity, .05f, false, false, false);
            Assert.Less(walker.GroundVelocity.x, 0f);
            Assert.AreEqual(0f, walker.GroundVelocity.z, .001f);
            walker.SetControlsLocked(true);
            walker.SetControlsLocked(false);
            walker.MoveWithStick(Vector2.zero, Quaternion.identity, .05f);
            Assert.AreEqual(Vector3.zero, walker.GroundVelocity);
        }

        [Test] public void DistrictHasHomesTreesAndRouteAcrossStreets()
        {
            DrivingSceneBuilder.Build();
            Assert.That(GameObject.Find("Ground").GetComponent<Renderer>().bounds.size.x,Is.GreaterThanOrEqualTo(350));
            Assert.That(GameObject.Find("Khrushchevka courtyard").transform.childCount,Is.GreaterThanOrEqualTo(12));
            Assert.That(Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None).Length,Is.GreaterThan(65));
            var route=Object.FindFirstObjectByType<TrafficPopulation>().seeds[0].waypoints;
            var bounds=new Bounds(route[0],Vector3.zero); foreach(var point in route) bounds.Encapsulate(point);
            Assert.That(bounds.size.x,Is.GreaterThan(175)); Assert.That(bounds.size.z,Is.GreaterThan(175));
            var walker=Object.FindFirstObjectByType<WalkingPlayer>();
            Assert.That(walker.visual.Find("Torso").GetComponent<Renderer>().sharedMaterial.color.maxColorComponent,Is.LessThan(0.1f));
        }
        [Test] public void CameraSmoothlyZoomsInOnExitAndBackOutOnEntry()
        {
            DrivingSceneBuilder.Build();
            var driver=Object.FindFirstObjectByType<VehicleInput>();
            var camera=Object.FindFirstObjectByType<TopDownCamera>();
            // The city now opens on foot. Start this transition with the camera on the car.
            camera.target=driver.vehicle.transform;
            camera.targetBody=driver.vehicle.body;
            typeof(TopDownCamera).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(camera,null);
            var view=camera.GetComponent<Camera>();
            float drivingSize=view.orthographicSize;
            float walkingSize=camera.walkingSize*20f/(camera.heightDistance*Mathf.Sin(60f*Mathf.Deg2Rad));
            Physics.SyncTransforms(); Assert.That(driver.ExitVehicle(),Is.True);
            var step=typeof(TopDownCamera).GetMethod("FollowStep");
            Assert.That(step,Is.Not.Null,"Camera needs a deterministic frame step to verify transitions.");
            step.Invoke(camera,new object[]{0.02f});
            Assert.That(view.orthographicSize,Is.LessThan(drivingSize).And.GreaterThan(walkingSize));
            for(int i=0;i<100;i++) step.Invoke(camera,new object[]{0.02f});
            Assert.That(view.orthographicSize,Is.EqualTo(walkingSize).Within(.15f));
            Assert.That(driver.EnterNearestVehicle(),Is.True);
            for(int i=0;i<100;i++) step.Invoke(camera,new object[]{0.02f});
            Assert.That(view.orthographicSize,Is.EqualTo(drivingSize).Within(.15f));
        }
        [Test] public void FallingWalkerReturnsToLastSafeExitWithoutLosingCamera()
        {
            var walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            var safe=new Vector3(3,0.04f,5); walker.SetWalking(true,safe);
            var camera=new GameObject("Camera").AddComponent<Camera>().gameObject.AddComponent<TopDownCamera>(); camera.target=walker.transform;
            walker.controller.enabled=false; walker.transform.position=new Vector3(100,-30,100); walker.controller.enabled=true;
            walker.Move(Vector2.zero,0.02f);
            Assert.That(Vector3.Distance(walker.transform.position,safe),Is.LessThan(0.1f));
            Assert.That(walker.IsWalking,Is.True); Assert.That(camera.target,Is.SameAs(walker.transform));
        }
        [Test] public void CannotExitAtSpeed()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero); var driver=car.gameObject.AddComponent<VehicleInput>(); driver.vehicle=car;
            driver.walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            car.body.linearVelocity=Vector3.forward*12f;
            Assert.That(driver.ExitVehicle(),Is.False); Assert.That(driver.vehicle,Is.SameAs(car));
        }
        [Test] public void ExitUsesOtherSideWhenDriverDoorIsBlocked()
        {
            var car=DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.65f,0));
            var driver=car.gameObject.AddComponent<VehicleInput>(); driver.vehicle=car;
            driver.walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.position=new Vector3(-1.8f,1,0); wall.transform.localScale=new Vector3(1,2,3);
            Physics.SyncTransforms();
            Assert.That(driver.ExitVehicle(),Is.True);
            Assert.That(driver.walker.transform.position.x,Is.GreaterThan(1f));
        }
        [Test] public void HatchbackPowersFrontWheelsAndTrafficBrakesForObstacle()
        {
            var car=DrivingSceneBuilder.CreateHatchback(new Vector3(0,0.8f,0));
            car.SetInput(1,0,false); Tick.Invoke(car,null);
            Assert.That(car.wheels[0].motorTorque,Is.GreaterThan(0)); Assert.That(car.wheels[2].motorTorque,Is.Zero);
            var traffic=car.gameObject.AddComponent<TrafficDriver>(); traffic.vehicle=car;
            traffic.waypoints=new[]{new Vector3(0,0,20),new Vector3(0,0,40)};
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube); obstacle.transform.position=new Vector3(0,0.7f,3.5f); obstacle.transform.localScale=new Vector3(2,1.4f,1);
            car.body.linearVelocity=Vector3.forward*5f; Physics.SyncTransforms();
            traffic.DriveStep(); Tick.Invoke(car,null);
            Assert.That(car.BrakeAmount,Is.GreaterThan(0.9f)); Assert.That(car.wheels[0].motorTorque,Is.Zero);
        }
        [Test] public void TrafficRouteClearsBuildingsAndTreesInPlayground()
        {
            DrivingSceneBuilder.Build();
            Object.FindFirstObjectByType<TrafficPopulation>().SetCount(4);
            var traffic=Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None);
            var cars=Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            var signals=Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None);
            Physics.SyncTransforms();
            for(int i=0;i<150;i++) { foreach(var car in cars) Tick.Invoke(car,null); Physics.Simulate(0.02f); }
            var peak=new System.Collections.Generic.Dictionary<TrafficDriver,float>();
            foreach(var ai in traffic) peak[ai]=0;
            float fastest=0;
            for(int i=0;i<18000;i++)
            {
                foreach(var signal in signals) signal.Advance(0.02f);
                foreach(var ai in traffic) ai.DriveStep();
                foreach(var car in cars) Tick.Invoke(car,null);
                Physics.Simulate(0.02f);
                foreach(var ai in traffic) { fastest=Mathf.Max(fastest,ai.vehicle.SpeedKph); peak[ai]=Mathf.Max(peak[ai],ai.vehicle.SpeedKph); }
            }
            foreach(var ai in traffic)
            {
                TestContext.WriteLine(ai.name+" peak="+peak[ai]+" km/h, laps="+ai.CompletedLaps);
                Assert.That(ai.CompletedLaps,Is.GreaterThanOrEqualTo(1),ai.name+" must complete an urban loop.");
                Assert.That(peak[ai],Is.InRange(48f,ai.cruisingSpeed+3f),ai.name+" must reach city speed without overspeeding.");
            }
            Assert.That(fastest,Is.InRange(48f,85f));
        }
        [Test] public void TrafficCompletesCalmCircularRouteUsingWheelPhysics()
        {
            var car=DrivingSceneBuilder.CreateHatchback(new Vector3(21,0.8f,0));
            car.transform.rotation=Quaternion.Euler(0,0,0);
            var traffic=car.gameObject.AddComponent<TrafficDriver>(); traffic.vehicle=car;
            traffic.cruisingSpeed=18f;
            traffic.waypoints=new Vector3[24];
            for(int i=0;i<24;i++) { float a=i*Mathf.PI*2/24; traffic.waypoints[i]=new Vector3(Mathf.Cos(a)*21,0,Mathf.Sin(a)*21); }
            Physics.SyncTransforms();
            for(int i=0;i<150;i++) { Tick.Invoke(car,null); Physics.Simulate(0.02f); }
            float fastest=0;
            for(int i=0;i<2100;i++) { traffic.DriveStep(); Tick.Invoke(car,null); Physics.Simulate(0.02f); fastest=Mathf.Max(fastest,car.SpeedKph); }
            Assert.That(traffic.CompletedLaps,Is.GreaterThanOrEqualTo(1));
            Assert.That(fastest,Is.InRange(12f,25f));
            Assert.That(new Vector2(car.body.position.x,car.body.position.z).magnitude,Is.InRange(17f,25f));
        }
    }
}
