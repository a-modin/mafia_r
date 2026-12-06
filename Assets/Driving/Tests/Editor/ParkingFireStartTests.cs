using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class ParkingFireStartTests
    {
        [UnityTest]
        public IEnumerator DamagedPreviewCarRequiresFlamesEvenWithSliderAtZero()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var preview = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var damage = preview.GetComponent<VehicleDamage>();
            damage.UpdateEngineDamage(.16f);
            var smoke = damage.transform.Find("Smoke from damaged hood").GetComponent<ParticleSystem>();
            Assert.That(smoke.colorOverLifetime.color.gradient.Evaluate(0).grayscale, Is.GreaterThan(.4f));
            Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
            damage.UpdateEngineDamage(.09f);
            Assert.That(smoke.colorOverLifetime.color.gradient.Evaluate(0).grayscale, Is.LessThan(.12f));
            float limit = Time.time + 5f;
            while (!smoke.transform.Find("Engine bay flames") && Time.time < limit)
            {
                Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
                yield return null;
            }
            Assert.That(smoke.transform.Find("Engine bay flames"), Is.Not.Null);
            Assert.That(preview.Level, Is.Zero);
            var fire = smoke.GetComponentInChildren<FireVolume>();
            if (fire)
            {
                for (int i=0; i<65; i++) fire.Step();
                Assert.That(fire.BurningPercent, Is.InRange(1f, 10f));
                yield return null;
                Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
                while (fire.BurningPercent < 60f)
                {
                    for (int i = 0; i < 15; i++) fire.Step();
                    yield return null;
                }
                Assert.That(damage.BurningPercent, Is.EqualTo(fire.BurningPercent));
                if (SystemInfo.supportsAsyncGPUReadback)
                {
                    foreach (float z in new[] { .31f, -.55f })
                    {
                        var centre = damage.transform.TransformPoint(.34f, 1.04f, z) - fire.Source;
                        var radius = Vector3.one * .12f;
                        var gas = FireVolumeTests.MeanGas(fire, centre - radius, centre + radius);
                        Assert.That(gas.r, Is.GreaterThan(.15f), "Expected burning seat at z=" + z);
                    }
                }
                yield return null;
                yield return null;
                Assert.That(damage.FireExplosionTime - Time.time, Is.InRange(9f, 20.001f));
                fire.gameObject.SetActive(false);
                yield return null;
                yield return null;
                Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
            }
            damage.Restore();
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PreviewCarHeadlightLensesFollowTheirBeams()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var car = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var world = Object.FindFirstObjectByType<WorldAtmosphere>();
            var controls = car.GetComponent<VehicleInteractions>();
            var beams = car.GetComponentsInChildren<Light>().Where(light => light.name == "Headlight beam").ToArray();
            Assert.That(beams.Length, Is.EqualTo(2));
            controls.StartEngineWithHeadlights();
            var block = new MaterialPropertyBlock();
            foreach (bool on in new[] { true, false })
            {
                if (!on) controls.CycleHeadlights();
                world.ApplyLighting();
                foreach (var beam in beams)
                {
                    int index = System.Array.IndexOf(world.headlights, beam);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0));
                    var lens = world.headlightLenses[index];
                    Assert.That(lens.transform.IsChildOf(car.transform));
                    lens.GetPropertyBlock(block);
                    Assert.That(block.GetColor("_EmissionColor").maxColorComponent > 0f, Is.EqualTo(on));
                    Assert.That(beam.isActiveAndEnabled && beam.intensity > 0f, Is.EqualTo(on));
                }
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CanBoardAndLeaveTheFirePreviewCar()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var car = input.firePreview.GetComponent<VehicleController>();
            input.walker.SetWalking(true, car.transform.TransformPoint(-1.5f,0,.4f));
            Physics.SyncTransforms();
            Assert.That(input.BeginEnterNearestVehicle());
            for (int i=0; input.IsTransitioning && i<400; i++) input.AdvanceDoorTransition(1f/60f);
            Assert.That(input.vehicle, Is.SameAs(car));
            Assert.That(car.body.isKinematic, Is.False);
            Assert.That(input.BeginExitVehicle());
            for (int i=0; input.IsTransitioning && i<400; i++) input.AdvanceDoorTransition(1f/60f);
            Assert.That(input.walker.IsWalking);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SustainedFireExplodesOnlyAfterContinuousTimeAtOrAboveSixty()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var preview = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var damage = preview.GetComponent<VehicleDamage>();
            preview.SetLevel(60);
            Assert.That(damage.FireExplosionTime - Time.time, Is.InRange(9.999f, 20.001f));
            float until = Time.time + .8f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded, Is.False);
            preview.SetLevel(59);
            Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
            until = Time.time + 1.6f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded, Is.False);
            preview.SetLevel(60);
            float deadline = damage.FireExplosionTime;
            Assert.That(deadline - Time.time, Is.InRange(9.999f, 20.001f));
            until = Time.time + .8f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded, Is.False);
            preview.SetLevel(65);
            Assert.That(damage.FireExplosionTime, Is.EqualTo(deadline));
            until = deadline + .2f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded);
            Assert.That(preview.Level, Is.EqualTo(100f));
            until = Time.time + 11f;
            while (Time.time < until) yield return null;
            Assert.That(preview.Level, Is.InRange(1f, 99f));
            until = Time.time + 9.3f;
            while (Time.time < until) yield return null;
            Assert.That(preview.Level, Is.Zero);
            Assert.That(preview.GetComponentInChildren<ParticleSystem>(true), Is.Not.Null);
            var smoke = preview.transform.Find("Smoke from damaged hood").GetComponent<ParticleSystem>();
            Assert.That(smoke.isEmitting);
            until = Time.time + 5f;
            while (Time.time < until) yield return null;
            Assert.That(!smoke);
            Assert.That(preview.GetComponent<VehicleGrime>().SootPercent, Is.EqualTo(100));
            preview.ResetExplosion();
            Assert.That(damage.HasExploded, Is.False);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BlastOpensTheNearDoorAndCanBeReset()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            Assert.That(Camera.main.GetComponent<TopDownCamera>().ThirdPersonMode, Is.False);
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var viewer = input.walker;
            var preview = input.firePreview;
            Assert.That(preview, Is.Not.Null);
            var controls = preview.GetComponent<VehicleInteractions>();
            var damage = preview.GetComponent<VehicleDamage>();
            int door = controls.AccessDoor(viewer.transform.position);
            var wheels = preview.GetComponentsInChildren<WheelCollider>().Where(w => w.enabled).ToArray();
            damage.blastWheelChance = damage.secondBlastWheelChance = 1f;
            damage.blastLidChance = damage.blastDoorChance = 1f;
            float initialHeight = preview.transform.position.y;
            controls.StartEngineWithHeadlights();
            var effects = preview.GetComponent<VehicleEffects>();
            var optics = preview.GetComponentsInChildren<MeshRenderer>(true).Where(r =>
                r.name is "Headlight" or "Tail light" or "Reverse light" or "TailLight_L" or "TailLight_R").ToArray();
            var visible = optics.Select(r => r.enabled).ToArray();
            var meshes = controls.panels.Take(6).Select(p => p.GetComponent<MeshFilter>().sharedMesh).ToArray();
            var original = meshes.Select(m => m.vertices).ToArray();
            preview.Explode();
            Assert.That(preview.transform.Find("Свет взрыва"), Is.Null);
            for (int i=0; i<meshes.Length; i++)
            {
                var vertices = meshes[i].vertices;
                float maximumDent = 0f;
                for (int k = 0; k < vertices.Length; k++)
                    maximumDent = Mathf.Max(maximumDent, controls.panels[i].TransformVector(vertices[k]-original[i][k]).magnitude);
                Assert.That(maximumDent, Is.GreaterThan(.04f), controls.panels[i].name);
            }
            var hood = GameObject.Find("Damaged hood").GetComponent<MeshRenderer>();
            var finish = new MaterialPropertyBlock();
            hood.GetPropertyBlock(finish);
            Assert.That(finish.GetFloat("_BodySoot"), Is.EqualTo(1f));
            Assert.That(preview.GetComponentsInChildren<EngineFire>(), Is.Empty);
            Assert.That(preview.Level, Is.EqualTo(100f));
            Assert.That(damage.BrokenGlassCount, Is.Positive);
            int shards = Object.FindFirstObjectByType<GlassDebris>().FragmentCount;
            Assert.That(shards, Is.EqualTo(60 * damage.BrokenGlassCount));
            preview.Explode();
            Assert.That(Object.FindFirstObjectByType<GlassDebris>().FragmentCount, Is.EqualTo(shards));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(controls.IsDoorDetached(door));
            Assert.That(preview.transform.position.y, Is.GreaterThan(initialHeight));
            var trunk = GameObject.Find("Damaged trunk");
            Assert.That((hood.GetComponent<HingeJoint>() ? 1 : 0) + (trunk.GetComponent<HingeJoint>() ? 1 : 0), Is.EqualTo(1));
            Assert.That(wheels.Count(w => !w.enabled), Is.EqualTo(2));
            foreach (var visual in preview.GetComponent<VehicleVisuals>().visuals)
                Assert.That(visual.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled)
                    .All(r => r.sharedMaterials.All(m => m.name == "Обугленный металл")));
            var bumper = GameObject.Find("Оторванный передний бампер");
            Assert.That(bumper.GetComponent<MeshFilter>().sharedMesh.bounds.size.x,Is.GreaterThan(1.3f));
            Assert.That(bumper.GetComponent<MeshRenderer>().sharedMaterial.name,Is.EqualTo("Обугленный металл"));
            var wheelFire = GameObject.Find("Огонь колеса");
            if (FireVolume.Supported)
            {
                Assert.That(wheelFire, Is.Not.Null);
                var proxy = wheelFire.GetComponentInChildren<MeshRenderer>();
                Assert.That(proxy.sharedMaterial.shader, Is.EqualTo(Resources.Load<Shader>("ParkingPlumeVolume")));
                var wheelMesh = wheelFire.transform.parent.GetComponentInChildren<MeshRenderer>();
                Assert.That(wheelMesh.sharedMaterial.name, Is.EqualTo("Обугленный металл"));
            }
            float end = Time.time + FireVolume.WheelBurnSeconds + .3f;
            while (Time.time < end) yield return null;
            Assert.That(!wheelFire, "The loose wheel should stop burning.");
            var fragments = Object.FindFirstObjectByType<GlassDebris>();
            foreach (Transform shard in fragments.transform)
            {
                var p = shard.position;
                Assert.That(p.y, Is.LessThan(DeformableSnow.Active.SnowSurfaceY(new Vector2(p.x,p.z))+.12f));
            }
            Assert.That(Vector3.Distance(preview.transform.position,bumper.transform.position),Is.LessThan(5f));
            Assert.That(bumper.GetComponent<Rigidbody>().linearVelocity.magnitude,Is.LessThan(.3f));
            controls.StartEngineWithHeadlights();
            controls.SetWipersEnabled(true);
            effects.UpdateEffects(.1f);
            Assert.That(controls.EngineRunning || controls.WipersEnabled || controls.ResolveHeadlights(true), Is.False);
            Assert.That(effects.exhaust.emission.rateOverTime.constant, Is.Zero);
            Assert.That(optics.All(r => !r.enabled));
            Assert.That(preview.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam").All(l => !l.enabled));
            preview.ResetExplosion();
            Assert.That(wheels.All(w => w.enabled) && !bumper.activeSelf);
            Assert.That(optics.Select(r => r.enabled), Is.EqualTo(visible));
            Assert.That(controls.EngineRunning && controls.ResolveHeadlights(true));
            Assert.That(damage.BrokenGlassCount, Is.Zero);
            Assert.That(preview.Level, Is.Zero);
            Assert.That(preview.GetComponent<Rigidbody>().isKinematic);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StartsWalkingBesideTheParkedCarWithTheCubeStillBurning()
        {
            Assert.That(EditorBuildSettings.scenes.First(scene => scene.enabled).path, Is.EqualTo(SceneModeSwitch.GamePath));
            Assert.That(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene), Is.EqualTo(SceneModeSwitch.GamePath));
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.GamePath));
            var input = Object.FindFirstObjectByType<VehicleInput>();
            Assert.That(input.walker.IsWalking && input.walker.controller.enabled);
            Assert.That(input.vehicle, Is.Null);
            var cube = Object.FindFirstObjectByType<ParkingFire>();
            var bounds = cube.GetComponent<BoxCollider>().bounds;
            Assert.That(bounds.size, Is.EqualTo(Vector3.one));
            var player = input.walker.transform.position;
            Assert.That(SnowRoadNetwork.PracticeLot.Contains(new Vector2(player.x, player.z)));
            var preview = Object.FindFirstObjectByType<CarFirePreview>();
            Assert.That(Vector3.Distance(player,preview.transform.position), Is.InRange(3f,5f));
            Assert.That(Vector3.Distance(preview.transform.position,input.vehicles[0].transform.position), Is.GreaterThan(25f));
            Assert.That(preview.Level, Is.Zero);
            var finish = preview.GetComponent<VehicleGrime>();
            int dirt = finish.Percent;
            preview.SetLevel(25);
            Assert.That(finish.SootPercent, Is.EqualTo(50));
            preview.SetLevel(50);
            Assert.That(finish.SootPercent, Is.EqualTo(100));
            var panel = finish.GetComponentsInChildren<MeshRenderer>().First(r =>
                r.sharedMaterials.Any(m => m && m.HasProperty("_BodySoot")));
            var block = new MaterialPropertyBlock();
            panel.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_BodySoot"), Is.EqualTo(1f));
            Assert.That(finish.Percent, Is.EqualTo(dirt));
            preview.SetLevel(10);
            Assert.That(input.firePreview, Is.SameAs(preview));
            Assert.That(preview.PlayerNearby);
            var lamps = preview.GetComponentsInChildren<Light>().Where(l => l.name == "Отсвет пламени").ToArray();
            Assert.That(lamps.Count(l => l.enabled), Is.EqualTo(1));
            float hoodLight = lamps[0].intensity;
            var volume = preview.GetComponentInChildren<FireVolume>();
            if (FireVolume.Supported && SystemInfo.supportsAsyncGPUReadback)
            {
                Assert.That(volume, Is.Not.Null);
                for (int i=0;i<35;i++) volume.Step();
                Vector3 lo = new Vector3(-.3f,.48f,-1.8f), hi = new Vector3(.3f,.72f,-1.4f);
                Assert.That(FireVolumeTests.MeanGas(volume,lo,hi).r, Is.LessThan(.02f));
                Assert.That(FireVolumeTests.MeanGas(volume,new Vector3(-.3f,.48f,1.4f),new Vector3(.3f,.72f,1.8f)).r, Is.GreaterThan(.1f));
                preview.SetLevel(100);
                for (int i=0;i<35;i++) volume.Step();
                Assert.That(FireVolumeTests.MeanGas(volume,lo,hi).r, Is.GreaterThan(.1f));
                var seat = FireVolumeTests.MeanGas(volume,new Vector3(-.5f,.29f,.16f),new Vector3(-.15f,.54f,.47f));
                Assert.That(seat.r, Is.GreaterThan(.5f), "The passenger compartment should be a source of flame");
            }
            preview.SetLevel(100);
            Assert.That(lamps.Length, Is.EqualTo(4));
            Assert.That(lamps.All(l => l.enabled && l.range >= 9f && l.range <= 10f), Is.True);
            Assert.That(lamps.Sum(l => l.intensity), Is.InRange(hoodLight * 3f, 9.3f));
            preview.SetLevel(0);
            Assert.IsFalse(lamps.Any(l => l.isActiveAndEnabled));
            Assert.IsNull(preview.GetComponentInChildren<FireVolume>());
            Assert.That(Vector3.Distance(bounds.center, new Vector3(-72.85f,.5f,-134.4f)), Is.LessThan(.01f));
            var camera = Camera.main;
            var follow = camera.GetComponent<TopDownCamera>();
            Assert.That(follow.target, Is.EqualTo(input.walker.transform));
            Assert.That(follow.ThirdPersonMode, Is.False);
            var particles = cube.GetComponentsInChildren<ParticleSystem>();
            if (FireVolume.Supported)
            {
                Assert.That(cube.GetComponentInChildren<FireVolume>()?.Gas.IsCreated(), Is.True);
                Assert.That(particles, Is.Empty);
            }
            else
            {
                Assert.That(particles.Length, Is.EqualTo(2));
                foreach (var system in particles) Assert.That(system.isPlaying && system.particleCount > 0, system.name);
            }
            Assert.That(cube.GetComponentInChildren<Light>().intensity, Is.GreaterThan(0f));
            yield return new ExitPlayMode();
        }
    }
}
