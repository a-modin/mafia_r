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
        public IEnumerator RingTrafficStartsInBothDirectionsWhileParkedEnginesStayOff()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            for(float until=Time.time+1f;Time.time<until;) yield return null;
            var input=Object.FindFirstObjectByType<VehicleInput>();
            var population=Object.FindFirstObjectByType<TrafficPopulation>();
            Assert.That(population.ActiveCount,Is.EqualTo(20));
            var active=Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None);
            Assert.That(active.Length,Is.EqualTo(20));
            Assert.That(active.Where(ai=>ai.waypoints==null).Select(ai=>ai.name),Is.Empty);
            Assert.That(active.Count(ai=>ai.waypoints[0].x<RingRoad.HalfWidth),Is.EqualTo(10));
            Assert.That(active.Count(ai=>ai.waypoints[0].x>RingRoad.HalfWidth),Is.EqualTo(10));
            foreach(var parked in input.vehicles.Take(15))
                Assert.That(parked.EngineRunning,Is.False,parked.name);
            var starts=new Vector3[active.Length];
            for(int i=0;i<active.Length;i++) starts[i]=active[i].transform.position;
            for(float until=Time.time+2f;Time.time<until;) yield return null;
            int moving=0;
            for(int i=0;i<active.Length;i++)
                if(Vector3.Distance(active[i].transform.position,starts[i])>1f) moving++;
            Assert.That(moving,Is.GreaterThanOrEqualTo(16));
            for(float until=Time.time+8f;Time.time<until;) yield return null;
            foreach(var ai in active)
            {
                float distance=float.PositiveInfinity;
                for(int i=0;i<ai.waypoints.Length;i++)
                {
                    var a=ai.waypoints[i]; var b=ai.waypoints[(i+1)%ai.waypoints.Length];
                    var delta=b-a;
                    var nearest=a+delta*Mathf.Clamp01(Vector3.Dot(ai.transform.position-a,delta)/delta.sqrMagnitude);
                    distance=Mathf.Min(distance,Vector2.Distance(new Vector2(ai.transform.position.x,ai.transform.position.z),new Vector2(nearest.x,nearest.z)));
                }
                Assert.That(distance,Is.LessThan(3.5f),ai.name+" at "+ai.transform.position+" ("+ai.vehicle.SpeedKph+" km/h) must stay in its lane");
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void RingRoutesUseOppositeDirectionsAndSeparateLanes()
        {
            var clockwise=RingRoad.TrafficRoute(true);
            var counterClockwise=RingRoad.TrafficRoute(false);
            Assert.That(clockwise.Length,Is.EqualTo(counterClockwise.Length));
            for(int i=0;i<clockwise.Length;i++)
            {
                int opposite=clockwise.Length-1-i;
                var separation=Vector3.Distance(clockwise[i],counterClockwise[opposite]);
                Assert.That(separation,Is.EqualTo(2f*RingRoad.StreetHalfWidth).Within(.03f));
                var tangent=clockwise[(i+1)%clockwise.Length]-clockwise[i];
                var back=counterClockwise[(opposite+1)%clockwise.Length]-counterClockwise[opposite];
                Assert.That(Vector3.Dot(tangent.normalized,back.normalized),Is.LessThan(-.9f));
            }
        }

        [UnityTest]
        public IEnumerator AshProjectsOntoRaisedSnowSurface()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.GamePath);
            var snow=Object.FindFirstObjectByType<DeformableSnow>();
            snow.SetSnowHeight(.65f);
            Vector2 bank=default;
            float height=0f;
            for(int x=-280;x<=280 && height<.5f;x+=8)
                for(int z=-150;z<=150 && height<.5f;z+=8)
                {
                    var point=new Vector2(x,z);
                    float candidate=snow.SnowSurfaceY(point);
                    if(candidate>.5f) { bank=point; height=candidate; }
                }
            Assert.That(height,Is.GreaterThan(.5f),"A raised snowbank is present");
            var surface=GroundAsh.SurfacePoint(new Vector3(bank.x,0,bank.y));
            Assert.That(surface.y,Is.EqualTo(height).Within(.03f));
            var patch=new GameObject("Ash surface test").AddComponent<GroundAshPatch>();
            patch.Place(surface,Vector3.up);
            Assert.That(patch.centre.y,Is.EqualTo(height).Within(.03f));
            Assert.That(patch.GetComponent<Projector>().material.shader.name,Is.EqualTo("Driving/Ground Ash"));
            var projection = patch.GetComponent<Projector>();
            for (int i = 0; i < 32; i++) patch.Deposit(1);
            Assert.That(projection.orthographicSize, Is.EqualTo(1.28f).Within(.01f));
            patch.Deposit(1, vehicle: true);
            patch.Deposit(1);
            Assert.That(projection.orthographicSize, Is.InRange(4f, 4.2f));
            Assert.That(projection.material.GetFloat("_Vehicle"), Is.EqualTo(1f));
            Assert.IsFalse(ShaderUtil.ShaderHasError(projection.material.shader));
            Object.Destroy(patch.gameObject);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BlastScrapSettlesInGroupsOnVisibleStreetSnow()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Snowy street");
            var ground = new Streets.StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            int quality = FireGraphicsQuality.Explosion;
            var random = Random.state;
            try
            {
                FireGraphicsQuality.Apply(FireGraphicsQuality.Fire, FireGraphicsQuality.Smoke, FireGraphicsQuality.Default);
                var workshop = root.AddComponent<Streets.StreetWorkshop>();
                ground.Build(new Streets.StreetPlan { cover = Streets.Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var car = new GameObject("Wreck").transform;
                car.SetParent(root.transform);
                car.position = new Vector3(85, .45f, 85);
                var pavement = root.AddComponent<BoxCollider>();
                pavement.center = new Vector3(85, -.5f, 85);
                pavement.size = new Vector3(40, 1, 40);
                var debris = new GameObject("Scrap").AddComponent<GlassDebris>();
                debris.transform.SetParent(root.transform);
                Physics.SyncTransforms();
                Random.InitState(412);
                debris.ScatterScrap(car, Vector3.zero);
                Assert.AreEqual(GlassDebris.BlastScrapCount, debris.FragmentCount);
                Assert.That(debris.FragmentCount, Is.GreaterThanOrEqualTo(1080));
                Assert.That(debris.transform.childCount, Is.InRange(1, 539));
                for (int i = 0; i < 90; i++) debris.Advance(.04f);
                Assert.AreEqual(debris.FragmentCount, debris.SettledCount);
                Assert.IsFalse(debris.enabled);
                foreach (Transform group in debris.transform)
                    Assert.That(group.position.y, Is.EqualTo(.456f).Within(.01f));
                debris.PushFromBlast(car.position);
                Assert.Less(debris.SettledCount, debris.FragmentCount);
            }
            finally
            {
                Random.state = random;
                FireGraphicsQuality.Apply(FireGraphicsQuality.Fire, FireGraphicsQuality.Smoke, quality);
                Object.Destroy(root);
                ground.Dispose();
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void FireAndSmokeUseIndependentShaderQuality()
        {
            int fire = FireGraphicsQuality.Fire;
            int smoke = FireGraphicsQuality.Smoke;
            int explosion = FireGraphicsQuality.Explosion;
            float[] reduction = { 5f, 2f, 1f, 0f, -.85f };
            try
            {
                for (int f = 0; f < 5; f++)
                    for (int s = 0; s < 5; s++)
                    {
                        FireGraphicsQuality.Apply(f, s, 4-f);
                        Assert.That(FireGraphicsQuality.ExplosionReduction, Is.EqualTo(reduction[4-f]));
                        Assert.That(Shader.GetGlobalFloat("_DrivingFireReduction"), Is.EqualTo(reduction[f]));
                        Assert.That(Shader.GetGlobalFloat("_DrivingSmokeReduction"), Is.EqualTo(reduction[s]));
                    }
                FireGraphicsQuality.Apply(4, 4, 0);
                int fewChips = GlassDebris.BlastScrapCount;
                int fewShards = GlassDebris.BlastGlassCount;
                FireGraphicsQuality.Apply(4, 4, 4);
                Assert.That(GlassDebris.BlastScrapCount, Is.GreaterThan(10 * fewChips));
                Assert.That(GlassDebris.BlastGlassCount, Is.GreaterThan(10 * fewShards));
                foreach (string name in new[] { "ParkingPlumeVolume", "HoodSmoke" })
                {
                    var shader = Resources.Load<Shader>(name);
                    Assert.That(shader, Is.Not.Null, name);
                    Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, name);
                }
            }
            finally { FireGraphicsQuality.Apply(fire, smoke, explosion); }
        }

        [UnityTest]
        public IEnumerator BrokenPaneVentsFlameAndSmokeAtItsOwnOpening()
        {
            if (!FireVolume.Supported || !SystemInfo.supportsAsyncGPUReadback) Assert.Ignore("Requires GPU readback");
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var preview = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var pane = preview.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Glass_FL_Main");
            preview.SetLevel(53);
            var fire = preview.GetComponentInChildren<FireVolume>();
            var n = preview.transform.right * Mathf.Sign(preview.transform.InverseTransformPoint(pane.bounds.center).x);
            var middle = pane.bounds.center - fire.Source;
            var outside = middle + n * .19f;
            var inside = middle - n * .25f;
            var half = new Vector3(.085f,.09f,.18f);
            for (int i=0; i<30; i++) fire.Step();
            var interior = FireVolumeTests.MeanGas(fire, inside-half, inside+half);
            var closed = FireVolumeTests.MeanGas(fire, outside-half, outside+half);
            Assert.That(interior.r, Is.GreaterThan(closed.r + .015f));
            pane.enabled = false;
            for (int i=0; i<30; i++) fire.Step();
            var open = FireVolumeTests.MeanGas(fire, outside-half, outside+half);
            Assert.That(open.r, Is.GreaterThan(closed.r + .04f));
            Assert.That(open.g, Is.GreaterThan(closed.g + .02f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HeatBreaksWindowsFromFrontToRear()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            // The normal walking spawn no longer creates the optional fire demo.
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"));
            car.GetComponent<Rigidbody>().isKinematic = true;
            var preview = car.AddComponent<CarFirePreview>();
            yield return null;
            var damage = preview.GetComponent<VehicleDamage>();
            var panes = preview.GetComponentsInChildren<MeshRenderer>();
            var windshield = panes.Single(r => r.name == "Glass_Windshield");
            var frontDoor = panes.Single(r => r.name == "Glass_FL_Main");
            var rear = panes.Single(r => r.name == "Glass_Rear");
            preview.SetLevel(10);
            for (float end = Time.time + 2f; Time.time < end;) yield return null;
            Assert.That(damage.IsGlassBroken(windshield));
            Assert.That(frontDoor.enabled && rear.enabled);
            preview.SetLevel(53);
            for (float end = Time.time + 2f; Time.time < end;) yield return null;
            Assert.That(damage.IsGlassBroken(frontDoor));
            Assert.That(rear.enabled);
            preview.SetLevel(100);
            for (float end = Time.time + 2f; Time.time < end;) yield return null;
            Assert.That(damage.IsGlassBroken(rear));
            preview.SetLevel(0);
            Assert.That(windshield.enabled || frontDoor.enabled || rear.enabled, Is.False);
            damage.Restore();
            Assert.That(windshield.enabled && frontDoor.enabled && rear.enabled);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ParkedCarFireMeltsSnowFromHoodToTrunk()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var parked = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"));
            parked.GetComponent<Rigidbody>().isKinematic = true;
            var car = parked.AddComponent<CarFirePreview>();
            var cover = car.GetComponent<VehicleSnowCover>();
            cover.covered = true;
            yield return null;
            var caps = car.GetComponentsInChildren<MeshRenderer>(true);
            var hood = caps.First(r => r.name.EndsWith("· Hood"));
            var trunk = caps.First(r => r.name.EndsWith("· Trunk"));
            Assert.That(hood.enabled && trunk.enabled);
            car.SetLevel(25f);
            for (float end = Time.time + 1.4f; Time.time < end;) yield return null;
            var block = new MaterialPropertyBlock();
            hood.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SnowLost"), Is.GreaterThan(.15f));
            trunk.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SnowLost"), Is.LessThan(.1f));
            for (float end = Time.time + 4.2f; Time.time < end;) yield return null;
            Assert.That(hood.enabled || trunk.enabled, Is.False);
            var glass = caps.First(r => r.name == "Glass_Rear");
            glass.GetPropertyBlock(block, 0);
            Assert.That(block.GetFloat("_GlassMelt"), Is.EqualTo(1f));
            var side = caps.First(r => r.name == "Glass edge snow Glass_FL_Main");
            cover.OnDoorLatched(side.transform.parent.parent);
            Assert.That(side.enabled, Is.False);
            car.SetLevel(0f);
            yield return null;
            Assert.That(hood.enabled || trunk.enabled, Is.False);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StrongFireIgnitesOnlyANearbyCarAfterSustainedExposure()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var source = input.firePreview;
            var neighbour = input.vehicles.Single(car => car && car.name == "ВАЗ-2107 · соседняя машина");
            var distant = input.vehicles.First(car => car && car.name != "ВАЗ-2107 · соседняя машина" && !car.GetComponent<CarFirePreview>() &&
                car.GetComponent<ParkedVehicle>() && car.transform.Find("VAZ2107 Visual"));
            static void Park(VehicleController car, Transform origin, float offset)
            {
                car.body.isKinematic = true;
                car.transform.SetPositionAndRotation(origin.TransformPoint(offset, 0f, 0f), origin.rotation);
                Physics.SyncTransforms();
            }
            Assert.That(source.transform.InverseTransformPoint(neighbour.transform.position).x, Is.EqualTo(2.5f).Within(.1f));
            Park(distant, source.transform, 10f);
            source.SetLevel(69f);
            for (float end = Time.time + 3.3f; Time.time < end;) yield return null;
            Assert.IsNull(neighbour.transform.Find("Smoke from damaged hood"));

            source.SetLevel(70f);
            for (float end = Time.time + 2f; Time.time < end;) yield return null;
            Park(neighbour, source.transform, 6f);
            yield return null;
            yield return null;
            Park(neighbour, source.transform, 2.5f);
            for (float end = Time.time + 1.6f; Time.time < end;) yield return null;
            Assert.IsNull(neighbour.transform.Find("Smoke from damaged hood"));
            for (float end = Time.time + 2f; Time.time < end;) yield return null;
            var smoke = neighbour.transform.Find("Smoke from damaged hood");
            Assert.IsNotNull(smoke);
            Assert.IsNull(smoke.Find("Engine bay flames"));
            for (float end = Time.time + 2.4f; Time.time < end;) yield return null;
            Assert.IsNotNull(smoke.Find("Engine bay flames"));
            Assert.IsNull(distant.transform.Find("Smoke from damaged hood"));
            yield return new ExitPlayMode();
        }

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
            damage.UpdateEngineDamage(.59f);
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
                while (fire.BurningPercent < 35f)
                {
                    fire.Step();
                }
                yield return null;
                yield return null;
                Assert.That(damage.FireExplosionTime - Time.time, Is.InRange(3f, 8.001f));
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
            input.firePreview.SetLevel(5f);
            Assert.That(input.EnterNearestVehicle() || input.BeginEnterNearestVehicle(), Is.False);
            input.firePreview.SetLevel(0f);
            Assert.That(input.BeginEnterNearestVehicle());
            input.firePreview.SetLevel(5f);
            input.AdvanceDoorTransition(1f/60f);
            Assert.That(input.IsTransitioning, Is.False);
            input.firePreview.SetLevel(0f);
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
        public IEnumerator SustainedFireExplodesOnlyAfterContinuousTimeAtOrAboveThirtyFive()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var preview = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var damage = preview.GetComponent<VehicleDamage>();
            preview.SetLevel(35);
            Assert.That(damage.FireExplosionTime - Time.time, Is.InRange(3.999f, 8.001f));
            float until = Time.time + .8f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded, Is.False);
            preview.SetLevel(34);
            Assert.That(float.IsPositiveInfinity(damage.FireExplosionTime));
            until = Time.time + 1.6f;
            while (Time.time < until) yield return null;
            Assert.That(damage.HasExploded, Is.False);
            preview.SetLevel(35);
            float deadline = damage.FireExplosionTime;
            Assert.That(deadline - Time.time, Is.InRange(3.999f, 8.001f));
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
            var bodyRenderer = preview.transform.Find("VAZ2107 Visual/Body").GetComponent<MeshRenderer>();
            int interiorSlot = System.Array.FindIndex(bodyRenderer.sharedMaterials, m => m && m.name == "Interior");
            Assert.That(interiorSlot, Is.GreaterThanOrEqualTo(0));
            var interiorFinish = new MaterialPropertyBlock();
            bodyRenderer.GetPropertyBlock(interiorFinish, interiorSlot);
            Assert.That(interiorFinish.GetColor("_Color").r, Is.LessThan(.08f));
            preview.ResetExplosion();
            Assert.That(damage.HasExploded, Is.False);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FallingIntoSnowbankCutsItsRaisedSurface()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var walker = Object.FindFirstObjectByType<VehicleInput>().walker;
            var snow = DeformableSnow.Active;
            Vector3 bank = default;
            for (int z = -20; z <= 20 && bank == default; z++)
                for (int x = -20; x <= 20; x++)
                {
                    var at = walker.transform.position + new Vector3(x, 0f, z);
                    float height = snow.SnowSurfaceY(new Vector2(at.x, at.z));
                    if (height - DeformableSnow.BaseHeight(at.x, at.z) < .4f) continue;
                    bank = new Vector3(at.x, height, at.z);
                    break;
                }
            Assert.That(bank, Is.Not.EqualTo(Vector3.zero), "The scene needs a raised snowbank");
            float before = snow.SnowSurfaceY(new Vector2(bank.x, bank.z));
            walker.SetWalking(true, bank + Vector3.up * .65f);
            walker.ApplyBlast(Vector3.zero);
            for (float until = Time.time + 2f; Time.time < until;) yield return null;
            float after = snow.SnowSurfaceY(new Vector2(bank.x, bank.z));
            Assert.That(after, Is.LessThan(before - .02f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FallenBodyMakesVisibleDepressionInLevelSnow()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var walker = Object.FindFirstObjectByType<VehicleInput>().walker;
            var snow = DeformableSnow.Active;
            Vector3 level = default;
            for (int z = -20; z <= 20 && level == default; z++)
                for (int x = -20; x <= 20; x++)
                {
                    var at = walker.transform.position + new Vector3(x, 0f, z);
                    var point = new Vector2(at.x, at.z);
                    float height = snow.SnowSurfaceY(point);
                    if (height - DeformableSnow.BaseHeight(at.x, at.z) < .09f ||
                        height - DeformableSnow.BaseHeight(at.x, at.z) > .35f ||
                        Mathf.Abs(height - snow.SnowSurfaceY(point + Vector2.right * .5f)) > .02f ||
                        Mathf.Abs(height - snow.SnowSurfaceY(point + Vector2.up * .5f)) > .02f) continue;
                    level = new Vector3(at.x, height, at.z);
                    break;
                }
            Assert.That(level, Is.Not.EqualTo(Vector3.zero), "The scene needs an area of level snow");
            float before = snow.SnowSurfaceY(new Vector2(level.x, level.z));
            walker.SetWalking(true, level + Vector3.up * .45f);
            walker.ApplyBlast(Vector3.zero);
            for (float until = Time.time + 2f; Time.time < until;) yield return null;
            float after = snow.SnowSurfaceY(new Vector2(level.x, level.z));
            Assert.That(after, Is.LessThan(before - .035f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CabinFlashFormsOneHotCapAboveTheRoof()
        {
            if (!FireVolume.Supported || !SystemInfo.supportsAsyncGPUReadback) Assert.Ignore("Requires GPU readback");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            car.GetComponent<VehicleDamage>().Explode(0);
            var volume = car.GetComponentInChildren<FireVolume>();
            volume.enabled = false;
            // Sample the crown relative to the emitter, 0.6 m above the chassis origin.
            float Heat(float x, float y)
            {
                var centre = new Vector3(x, y, 0f);
                var half = new Vector3(.14f, .14f, .2f);
                return FireVolumeTests.MeanGas(volume, centre - half, centre + half).r;
            }
            for (int i = 0; i < 8; i++) volume.Step();
            float middle = Heat(0f, 1.55f);
            Assert.That(middle, Is.GreaterThan(1f), "The two window jets must meet above the roof.");
            foreach (float x in new[] { -.85f, .85f })
                Assert.That(Heat(x, 1.55f), Is.InRange(.6f, middle * 1.3f));
            float early = Heat(0f, 2.85f);
            for (int i = 0; i < 10; i++) volume.Step();
            Assert.That(Heat(0f, 2.85f), Is.GreaterThan(early + .2f), "The crown should rise.");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ExplosionLeavesHeroStandingAndCreatesAnExpandingRing()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var hero = input.walker;
            var car = input.vehicles.First(candidate => candidate && candidate.GetComponent<VehicleDamage>());
            hero.SetWalking(true, car.transform.position + Vector3.left * 3.8f);
            Physics.SyncTransforms();
            var position = hero.transform.position;
            car.GetComponent<VehicleDamage>().Explode(0);
            Assert.That(hero.IsFallen, Is.False);
            Assert.That(hero.controller.enabled, Is.True);
            Assert.That(hero.ControlsLocked, Is.False);
            Assert.That(hero.transform.position, Is.EqualTo(position));
            var ring = GameObject.Find("Explosion shockwave ring");
            Assert.That(ring, Is.Not.Null);
            var bounds = ring.GetComponent<MeshRenderer>().bounds;
            for (float until = Time.time + .2f; Time.time < until;) yield return null;
            Assert.That(ring.GetComponent<MeshRenderer>().bounds.size.x, Is.GreaterThan(bounds.size.x));
            for (float until = Time.time + 1f; Time.time < until;) yield return null;
            yield return null; // Let deferred Destroy finish at the end of the frame.
            Assert.That(!ring, Is.True, "The temporary explosion ring must clean itself up.");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BlastPushesAnAlreadyExplodedNeighbour()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var neighbour = input.vehicles.Single(car => car && car.name == "ВАЗ-2107 · соседняя машина");
            neighbour.GetComponent<VehicleDamage>().Explode(0);
            yield return new WaitForFixedUpdate();
            var body = neighbour.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            var start = body.position;
            var outward = Vector3.ProjectOnPlane(start - input.firePreview.transform.position, Vector3.up).normalized;
            input.firePreview.Explode();
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Dot(body.position - start, outward), Is.GreaterThan(.2f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BlastBumperCanRemainAttachedOrHangFromOneEnd()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            yield return null;
            var preview = Object.FindFirstObjectByType<VehicleInput>().firePreview;
            var damage = preview.GetComponent<VehicleDamage>();
            damage.bumperDetachChance = damage.bumperHangChance = 0f;
            preview.Explode();
            var retained = GameObject.Find("Помятый передний бампер");
            Assert.That(retained, Is.Not.Null);
            Assert.That(retained.transform.parent, Is.EqualTo(preview.transform));
            Assert.That(retained.GetComponent<Rigidbody>(), Is.Null);
            Assert.That(retained.GetComponent<MeshRenderer>().sharedMaterial.name, Is.EqualTo("Обугленный металл"));
            preview.ResetExplosion();
            damage.bumperHangChance = 1f;
            preview.Explode();
            var hanging = GameObject.Find("Повисший передний бампер");
            Assert.That(hanging, Is.Not.Null);
            Assert.That(hanging.GetComponent<HingeJoint>().connectedBody, Is.EqualTo(preview.GetComponent<Rigidbody>()));
            Assert.That(hanging.GetComponent<MeshRenderer>().sharedMaterial.name, Is.EqualTo("Обугленный металл"));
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
            damage.bumperDetachChance = 1f;
            float initialHeight = preview.transform.position.y;
            controls.StartEngineWithHeadlights();
            var effects = preview.GetComponent<VehicleEffects>();
            var optics = preview.GetComponentsInChildren<MeshRenderer>(true).Where(r =>
                r.name is "Headlight" or "Tail light" or "Reverse light" or "TailLight_L" or "TailLight_R").ToArray();
            var visible = optics.Select(r => r.enabled).ToArray();
            var meshes = controls.panels.Take(6).Select(p => p.GetComponent<MeshFilter>().sharedMesh).ToArray();
            var original = meshes.Select(m => m.vertices).ToArray();
            var neighbour = input.vehicles.Single(car => car && car.name == "ВАЗ-2107 · соседняя машина").GetComponent<Rigidbody>();
            var outward = (neighbour.position - preview.transform.position).normalized;
            var neighbourStart = neighbour.position;
            preview.Explode();
            Assert.That(viewer.IsFallen, Is.False);
            Assert.That(preview.transform.Find("Свет взрыва"), Is.Null);
            var blastCamera = Camera.main.GetComponent<TopDownCamera>();
            blastCamera.FollowStep(0f);
            var restingRotation = blastCamera.transform.rotation;
            blastCamera.SendMessage("ApplyBlastShake");
            Assert.That(Quaternion.Angle(restingRotation, blastCamera.transform.rotation), Is.GreaterThan(2f));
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
            if (FireVolume.Supported) Assert.IsNotNull(preview.GetComponentInChildren<FireVolume>());
            Assert.That(preview.Level, Is.EqualTo(100f));
            Assert.That(damage.BrokenGlassCount, Is.Positive);
            int shards = Object.FindFirstObjectByType<GlassDebris>().FragmentCount;
            Assert.That(shards, Is.EqualTo(GlassDebris.BlastScrapCount + GlassDebris.BlastGlassCount * damage.BrokenGlassCount));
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
            var rearBumper = GameObject.Find("Оторванный задний бампер");
            Assert.IsNotNull(rearBumper);
            Assert.That(rearBumper.GetComponent<MeshFilter>().sharedMesh.bounds.size.x, Is.GreaterThan(1.3f));
            Assert.That(preview.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.Contains("Glass_") || r.name == "Bumper snow Body"), Is.False);
            var bumper = GameObject.Find("Оторванный передний бампер");
            Assert.That(bumper.GetComponent<MeshFilter>().sharedMesh.bounds.size.x,Is.GreaterThan(1.3f));
            Assert.That(bumper.GetComponent<MeshRenderer>().sharedMaterial.name,Is.EqualTo("Обугленный металл"));
            var wheelFire = GameObject.Find("Огонь колеса");
            Assert.That(wheelFire, Is.Not.Null);
            var wheelSmoke = wheelFire.transform.parent.Find("Дым колеса").GetComponent<ParticleSystem>();
            Assert.That(wheelSmoke.isEmitting);
            if (FireVolume.Supported)
            {
                var proxy = wheelFire.GetComponentInChildren<MeshRenderer>();
                Assert.That(proxy.sharedMaterial.shader, Is.EqualTo(Resources.Load<Shader>("ParkingPlumeVolume")));
                var wheelMesh = wheelFire.transform.parent.GetComponentInChildren<MeshRenderer>();
                Assert.That(wheelMesh.sharedMaterial.name, Is.EqualTo("Обугленный металл"));
            }
            float end = Time.time + EngineFire.WheelBurnSeconds + .3f;
            while (Time.time < end) yield return null;
            Assert.That(wheelSmoke && wheelSmoke.isPlaying);
            float displacement = Vector3.Dot(neighbour.position - neighbourStart, outward);
            Debug.Log($"Смещение соседней машины после взрыва: {displacement:F2} м");
            Assert.That(displacement, Is.GreaterThan(1.3f));
            Assert.That(!wheelFire, "The loose wheel should stop burning.");
            blastCamera.FollowStep(0f);
            restingRotation = blastCamera.transform.rotation;
            blastCamera.SendMessage("ApplyBlastShake");
            Assert.That(Quaternion.Angle(restingRotation, blastCamera.transform.rotation), Is.LessThan(.05f));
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
            Assert.That(wheels.All(w => w.enabled) && !bumper.activeSelf && !rearBumper.activeSelf);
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
            yield return new EnterPlayMode();
            var switcher = Object.FindFirstObjectByType<SceneModeSwitch>();
            switcher.SwitchTo(SceneModeSwitch.GamePath);
            float deadline = Time.realtimeSinceStartup + 15f;
            while (SceneManager.GetActiveScene().path != SceneModeSwitch.GamePath && Time.realtimeSinceStartup < deadline)
                yield return null;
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
            Assert.That(finish.SootPercent, Is.EqualTo(25));
            preview.SetLevel(50);
            Assert.That(finish.SootPercent, Is.EqualTo(50));
            var panel = finish.GetComponentsInChildren<MeshRenderer>().First(r =>
                r.sharedMaterials.Any(m => m && m.HasProperty("_BodySoot")));
            var block = new MaterialPropertyBlock();
            panel.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_BodySoot"), Is.EqualTo(.5f));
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
            Assert.That(lamps.All(l => l.enabled && l.range >= 11f && l.range <= 12f && l.shadows == LightShadows.None), Is.True);
            Assert.That(lamps.Sum(l => l.intensity), Is.InRange(hoodLight * 3f, 14f));
            preview.SetLevel(0);
            Assert.IsFalse(lamps.Any(l => l.isActiveAndEnabled));
            Assert.IsNull(preview.GetComponentInChildren<FireVolume>());
            Assert.That(Vector3.Distance(bounds.center, new Vector3(-72.85f,.5f,-134.4f)), Is.LessThan(.01f));
            var camera = Camera.main;
            var follow = camera.GetComponent<TopDownCamera>();
            Assert.That(follow.target, Is.EqualTo(input.walker.transform));
            Assert.That(follow.ThirdPersonMode, Is.False);
            Assert.That(cube.GetComponentsInChildren<ParticleSystem>(), Is.Empty);
            if (FireVolume.Supported)
            {
                Assert.That(cube.GetComponentInChildren<FireVolume>()?.Gas.IsCreated(), Is.True);
                Assert.That(cube.GetComponentInChildren<Light>().intensity, Is.GreaterThan(0f));
            }
            yield return new ExitPlayMode();
        }
    }
}
