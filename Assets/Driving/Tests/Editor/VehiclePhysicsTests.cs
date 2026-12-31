using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;

namespace Driving.Tests
{
    public class VehiclePhysicsTests
    {
        VehicleController car;
        SimulationMode previousMode;
        static readonly MethodInfo Tick = typeof(VehicleController).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

        [SetUp] public void Setup()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0,-0.5f,0);
            ground.transform.localScale = new Vector3(400,1,400);
            car = DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.8f,0));
            car.CaptureSpawnPose();
            Physics.SyncTransforms();
        }
        [TearDown] public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Physics.simulationMode = previousMode;
        }
        void Step(int count)
        {
            for(int i=0;i<count;i++) { Tick.Invoke(car,null); Physics.Simulate(Time.fixedDeltaTime); }
        }
        void Settle() { Step(150); }
        void StepRenderFrames(int fps)
        {
            double accumulated=0; double fixedStep=Time.fixedDeltaTime;
            for(int frame=0;frame<fps*2;frame++)
            {
                accumulated+=1.0/fps;
                while(accumulated+0.000001>=fixedStep) { Step(1); accumulated-=fixedStep; }
            }
        }
        [Test] public void LuxurySedanSettlesAcceleratesAndBrakes()
        {
            Object.DestroyImmediate(car.gameObject);
            car=DrivingSceneBuilder.CreateVehicle(new Vector3(0,0.85f,0),true);
            Physics.SyncTransforms(); Settle();
            Assert.That(car.SpeedKph,Is.LessThan(1f));
            Assert.That(car.body.position.y,Is.InRange(0.25f,1.2f));
            car.SetInput(1,0,false); Step(100);
            float speed=car.SpeedKph; Assert.That(speed,Is.GreaterThan(15f));
            car.SetInput(-1,0,false); Step(30);
            Assert.That(car.SpeedKph,Is.LessThan(speed*0.75f));
        }
        [Test] public void StationaryVehicleSettlesWithoutDrivingAway()
        {
            Settle(); Assert.That(car.SpeedKph,Is.LessThan(1f));
            Assert.That(car.body.position.y,Is.InRange(0.25f,1.2f));
        }
        [TestCase(false), TestCase(true)]
        public void ParkedCarSleepsWithLiveCollidersAndRespondsToForceAndDriver(bool idling)
        {
            car.SetInput(0,0,true);
            car.SetEngineRunning(idling);
            Settle();
            Assert.IsTrue(car.body.IsSleeping());
            Assert.AreEqual(idling, car.EngineRunning);
            Assert.AreEqual(idling ? 900f : 0f, car.EngineRpm);
            Assert.IsFalse(car.body.isKinematic);
            foreach (var wheel in car.wheels) Assert.IsTrue(wheel.enabled);
            float startX = car.body.position.x;
            car.body.AddForce(Vector3.right * 2f, ForceMode.VelocityChange);
            Step(1);
            // The tyres oppose the impulse immediately. Test wake-up and
            // displacement rather than assuming a particular residual slip.
            Assert.IsFalse(car.body.IsSleeping());
            Assert.That(car.body.position.x, Is.GreaterThan(startX + .001f));
            Assert.That(car.body.linearVelocity.x, Is.Positive);
            Settle();
            Assert.IsTrue(car.body.IsSleeping());
            car.SetEngineRunning(true);
            car.SetInput(1,0,false);
            Step(1);
            Assert.IsFalse(car.body.IsSleeping());
            Assert.That(car.wheels[2].motorTorque, Is.GreaterThan(0));
        }
        [Test] public void FrontImpactBrieflyRaisesTheRearWithoutGroundRebound()
        {
            Settle();
            var front=car.transform.TransformPoint(0f,0f,2f);
            var rear=car.transform.TransformPoint(0f,0f,-2f);
            float initialPitch=rear.y-front.y;
            car.ReactToImpact(12f,front,-car.transform.forward);
            float raised=0f;
            for(int i=0;i<35;i++)
            {
                Step(1);
                raised=Mathf.Max(raised,car.transform.TransformPoint(0f,0f,-2f).y-
                    car.transform.TransformPoint(0f,0f,2f).y-initialPitch);
            }
            TestContext.WriteLine($"Rear lift after frontal impact: {raised:F2} m");
            Assert.That(raised,Is.InRange(.25f,.6f));
        }
        [Test] public void ThrottleAcceleratesAndOppositePedalBrakes()
        {
            Settle(); car.SetInput(1,0,false); Step(100);
            float speed = car.SpeedKph; Assert.That(speed,Is.GreaterThan(12f));
            Assert.That(car.body.position.z,Is.GreaterThan(3f));
            car.SetInput(-1,0,false); Step(30);
            Assert.That(car.SpeedKph,Is.LessThan(speed * 0.75f));
        }
        [Test] public void ReversingBelowStopThresholdNeverReappliesPreviousForwardTorque()
        {
            Settle(); car.SetInput(1,0,false); Step(20);
            car.body.linearVelocity=car.transform.forward*0.4f;
            car.SetInput(-1,0,false); Tick.Invoke(car,null);
            Assert.That(car.wheels[2].motorTorque,Is.LessThanOrEqualTo(0f));
            Assert.That(car.wheels[3].motorTorque,Is.LessThanOrEqualTo(0f));
        }
        [Test] public void AutomaticUpshiftDropsRevsAndChangesDeliveredWheelTorque()
        {
            Settle();
            car.SetInput(1, 0, false);
            float firstTorque = 0f, firstRpm = 0f;
            for (int i = 0; i < 600 && car.Gear == 1; i++)
            {
                firstTorque = car.wheels[2].motorTorque;
                firstRpm = car.EngineRpm;
                Step(1);
            }
            Assert.That(car.Gear, Is.EqualTo(2));
            Assert.That(car.wheels[2].motorTorque, Is.Zero.Within(.01f));
            Step(15);
            Assert.That(car.EngineRpm, Is.LessThan(firstRpm));
            Assert.That(car.wheels[2].motorTorque, Is.InRange(1f, firstTorque * .85f));
        }

        [Test] public void ReverseAndEngineStopReportActualTransmissionState()
        {
            Settle();
            car.SetInput(-1, 0, false);
            Step(15);
            Assert.That(car.Gear, Is.EqualTo(-1));
            Assert.That(car.wheels[2].motorTorque, Is.LessThan(0));
            car.SetEngineRunning(false);
            Step(1);
            Assert.That(car.Gear, Is.Zero);
            Assert.That(car.EngineRpm, Is.Zero);
            Assert.That(car.wheels[2].motorTorque, Is.Zero);
        }

        [Test] public void BrakeSignalsDistinguishBrakingFromReverseAcceleration()
        {
            car.body.linearVelocity=Vector3.forward*10f;
            car.SetInput(-1,0,false); Tick.Invoke(car,null);
            Assert.That(car.BrakeAmount,Is.EqualTo(1f));
            car.body.linearVelocity=Vector3.zero;
            car.SetInput(-1,0,false); Tick.Invoke(car,null);
            Assert.That(car.BrakeAmount,Is.Zero);
            car.ResetVehicle(); Assert.That(car.EngineLoad,Is.Zero);
        }
        [Test] public void SteeringChangesHeadingWhileMoving()
        {
            Settle(); car.SetInput(1,0,false); Step(100);
            var before=car.body.rotation; car.SetInput(0.5f,0.5f,false); Step(60);
            Assert.That(Quaternion.Angle(before,car.body.rotation),Is.GreaterThan(12f));
        }
        [TestCase(false)]
        [TestCase(true)]
        public void PatrolKeepsAccelerationAfterReactivationOrWheelRepair(bool repair)
        {
            Object.DestroyImmediate(car.gameObject);
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/UAZ31512/UAZ31512Parked.prefab");
            car = Object.Instantiate(prefab, Vector3.up * .15f, Quaternion.identity).GetComponent<VehicleController>();
            car.SetEngineRunning(true);
            car.CaptureSpawnPose();
            Physics.SyncTransforms();

            float Launch()
            {
                car.SetInput(0, 0, false);
                Settle();
                car.SetInput(1, 0, false);
                Step(250);
                return car.SpeedKph;
            }

            float baseline = Launch();
            Assert.Greater(baseline, 35f);
            if (repair)
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 1f;
                damage.ApplyImpact(car.GetComponent<VehicleVisuals>().visuals[0].position, Vector3.back, 30f);
                Assert.IsFalse(car.wheels[0].enabled);
                Step(5);
                car.ResetVehicle();
                Assert.IsTrue(car.wheels[0].enabled);
            }
            else
            {
                car.ResetVehicle();
                car.gameObject.SetActive(false);
                Physics.Simulate(Time.fixedDeltaTime);
                car.gameObject.SetActive(true);
                // Edit mode does not dispatch MonoBehaviour lifecycle callbacks.
                typeof(VehicleController).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(car, null);
            }
            Physics.SyncTransforms();
            try
            {
                float speed = Launch();
                TestContext.WriteLine($"UAZ at 5 s: baseline {baseline:F2}, after {(repair ? "repair" : "reactivation")} {speed:F2} km/h");
                Assert.That(speed, Is.EqualTo(baseline).Within(1f));
            }
            finally
            {
                if (!repair)
                    typeof(VehicleController).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(car, null);
            }
        }

        [Test] public void ResetAtSpeedStartsInFirstWithStationaryWheels()
        {
            Settle();
            car.SetInput(1, 0, false);
            Step(250);
            Assert.Greater(car.Gear, 1);
            car.ResetVehicle();
            car.SetInput(1, 0, false);
            Tick.Invoke(car, null);
            Assert.That(car.DrivenWheelSpeedKph, Is.Zero.Within(.01f));
            Assert.AreEqual(1, car.Gear);
            Assert.Positive(car.wheels[2].motorTorque);
        }

        [Test] public void ResetRestoresPoseAndClearsMotionAndPendingInput()
        {
            car.body.position = new Vector3(15,3,20);
            car.body.rotation = Quaternion.Euler(0,90,160);
            car.body.linearVelocity = new Vector3(4,5,6);
            car.body.angularVelocity = Vector3.one;
            car.SetInput(1,1,true); car.ResetVehicle();
            Assert.That(Vector3.Distance(car.body.position,new Vector3(0,0.8f,0)),Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(car.body.rotation,Quaternion.identity),Is.LessThan(0.001f));
            Assert.That(car.body.linearVelocity.sqrMagnitude,Is.LessThan(0.001f));
            Assert.That(car.body.angularVelocity.sqrMagnitude,Is.LessThan(0.001f));
            Tick.Invoke(car,null);
            foreach(var wheel in car.wheels) Assert.That(wheel.motorTorque,Is.Zero);
        }
        [Test] public void AirborneVehicleFallsWithoutSpuriousLateralAcceleration()
        {
            car.body.position=new Vector3(0,20,0); Physics.SyncTransforms();
            car.SetInput(1,1,true); Step(30);
            Assert.That(car.body.position.y,Is.LessThan(19f));
            Assert.That(Mathf.Abs(car.body.position.x),Is.LessThan(0.05f));
            Assert.That(float.IsNaN(car.SpeedKph),Is.False);
        }
        [Test] public void IdenticalFixedStepsAgreeAcrossRenderFrameGrouping()
        {
            Settle(); car.SetInput(1,0,false);
            StepRenderFrames(30);
            float speed30=car.SpeedKph;
            car.ResetVehicle(); Physics.SyncTransforms(); Settle(); car.SetInput(1,0,false);
            StepRenderFrames(120);
            Assert.That(car.SpeedKph,Is.EqualTo(speed30).Within(Mathf.Max(1f,speed30*0.05f)));
        }
    }
}
