using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public class EngineConditionTests
    {
        VehicleController car;
        VehicleDamage damage;
        VehicleEffects effects;
        ParticleSystem plume;
        static readonly MethodInfo Tick = typeof(VehicleController).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Legacy.prefab");
            effects = Object.Instantiate(prefab).GetComponent<VehicleEffects>();
            car = effects.vehicle;
            car.CaptureSpawnPose();
            if (!car.TryGetComponent(out damage)) damage = car.gameObject.AddComponent<VehicleDamage>();
            typeof(VehicleEffects).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(effects, null);
            car.SetEngineRunning(true);
            plume = effects.exhaust.GetComponentsInChildren<ParticleSystem>()[1];
        }

        [TearDown]
        public void CleanUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Color Sample(float dt = .02f)
        {
            effects.UpdateEffects(dt);
            return plume.main.startColor.color;
        }

        [Test]
        public void ExhaustChangesWithDamageAndLoadAndReturnsToNormalAfterRepair()
        {
            Assert.That(effects.exhaust.main.startSpeed.constantMax, Is.InRange(.6f, .8f));
            Assert.That(plume.main.startSpeed.constantMax, Is.InRange(.4f, .6f));
            Color healthy = Sample();
            Assert.That(healthy.r, Is.EqualTo(1f));
            damage.UpdateEngineDamage(.05f);
            Color worn = Sample();
            Assert.That(worn.b, Is.GreaterThan(worn.r + .2f));
            car.SetInput(1, 0, false);
            for (int i = 0; i < 20; i++) Tick.Invoke(car, null);
            Assert.That(Sample().maxColorComponent, Is.LessThan(.1f));
            Assert.That(Sample(1f).b, Is.EqualTo(worn.b));
            damage.UpdateEngineDamage(.1f);
            Assert.That(Sample().maxColorComponent, Is.LessThan(.1f));
            car.SetInput(0, 0, false);
            for (int i = 0; i < 20; i++) Tick.Invoke(car, null);
            Assert.That(Sample().r, Is.GreaterThan(.2f));
            damage.UpdateEngineDamage(.16f);
            Assert.That(Sample().r, Is.EqualTo(1f));
            Assert.That(plume.emission.rateOverTime.constant, Is.GreaterThan(12f));
            damage.Restore();
            Assert.That(Sample(), Is.EqualTo(healthy));
        }

        [Test]
        public void CriticalEnginePulsesLosesTorqueAndStallsUntilRepaired()
        {
            car.SetInput(1, 0, false);
            for (int i = 0; i < 20; i++) Tick.Invoke(car, null);
            float torque = car.wheels[2].motorTorque;
            Assert.That(torque, Is.Positive);
            damage.UpdateEngineDamage(.31f);
            damage.UpdateEngineDamage(.2f);
            float low = 1f, high = 0f;
            for (int i = 0; i < Mathf.CeilToInt(1f / Time.fixedDeltaTime); i++)
            {
                Tick.Invoke(car, null);
                Sample();
                low = Mathf.Min(low, car.Combustion);
                high = Mathf.Max(high, car.Combustion);
                Assert.That(car.wheels[2].motorTorque, Is.LessThan(torque * .5f));
                Assert.That(effects.exhaust.emission.rateOverTime.constant, Is.EqualTo(21f * car.Combustion).Within(.01f));
            }
            Assert.That(low, Is.LessThan(.1f));
            Assert.That(high, Is.GreaterThan(.9f));
            for (int i = 0; i < Mathf.CeilToInt(2.1f / Time.fixedDeltaTime); i++) Tick.Invoke(car, null);
            Sample();
            Assert.That(car.EngineRunning, Is.False);
            Assert.That(plume.emission.rateOverTime.constant, Is.Zero);
            car.SetEngineRunning(true);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.Critical));
            for (int i = 0; i < Mathf.FloorToInt(2.9f / Time.fixedDeltaTime); i++) Tick.Invoke(car, null);
            Assert.That(car.EngineRunning, Is.True);
            for (int i = 0; i < Mathf.CeilToInt(.2f / Time.fixedDeltaTime); i++) Tick.Invoke(car, null);
            Assert.That(car.EngineRunning, Is.False);
            car.ResetVehicle();
            car.SetEngineRunning(true);
            for (int i = 0; i < Mathf.CeilToInt(3.1f / Time.fixedDeltaTime); i++) Tick.Invoke(car, null);
            Assert.That(car.EngineRunning, Is.True);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.None));
            Assert.That(car.Combustion, Is.EqualTo(1f));
        }

        [Test]
        public void TrafficWearCannotCauseAStallOrOverrideCrashDamage()
        {
            car.AssignTrafficWear(.6f);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.None));
            car.AssignTrafficWear(.15f);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.Worn));
            car.ResetVehicle();
            car.AssignTrafficWear(.02f);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.RichMixture));
            damage.UpdateEngineDamage(.05f);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.RichMixture));
            damage.UpdateEngineDamage(.5f);
            car.AssignTrafficWear(.01f);
            Assert.That(car.Fault, Is.EqualTo(EngineFault.Critical));
        }
    }
}
