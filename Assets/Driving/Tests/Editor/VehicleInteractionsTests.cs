using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Driving.Tests
{
    public class VehicleInteractionsTests
    {
        GameObject root; Component interactions; VehicleController car;
        [SetUp] public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            root=new GameObject("Interaction car"); car=root.AddComponent<VehicleController>(); car.body=root.GetComponent<Rigidbody>(); car.body.useGravity=false;
        }
        [TearDown] public void Cleanup()=>EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        void AddInteractions()
        {
            var type=typeof(VehicleController).Assembly.GetType("Driving.VehicleInteractions");
            Assert.That(type,Is.Not.Null,"Missing vehicle opening/light controls");
            interactions=root.AddComponent(type);
            var panels=new Transform[6];
            for(int i=0;i<6;i++) { panels[i]=new GameObject("Panel "+i).transform; panels[i].SetParent(root.transform); }
            type.GetField("panels").SetValue(interactions,panels);
        }
        object Call(string method,params object[] args)
        {
            var m=interactions.GetType().GetMethod(method); Assert.That(m,Is.Not.Null,"Missing "+method); return m.Invoke(interactions,args);
        }
        [Test] public void ReusedLightingRespondsToReverseAndRepairs()
        {
            var effects = root.AddComponent<VehicleEffects>();
            effects.vehicle = car;
            var lens = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
            var light = new GameObject("Reverse lamp").AddComponent<Light>();
            effects.reverseLenses = new[] { lens };
            effects.reverseLights = new[] { light };
            var tick = typeof(VehicleEffects).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
            void Step() => tick.Invoke(effects, null);
            Step();
            Step();
            Assert.Zero(light.intensity);
            car.body.linearVelocity = Vector3.back;
            Step();
            Assert.AreEqual(.35f, light.intensity);
            lens.enabled = light.enabled = false;
            Step();
            Assert.IsFalse(lens.HasPropertyBlock());
            Assert.Zero(light.intensity);
            lens.enabled = light.enabled = true;
            Step();
            Assert.IsTrue(lens.HasPropertyBlock());
            Assert.AreEqual(.35f, light.intensity);
            lens.SetPropertyBlock(null);
            Step();
            Assert.IsTrue(lens.HasPropertyBlock());
            car.body.linearVelocity = Vector3.zero;
            Step();
            Assert.Zero(light.intensity);
        }

        [Test] public void DoorsAndLidsAnimateAndCloseExactly()
        {
            AddInteractions(); var panels=(Transform[])interactions.GetType().GetField("panels").GetValue(interactions);
            Call("SetPanelOpen",0,true); Call("SetPanelOpen",4,true); Call("SetPanelOpen",5,true);
            Call("Advance",.15f);
            Assert.That(Quaternion.Angle(Quaternion.identity,panels[0].localRotation),Is.InRange(1f,57f));
            Call("Advance",1f);
            Assert.That((panels[0].rotation*Vector3.back).x,Is.LessThan(-.5f),"Left door opens outward");
            Assert.That((panels[4].rotation*Vector3.back).y,Is.GreaterThan(.5f),"Hood opens up");
            Assert.That((panels[5].rotation*Vector3.back).y,Is.GreaterThan(.5f),"Trunk opens up");
            Call("CloseAll"); Call("Advance",1f);
            foreach(var panel in panels) Assert.That(Quaternion.Angle(Quaternion.identity,panel.localRotation),Is.LessThan(.001f));
        }
        [Test] public void MissingSwingStateAfterReloadPreservesClosedDoorPose()
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            controls.SetPanelOpen(0, true);
            controls.Advance(.18f);
            typeof(VehicleInteractions).GetField("swingingDoors", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(controls, null);
            controls.Advance(.02f);
            controls.SetPanelOpen(0, false);
            controls.Advance(.5f);
            Assert.That(Quaternion.Angle(controls.panels[0].localRotation, Quaternion.identity), Is.LessThan(.01f));
        }
        [Test] public void IdleCarDoesNotDirtyPanelAndWindowTransforms()
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            var window = new GameObject("Window").transform;
            window.SetParent(controls.panels[0]);
            controls.windows = new[] { window };
            controls.Advance(.02f);
            foreach (var panel in controls.panels) panel.hasChanged = false;
            window.hasChanged = false;
            controls.Advance(.02f);
            foreach (var panel in controls.panels) Assert.IsFalse(panel.hasChanged);
            Assert.IsFalse(window.hasChanged);
            controls.SetPanelOpen(0, true);
            controls.Advance(.02f);
            Assert.IsTrue(controls.panels[0].hasChanged);
        }
        [Test]
        public void ClearDayTurnsOffLitCarsAndAllowsManualHeadlightsUntilDusk()
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            world.hour = 12;
            controls.SetParkedHeadlights(true);
            Assert.IsTrue(controls.ResolveHeadlights(world.VehicleLightsOn));
            world.SetClearWeather(true);
            Assert.IsFalse(controls.ResolveHeadlights(world.VehicleLightsOn));
            controls.StartEngineWithHeadlights();
            Assert.IsFalse(controls.ResolveHeadlights(world.VehicleLightsOn));
            controls.CycleHeadlights();
            world.ApplyLighting();
            Assert.IsTrue(controls.ResolveHeadlights(world.VehicleLightsOn));
            world.hour = 0;
            world.ApplyLighting();
            Assert.IsTrue(controls.ResolveHeadlights(world.VehicleLightsOn));
            world.hour = 12;
            world.ApplyLighting();
            Assert.IsFalse(controls.ResolveHeadlights(world.VehicleLightsOn));
            world.SetClearWeather(false);
            Assert.IsTrue(controls.ResolveHeadlights(world.VehicleLightsOn));
        }

        [Test]
        public void ParkedHeadlightsCanRunWithoutIgnitionUntilDriverTakesOver()
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            controls.useZhiguliDrivingPose = true;
            car.SetEngineRunning(false);
            controls.SetParkedHeadlights(true);
            Assert.IsTrue(controls.ResolveHeadlights(false));
            Assert.IsFalse(car.EngineRunning);
            car.EquipmentDisabled = true;
            Assert.IsFalse(controls.ResolveHeadlights(true));
            car.EquipmentDisabled = false;
            controls.CycleHeadlights();
            Assert.IsFalse(controls.ResolveHeadlights(true));
            controls.SetParkedHeadlights(true);
            controls.StartEngineWithHeadlights();
            car.SetEngineRunning(false);
            Assert.IsFalse(controls.ResolveHeadlights(true));
        }

        [Test] public void HeadlightsOfferAutoOnOffAndHazardsBlinkWithEngineOff()
        {
            AddInteractions();
            Assert.That(Call("ResolveHeadlights",false),Is.False); Assert.That(Call("ResolveHeadlights",true),Is.True);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",false),Is.True);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",true),Is.False);
            Call("CycleHeadlights"); Assert.That(Call("ResolveHeadlights",true),Is.True);
            Call("SetHazards",true); Call("Advance",.1f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.True);
            Call("Advance",.5f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.False);
            Call("Advance",.5f); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.True);
            Call("SetHazards",false); Assert.That(interactions.GetType().GetProperty("HazardLit").GetValue(interactions),Is.False);
        }
        [Test] public void W140WingRepeatersOnlyFlashWithHazards()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab);
            var controls = instance.GetComponent<VehicleInteractions>();
            var effects = instance.GetComponent<VehicleEffects>();
            var markers = Array.FindAll(instance.GetComponentsInChildren<Renderer>(),
                r => r.name.StartsWith("SideMarker_"));
            Assert.That(markers.Length, Is.EqualTo(2));
            effects.nightAmount = 1f;
            var block = new MaterialPropertyBlock();
            void Check(float seconds, bool lit)
            {
                controls.Advance(seconds);
                effects.UpdateEffects(seconds);
                foreach (var marker in markers)
                {
                    marker.GetPropertyBlock(block, 0);
                    if (block.isEmpty) marker.GetPropertyBlock(block);
                    Assert.That(block.GetColor("_EmissionColor").maxColorComponent > 0f,
                        Is.EqualTo(lit), marker.name);
                }
            }
            Check(.1f, false);
            controls.CycleHeadlights();
            Assert.That(controls.ResolveHeadlights(false), Is.True);
            Check(.1f, false);
            controls.SetHazards(true);
            Check(.1f, true);
            Check(.5f, false);
            Check(.5f, true);
            controls.SetHazards(false);
            Check(.1f, false);
        }

        [TestCase("VAZ2107/VAZ2107 Legacy")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
        [TestCase("VAZ2107/VAZ2107 Parked")]
        public void MovingDilutesExhaustWithoutBuildingASolidTrail(string model)
        {
            var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/"+model+".prefab");
            var effects=UnityEngine.Object.Instantiate(prefab).GetComponent<VehicleEffects>();
            var vehicle=effects.vehicle;
            typeof(VehicleEffects).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(effects,null);
            vehicle.SetEngineRunning(true);
            var layers=effects.exhaust.GetComponentsInChildren<ParticleSystem>();
            Assert.That(layers.Length,Is.EqualTo(2));
            var plume=layers[1];
            var main=effects.exhaust.main;
            Assert.That(main.simulationSpace,Is.EqualTo(ParticleSystemSimulationSpace.Local));
            Assert.That(main.startSpeed.constantMax,Is.InRange(.1f,.22f));
            Assert.That(plume.main.startSpeed.constantMax,Is.InRange(.15f,.28f));
            Assert.That(plume.main.simulationSpace,Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(plume.inheritVelocity.enabled,Is.True);
            Assert.That(plume.inheritVelocity.mode,Is.EqualTo(ParticleSystemInheritVelocityMode.Initial));
            Assert.That(plume.GetComponent<Renderer>().sharedMaterial.shader.name,Is.EqualTo("Driving/Exhaust Vapour"));
            float Rate(float speed)
            {
                vehicle.body.linearVelocity=vehicle.transform.forward*speed;
                effects.UpdateEffects(.02f);
                return effects.exhaust.emission.rateOverTime.constant;
            }
            Assert.That(Rate(.05f),Is.EqualTo(30f));
            Assert.That(plume.emission.rateOverTime.constant,Is.EqualTo(27f));
            Assert.That(plume.emission.rateOverDistance.constant,Is.Zero);
            Assert.That(Rate(2f),Is.EqualTo(30f));
            Assert.That(plume.emission.rateOverDistance.constant,Is.Positive);
            vehicle.SetInput(1f,0f,false);
            var tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
            for(int i=0;i<20;i++) tick.Invoke(vehicle,null);
            Assert.That(Rate(0),Is.EqualTo(63f));
            Assert.That(Rate(5),Is.EqualTo(63f));
            Assert.That(Rate(-5),Is.EqualTo(63f));
            Assert.That(plume.emission.rateOverDistance.constant,Is.Positive);
            float accelerating=plume.emission.rateOverTime.constant;
            Assert.That(accelerating,Is.GreaterThan(39f));
            effects.UpdateEffects(1f);
            Assert.That(plume.emission.rateOverTime.constant,Is.EqualTo(39f));
            Assert.That(Rate(25),Is.EqualTo(63f));
            Assert.That(plume.main.startSize.constantMax,Is.InRange(.85f,1.2f));
            // At 90 km/h the cloud should stay close at first, then disperse
            // within a short puff even for the slowest inherited speed.
            float lifetime=plume.main.startLifetime.constantMax;
            float inherited=plume.inheritVelocity.curve.constantMin;
            var drag=plume.velocityOverLifetime.speedModifier;
            Assert.That(inherited*drag.Evaluate(.1f),Is.GreaterThan(.85f));
            Assert.That(drag.Evaluate(1f),Is.LessThan(.65f));
            float distance=0f;
            for(int i=0;i<20;i++)
                distance+=(25f*(1f-inherited*drag.Evaluate((i+.5f)/20f))+plume.main.startSpeed.constantMax)*lifetime/20f;
            Assert.That(distance,Is.InRange(.6f,1.6f));
            Assert.That(plume.main.startColor.color.a,Is.LessThan(.5f));
            float perMetre=plume.emission.rateOverDistance.constant;
            Assert.That(25f*perMetre,Is.EqualTo(30f).Within(.01f),"Distance emission should stay capped at highway speed");
            float peakCount=(25f*perMetre+accelerating)*plume.main.startLifetime.constantMax;
            Assert.That(plume.main.maxParticles,Is.GreaterThan(peakCount));
            Assert.That(main.maxParticles,Is.GreaterThanOrEqualTo(Mathf.CeilToInt(63f*main.startLifetime.constantMax)));
            vehicle.SetEngineRunning(false);
            Assert.That(Rate(5),Is.Zero);
            Assert.That(plume.emission.rateOverTime.constant,Is.Zero);
            Assert.That(plume.emission.rateOverDistance.constant,Is.Zero);
            plume.Emit(4);
            Assert.That(plume.particleCount,Is.Positive);
            effects.ClearExhaust();
            Assert.That(plume.particleCount,Is.Zero);
        }

        [Test] public void EngineOffStopsTorqueAndSmokeButPreservesBraking()
        {
            var engine=typeof(VehicleController).GetMethod("SetEngineRunning"); Assert.That(engine,Is.Not.Null,"Missing engine switch");
            car.wheels=new WheelCollider[4];
            for(int i=0;i<4;i++) { var w=new GameObject("wheel").AddComponent<WheelCollider>(); w.transform.SetParent(root.transform); car.wheels[i]=w; }
            var effect=root.AddComponent<VehicleEffects>(); effect.vehicle=car;
            effect.exhaust=new GameObject("Exhaust").AddComponent<ParticleSystem>(); effect.exhaust.transform.SetParent(root.transform);
            var tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
            car.SetInput(1,0,false); tick.Invoke(car,null); Assert.That(car.wheels[2].motorTorque,Is.GreaterThan(0));
            engine.Invoke(car,new object[]{false}); tick.Invoke(car,null); effect.UpdateEffects(.1f);
            Assert.That(car.wheels[2].motorTorque,Is.Zero); Assert.That(effect.exhaust.emission.rateOverTime.constant,Is.Zero);
            car.body.linearVelocity=Vector3.forward*5; car.SetInput(-1,0,false); tick.Invoke(car,null);
            Assert.That(car.BrakeAmount,Is.GreaterThan(.9f)); Assert.That(car.wheels[0].brakeTorque,Is.GreaterThan(0));
            engine.Invoke(car,new object[]{true}); car.body.linearVelocity=Vector3.zero; car.SetInput(1,0,false); tick.Invoke(car,null); effect.UpdateEffects(.1f);
            Assert.That(car.wheels[2].motorTorque,Is.GreaterThan(0)); Assert.That(effect.exhaust.emission.rateOverTime.constant,Is.GreaterThan(0));
        }
        [Test] public void HeroBreathStaysAtTheFaceAndStopsInTheCabin()
        {
            const string folder="Assets/Driving/Models/TripoHero/";
            var walker=new GameObject("Hero").AddComponent<WalkingPlayer>();
            var model=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder+"Hero.fbx");
            walker.visual=UnityEngine.Object.Instantiate(model,walker.transform).transform;
            walker.visual.localScale=Vector3.one*1.8f;
            walker.animator=walker.visual.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController=UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder+"Hero.controller");
            var head=walker.animator.GetBoneTransform(HumanBodyBones.Head);
            var rest=head.rotation;
            head.Rotate(30,45,0,Space.World);
            typeof(WalkingPlayer).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(walker,null);
            head.rotation=rest;
            var mouth=head.GetComponentInChildren<ParticleSystem>().transform;
            var offset=mouth.position-head.position;
            Assert.That(offset.z,Is.InRange(.12f,.16f));
            Assert.That(Mathf.Abs(offset.y),Is.LessThan(.03f));
            walker.SitIn(car,null);
            Assert.That(mouth.gameObject.activeInHierarchy,Is.False);
            walker.SetWalking(true,Vector3.right*3);
            Assert.That(mouth.gameObject.activeInHierarchy,Is.True);
        }

        [Test] public void EntryAndExitWaitForDoorBeforeTransferringPlayer()
        {
            AddInteractions();
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.position=Vector3.down*.5f; floor.transform.localScale=new Vector3(40,1,40);
            var driver=new GameObject("Driver").AddComponent<VehicleInput>(); driver.vehicle=car; driver.vehicles=new[]{car};
            driver.walker=new GameObject("Hero").AddComponent<WalkingPlayer>(); driver.walker.SetWalking(false,Vector3.zero);
            Physics.SyncTransforms();
            var exit=typeof(VehicleInput).GetMethod("BeginExitVehicle"); var enter=typeof(VehicleInput).GetMethod("BeginEnterNearestVehicle");
            var step=typeof(VehicleInput).GetMethod("AdvanceDoorTransition");
            Assert.That(exit,Is.Not.Null); Assert.That(enter,Is.Not.Null); Assert.That(step,Is.Not.Null);
            Assert.That(exit.Invoke(driver,null),Is.True); Assert.That(driver.vehicle,Is.SameAs(car));
            Assert.That(exit.Invoke(driver,null),Is.False,"Ignore repeated E while opening");
            Call("Advance",.2f); step.Invoke(driver,new object[]{.2f}); Assert.That(driver.vehicle,Is.SameAs(car));
            Call("Advance",.25f); step.Invoke(driver,new object[]{.25f}); Assert.That(driver.vehicle,Is.Null); Assert.That(driver.walker.IsWalking,Is.True);
            step.Invoke(driver,new object[]{.3f}); Call("Advance",.4f); step.Invoke(driver,new object[]{.4f});
            Assert.That(enter.Invoke(driver,null),Is.True); Assert.That(driver.vehicle,Is.Null);
            Call("Advance",.45f); step.Invoke(driver,new object[]{.45f}); Assert.That(driver.vehicle,Is.SameAs(car)); Assert.That(driver.walker.IsWalking,Is.False);
            step.Invoke(driver,new object[]{.3f}); Call("Advance",.4f); step.Invoke(driver,new object[]{.4f});
            Assert.That(Call("IsPanelOpen",0),Is.False);
        }
        [TestCase(0, -2f, false)]
        [TestCase(1, -18f, false)]
        [TestCase(2, 2f, false)]
        [TestCase(3, 18f, true)]
        [TestCase(0, 36f, true, true)]
        [TestCase(1, 36f, false, true, true)]
        public void PassingVehicleActsOnOpenDoor(int index, float passSpeed, bool tearsOff, bool approaching = false, bool misses = false)
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            var door = controls.panels[index];
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(leaf.GetComponent<Collider>());
            leaf.transform.SetParent(door, false);
            leaf.transform.localPosition = Vector3.back * .45f;
            leaf.transform.localScale = new Vector3(.08f, .8f, .9f);
            controls.SetPanelProgress(index, 1f);
            controls.ReleasePanel(index);
            float before = Quaternion.Angle(Quaternion.identity, door.localRotation);

            var passing = new GameObject("Passing vehicle").AddComponent<VehicleController>();
            passing.body = passing.GetComponent<Rigidbody>();
            passing.body.useGravity = false;
            passing.gameObject.AddComponent<BoxCollider>().size = Vector3.one * .25f;
            passing.transform.position = door.TransformPoint(Vector3.back * .65f);
            if (approaching) passing.transform.position -= Vector3.forward * .55f;
            if (misses) passing.transform.position += Vector3.up * .85f;
            passing.body.linearVelocity = Vector3.forward * passSpeed;
            Physics.SyncTransforms();
            controls.StepDoorPhysics(.02f);

            Assert.That(door.gameObject.activeSelf, Is.EqualTo(!tearsOff));
            if (misses)
            {
                Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation), Is.EqualTo(before).Within(.01f));
                return;
            }
            if (tearsOff)
            {
                Assert.That(controls.IsDoorDetached(index), Is.True);
                var loose = GameObject.Find(door.name + "(Clone)");
                Assert.That(loose.transform.parent, Is.Null);
                Assert.That(loose.GetComponent<Rigidbody>().useGravity, Is.True);
                Assert.That(loose.GetComponent<BoxCollider>().isTrigger, Is.False);
                passing.gameObject.SetActive(false);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.position = Vector3.down * 1.5f;
                ground.transform.localScale = new Vector3(100, 1, 100);
                Physics.SyncTransforms();
                var previousMode = Physics.simulationMode;
                try
                {
                    Physics.simulationMode = SimulationMode.Script;
                    for (int step = 0; step < 250; step++) Physics.Simulate(.02f);
                    Assert.That(loose.GetComponent<BoxCollider>().bounds.min.y, Is.EqualTo(-1f).Within(.04f));
                    Assert.That(loose.GetComponent<Rigidbody>().linearVelocity.magnitude, Is.LessThan(.1f));
                }
                finally { Physics.simulationMode = previousMode; }
                controls.RestoreDetachedDoors();
                Assert.That(controls.IsDoorDetached(index), Is.False);
                Assert.That(door.gameObject.activeSelf, Is.True);
                Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation), Is.LessThan(.01f));
            }
            else
            {
                float after = Quaternion.Angle(Quaternion.identity, door.localRotation);
                Assert.That((after-before)*Mathf.Sign(passSpeed), Is.GreaterThan(.1f));
                if (passSpeed < -10f)
                {
                    passing.gameObject.SetActive(false);
                    for (int step = 0; step < 100; step++) controls.StepDoorPhysics(.02f);
                    Assert.That(controls.IsPanelOpen(index), Is.False);
                    Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation), Is.LessThan(.01f));
                }
            }
        }

        Transform OpenSwingingDoor(int index, float progress, float roll = 0f)
        {
            AddInteractions();
            root.transform.rotation = Quaternion.Euler(0, 0, roll);
            var controls = (VehicleInteractions)interactions;
            var door = controls.panels[index];
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(leaf.GetComponent<Collider>());
            leaf.transform.SetParent(door, false);
            leaf.transform.localScale = new Vector3(.08f,.8f,.9f);
            leaf.transform.localPosition = Vector3.back * .45f;
            controls.SetPanelProgress(index, progress);
            controls.ReleasePanel(index);
            controls.StartSwing(index);
            return door;
        }

        [TestCase(0, 1f)]
        [TestCase(1, 1f)]
        [TestCase(2, .5f)]
        [TestCase(3, .5f)]
        public void ParkedDoorHoldsWithRightWheelsOnCurb(int index, float progress)
        {
            var door = OpenSwingingDoor(index, progress, 7f);
            var before = door.localRotation;
            Physics.SyncTransforms();
            for (int i = 0; i < 250; i++) ((VehicleInteractions)interactions).StepDoorPhysics(.02f);
            Assert.That(Quaternion.Angle(before, door.localRotation), Is.LessThan(.05f));
        }

        [Test] public void UphillDoorStillSwingsShutOnSteepSlope()
        {
            var door = OpenSwingingDoor(1, 1f, 20f);
            Physics.SyncTransforms();
            for (int i = 0; i < 150; i++) ((VehicleInteractions)interactions).StepDoorPhysics(.02f);
            Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation), Is.LessThan(.05f));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void InsideContactAwayFromWorldOriginCannotSlamDoorShut(int index)
        {
            var door = OpenSwingingDoor(index, 1f);
            root.transform.position = Vector3.back * 100f;
            var controls = (VehicleInteractions)interactions;
            var shape = door.GetComponent<BoxCollider>();
            var walker = new GameObject("Walker").AddComponent<WalkingPlayer>();
            walker.controller = walker.GetComponent<CharacterController>();
            walker.controller.radius = .3f;
            var limit = typeof(WalkingPlayer).GetMethod("LimitStepAtVehicle", BindingFlags.Instance | BindingFlags.NonPublic);
            Physics.SyncTransforms();
            var axis = index % 2 == 0 ? Vector3.up : Vector3.down;
            var normal = Vector3.Cross(axis, shape.bounds.center - door.position).normalized;
            // Start slightly overlapping the inside face, as allowed by the controller skin.
            walker.transform.position = shape.bounds.center - normal * .32f - walker.controller.center;
            Physics.SyncTransforms();
            var before = door.localRotation;
            var step = (Vector3)limit.Invoke(walker, new object[] { walker.controller.bounds, normal * .05f });
            Assert.That(step.magnitude, Is.LessThan(.001f));
            var away = -normal * .05f;
            var retreat = (Vector3)limit.Invoke(walker, new object[] { walker.controller.bounds, away });
            Assert.That(Vector3.Distance(retreat, away), Is.LessThan(.001f));
            for (int i = 0; i < 150; i++) controls.StepDoorPhysics(.02f);
            Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation),
                Is.GreaterThan(Quaternion.Angle(Quaternion.identity, before)));
        }

        [Test] public void WalkingAwayAfterPushingDoorToStopDoesNotPullItShut()
        {
            var door = OpenSwingingDoor(0, 1f);
            var controls = (VehicleInteractions)interactions;
            var shape = door.GetComponent<BoxCollider>();
            var walker = new GameObject("Walker").AddComponent<WalkingPlayer>();
            for (int i=0; i<80; i++)
            {
                Physics.SyncTransforms();
                var normal = Vector3.Cross(Vector3.up, shape.bounds.center-door.position).normalized;
                walker.transform.position = shape.bounds.center-normal*.35f;
                controls.PushDoor(shape,shape.bounds.center,normal*.05f,walker);
                controls.StepDoorPhysics(.02f);
            }
            Physics.SyncTransforms();
            var away = (walker.transform.position-shape.bounds.center).normalized;
            Assert.That(controls.PushDoor(shape,shape.bounds.center,away*.06f,walker), Is.False);
            for (int i=0; i<150; i++) controls.StepDoorPhysics(.02f);
            Assert.That(Quaternion.Angle(Quaternion.identity,door.localRotation),Is.EqualTo(74f).Within(.1f));
        }

        [Test] public void MissingDoorWithoutCharacterRigTransfersImmediately()
        {
            AddInteractions();
            var controls = (VehicleInteractions)interactions;
            controls.panels[0].gameObject.SetActive(false);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = Vector3.down * .5f;
            ground.transform.localScale = new Vector3(40, 1, 40);
            var input = new GameObject("Driver").AddComponent<VehicleInput>();
            input.vehicles = new[] { car };
            input.walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
            input.walker.SetWalking(true, Vector3.left * 1.8f);
            Physics.SyncTransforms();
            Assert.That(input.BeginEnterNearestVehicle(), Is.True);
            Assert.That(input.vehicle, Is.SameAs(car));
            Assert.That(input.IsTransitioning, Is.False);
            Assert.That(input.BeginExitVehicle(), Is.True);
            Assert.That(input.walker.IsWalking, Is.True);
            Assert.That(input.IsTransitioning, Is.False);
            controls.panels[0].gameObject.SetActive(true);
            controls.panels[2].gameObject.SetActive(false);
            Assert.That(input.BeginEnterNearestVehicle(), Is.True);
            Assert.That(input.IsTransitioning, Is.True);
        }

        [Test] public void DetachedDriverDoorKeepsBodyMotionOnEntryAndExit()
        {
            AddInteractions();
            var panels = (VehicleInteractions)interactions;
            panels.useZhiguliDrivingPose = true;
            var hinge = panels.panels[0];
            hinge.localPosition = new Vector3(-.73f,.68f,.92f);
            panels.SetPanelProgress(0,.8f);
            var detachedRotation = hinge.localRotation;
            hinge.gameObject.SetActive(false);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = Vector3.down * .5f;
            floor.transform.localScale = new Vector3(40,1,40);
            var input = new GameObject("Driver").AddComponent<VehicleInput>();
            input.vehicles = new[] { car };
            var walker = new GameObject("Walker").AddComponent<WalkingPlayer>();
            input.walker = walker;
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder+"Hero.fbx"),walker.transform);
            hero.transform.localScale = Vector3.one * 1.8f;
            walker.visual = hero.transform;
            walker.animator = hero.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder+"Hero.controller");
            walker.SetWalking(true,Vector3.left * 1.8f);
            walker.animator.Rebind();
            walker.animator.Update(0);
            Physics.SyncTransforms();
            var hips = walker.animator.GetBoneTransform(HumanBodyBones.Hips);
            var camera = new GameObject("Camera", typeof(Camera)).AddComponent<TopDownCamera>();
            camera.target = walker.transform;
            typeof(TopDownCamera).GetMethod("Start",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(camera,null);
            camera.SetFirstPersonMode(true);
            var head = walker.animator.GetBoneTransform(HumanBodyBones.Head);
            void CheckEyes()
            {
                camera.FollowStep(1f/30);
                Assert.That(camera.EyeView, Is.True);
                Assert.That(Vector3.Distance(camera.transform.position, head.position), Is.LessThan(.2f));
            }
            Assert.That(input.BeginEnterNearestVehicle(),Is.True);
            Assert.That(input.IsTransitioning,Is.True);
            var standing = hips.position;
            for (int i=0;i<90 && input.IsTransitioning;i++)
            {
                input.AdvanceDoorTransition(1f/30);
                CheckEyes();
            }
            Assert.That(input.vehicle,Is.SameAs(car));
            Assert.That(input.IsTransitioning,Is.False);
            Assert.That(Vector3.Distance(standing,hips.position),Is.GreaterThan(.2f));
            Assert.That(input.BeginExitVehicle(),Is.True);
            var seated = hips.position;
            input.AdvanceDoorTransition(.45f);
            CheckEyes();
            Assert.That(input.IsTransitioning,Is.True);
            Assert.That(Vector3.Distance(seated,hips.position),Is.GreaterThan(.1f));
            input.AdvanceDoorTransition(.45f);
            Assert.That(input.IsTransitioning,Is.False);
            Assert.That(input.vehicle,Is.Null);
            Assert.That(walker.IsWalking,Is.True);
            camera.SetFirstPersonMode(false);
            Assert.That(Quaternion.Angle(hinge.localRotation,detachedRotation),Is.LessThan(.01f));
        }

        [Test] public void SideWindowsLowerAndRestoreTheirOriginalPosition()
        {
            AddInteractions(); var pane=new GameObject("Window").transform; pane.SetParent(root.transform); pane.localPosition=Vector3.up*1.2f;
            interactions.GetType().GetField("windows").SetValue(interactions,new[]{pane});
            Call("SetWindowsOpen",true); Call("Advance",.2f);
            Assert.That(pane.localPosition.y,Is.LessThan(1.2f).And.GreaterThan(.85f));
            Call("Advance",1f); Assert.That(pane.localPosition.y,Is.EqualTo(.86f).Within(.01f));
            Call("CloseAll"); Call("Advance",1f); Assert.That(pane.localPosition.y,Is.EqualTo(1.2f).Within(.001f));
        }
    }
}
