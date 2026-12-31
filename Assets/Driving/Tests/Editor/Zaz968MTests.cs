using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class Zaz968MTests
    {
        const string Prefab = "Assets/Driving/Models/ZAZ968M/ZAZ968M Parked.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static GameObject Spawn() => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));

        [Test]
        public void PanelsWheelsLampsAndSoundAreIndependent()
        {
            var a = Spawn();
            var b = Spawn();
            try
            {
                var car = a.GetComponent<VehicleController>();
                var audio = a.GetComponent<VehicleAudio>();
                Assert.AreEqual("ZAZ968M Engine", audio.engineBank.name);
                Assert.AreEqual("MeMZ968Start", audio.ignitionClip.name);
                Assert.IsFalse(car.frontWheelDrive);
                var panel = car.GetComponent<VehicleInteractions>();
                Assert.IsTrue(panel.rearEngine);
                Assert.AreEqual(6, panel.panels.Length);
                Assert.IsFalse(panel.panels[2] || panel.panels[3]);
                Assert.AreEqual(2, panel.vents.Length);
                Assert.AreEqual(2, panel.windows.Length);
                Assert.AreEqual(6, panel.indicatorLenses.Length);
                panel.RestoreParkedPanels(63);
                foreach (int i in new[] { 0, 1, 4, 5 })
                {
                    Assert.IsTrue(panel.IsPanelOpen(i));
                    Assert.Greater(Quaternion.Angle(Quaternion.identity, panel.panels[i].localRotation), 55f);
                }
                panel.RestoreParkedPanels(0);
                var views = a.GetComponent<VehicleVisuals>();
                for (int i = 0; i < 4; i++)
                {
                    var hub = views.visuals[i];
                    Assert.AreSame(car.wheels[i], views.wheels[i]);
                    Assert.AreEqual(i < 2 ? 1.08f : -1.08f, hub.localPosition.z, .001f);
                    Assert.AreEqual(i < 2 ? .614f : .606f, Mathf.Abs(hub.localPosition.x), .001f);
                    Assert.IsTrue(hub.Find("Tire").GetComponent<MeshFilter>().sharedMesh.isReadable);
                }
                a.GetComponent<VehiclePaint>().Apply(1);
                var other = b.GetComponent<VehiclePaint>();
                Assert.AreEqual(0, other.colourIndex);
                foreach (var t in panel.panels.Where(t => t))
                    Assert.Contains(other.palette[1], t.GetComponent<Renderer>().sharedMaterials);
                var damage = a.GetComponent<VehicleDamage>();
                damage.Prepare();
                var lens = a.GetComponentsInChildren<Renderer>().First(r => r.name == "Headlight");
                Assert.IsTrue(damage.TryBreakHeadlightGlass(lens));
                Assert.IsFalse(lens.enabled);
                Assert.IsTrue(lens.transform.GetChild(0).GetComponent<MeshRenderer>().enabled);
                damage.Restore();
                Assert.IsTrue(lens.enabled);
                Assert.IsFalse(damage.IsLampBroken(lens));
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [TestCase(1, -1)]
        [TestCase(1, 1)]
        [TestCase(-1, -1)]
        [TestCase(-1, 1)]
        public void CornerCrushAndRepair(int sign, int side)
        {
            var car = Spawn();
            try
            {
                car.transform.rotation = Quaternion.Euler(0, 43, 0);
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                var panel = car.transform.Find("ZAZ968M/Bumper_" + (sign > 0 ? "Front" : "Rear")).GetComponent<MeshFilter>();
                var original = panel.sharedMesh.vertices;
                car.GetComponent<VehicleSnowCover>().SetInitialPercent(100);
                var wings = car.transform.Find("ZAZ968M/Body/Bumper snow Body").GetComponent<MeshFilter>();
                var undamaged = wings.sharedMesh.vertices;
                float SnowShift() => wings.sharedMesh.vertices.Select((v, i) => (v - undamaged[i]).magnitude).Max();
                var lenses = car.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == (sign > 0 ? "Headlight" : "Tail light")).ToArray();
                var struck = lenses.Single(r => car.transform.InverseTransformPoint(r.bounds.center).x * side > 0);
                var other = lenses.Single(r => r != struck);
                var rest = struck.transform.localPosition;
                var p = car.transform.TransformPoint(.57f * side, .55f, sign > 0 ? 1.79f : -1.95f);
                damage.ApplyImpact(p, -sign * car.transform.forward, 13f);
                float Shift() => panel.sharedMesh.vertices.Select((v, i) => (original[i] - v).magnitude).Max();
                float dent = Shift();
                Debug.Log($"ZAZ bumper {sign}/{side} displacement {dent:F3} m");
                Assert.Greater(dent, .06f);
                Assert.Greater(SnowShift(), .001f);
                Assert.IsTrue(damage.IsLampBroken(struck));
                Assert.IsFalse(damage.IsLampBroken(other));
                Assert.IsFalse(struck.enabled);
                if (sign > 0) Assert.Greater(Vector3.Distance(struck.transform.localPosition, rest), .04f);
                damage.ApplyImpact(p, -sign * car.transform.forward, 9f);
                Assert.GreaterOrEqual(Shift(), dent - .001f);
                damage.Restore();
                Assert.Less(Shift(), .0001f);
                Assert.Less(SnowShift(), .0001f);
                Assert.IsTrue(struck.enabled);
                Assert.Less(Vector3.Distance(struck.transform.localPosition, rest), .0001f);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void RoadPerformance()
        {
            var previous = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = Vector3.down * .5f;
            ground.transform.localScale = new Vector3(500, 1, 10000);
            var car = Spawn().GetComponent<VehicleController>();
            try
            {
                var tick = typeof(VehicleController).GetMethod("FixedUpdate", Hidden);
                float dt = Time.fixedDeltaTime;
                void Step() { tick.Invoke(car, null); Physics.Simulate(dt); }
                void Run(float seconds) { for (float t = 0; t < seconds; t += dt) Step(); }
                car.transform.position = Vector3.up * .08f;
                car.SetEngineRunning(true);
                Physics.SyncTransforms();
                Run(2);
                Assert.IsTrue(car.wheels.All(w => w.isGrounded));
                Debug.Log($"ZAZ road body offset {car.transform.position.y:F3} m");
                car.SetInput(1, 0, false);
                float t60 = 0, t100 = 0;
                for (float t = dt; t < 115; t += dt)
                {
                    Step();
                    if (t60 == 0 && car.SpeedKph >= 60) t60 = t;
                    if (t100 == 0 && car.SpeedKph >= 100) t100 = t;
                }
                float top = car.SpeedKph;
                car.SetInput(0, 0, false);
                Run(5);
                Debug.Log($"ZAZ road 0-60 {t60:F2}, 0-100 {t100:F2}, max {top:F2}, coast 5 s {car.SpeedKph:F2}");
                car.SetInput(0, 0, false, false, 1);
                for (int i = 0; i < 800 && car.SpeedKph > 80; i++) Step();
                float start = car.transform.position.z;
                for (int i = 0; i < 800 && car.SpeedKph > 1; i++) Step();
                float stop = car.transform.position.z - start;
                car.SetInput(-1, 0, false);
                Run(7);
                Debug.Log($"ZAZ 80-0 {stop:F2} m, reverse {car.ForwardSpeed * 3.6f:F2} km/h");
                Assert.Less(car.ForwardSpeed, -2f);
                car.SetInput(1, 1, false);
                Run(4);
                Assert.Greater(Quaternion.Angle(car.transform.rotation, Quaternion.identity), 25);
                Assert.That(t100, Is.InRange(18, 55));
                Assert.That(top, Is.InRange(110, 121));
            }
            finally
            {
                Object.DestroyImmediate(car.gameObject);
                Object.DestroyImmediate(ground);
                Physics.simulationMode = previous;
            }
        }

        // Check the drawn meshes, including the reduced index buffers. A cap
        // inset from each panel edge can meet the budget but leave bare metal.
        static void CheckSnowCoverage(Transform car)
        {
            var surfaces = car.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.enabled && !r.forceRenderingOff && (r.name.StartsWith("Снег · ") ||
                    r.name.StartsWith("Bumper snow ") ||
                    r.name is "Body" or "Hood" or "Trunk" or "Glass_Windshield" or "Glass_Rear")).ToArray();
            void Covered(float x, float z)
            {
                var ray = new Ray(car.TransformPoint(x, 2, z), -car.up);
                float distance = 1.2f;
                MeshRenderer first = null;
                foreach (var r in surfaces)
                    if (MeshPick.Closer(r, ray, ref distance)) first = r;
                Assert.IsTrue(first && (first.name.StartsWith("Снег · ") || first.name.StartsWith("Bumper snow ")),
                    $"Snow gap in {VehicleLod.Mode} at x={x:F3}, z={z:F3}, exposed {first?.name}");
            }
            // From one rolled edge to the other, including both headers and cowls.
            foreach (float x in new[] { -.561f, -.34f, .013f, .34f, .561f })
                for (int i = 0; i <= 88; i++) Covered(x, -1.904f + i * .04f);
            foreach (int side in new[] { -1, 1 })
            {
                foreach (float z in new[] { -1.82f, -1.54f, -1.24f, .79f, 1.08f, 1.53f })
                    foreach (float x in new[] { .576f, .63f, .69f }) Covered(x * side, z);
                foreach (float z in new[] { -.78f, -.32f, .28f }) Covered(.58f * side, z);
                Covered(.625f * side, .635f);
                Covered(.625f * side, -1.11f);
            }
        }

        [Test]
        public void SnowStaysOnWingsWhenBothLidsOpen()
        {
            var car = Spawn();
            try
            {
                var snow = car.GetComponent<VehicleSnowCover>();
                var controls = car.GetComponent<VehicleInteractions>();
                snow.SetInitialPercent(100);
                var wings = car.transform.Find("ZAZ968M/Body/Bumper snow Body").GetComponent<MeshRenderer>();
                var bounds = wings.bounds;
                var lids = new[] { "Hood", "Trunk" }.Select(name =>
                    car.transform.Find($"ZAZ968M/{name}/Снег · {name}").GetComponent<MeshRenderer>()).ToArray();
                controls.RestoreParkedPanels(48);
                Assert.IsTrue(wings.enabled);
                Assert.AreEqual(bounds, wings.bounds);
                foreach (var lid in lids) Assert.That(lid.bounds.max.y - car.transform.position.y, Is.GreaterThan(1.45f));
                controls.RestoreParkedPanels(0);
                snow.SetInitialPercent(0);
                Assert.IsFalse(wings.enabled || lids.Any(l => l.enabled));
                snow.SetInitialPercent(100);
                CheckSnowCoverage(car.transform);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [UnityTest]
        public IEnumerator ParkedDetailAndRearEngine()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.transform.Find("ZAZ968M"));
            var controls = car.GetComponent<VehicleInteractions>();
            var engine = car.transform.Find("ZAZ968M/EngineBay").GetComponent<MeshRenderer>();
            var snow = car.GetComponent<VehicleSnowCover>();
            snow.SetInitialPercent(100);
            int Count(bool caps)
            {
                int n = 0;
                foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || r.forceRenderingOff || (r.name.Contains("snow") || r.name.StartsWith("Снег")) != caps) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    for (int i = 0; i < mesh.subMeshCount; i++)
                        if (mesh.GetTopology(i) == MeshTopology.Triangles) n += (int)mesh.GetIndexCount(i) / 3;
                }
                return n;
            }
            foreach (var mode in new[] { VehicleLod.Detail.Full, VehicleLod.Detail.Low })
            {
                VehicleLod.Mode = mode;
                yield return new WaitForSecondsRealtime(.55f);
                bool full = mode == VehicleLod.Detail.Full;
                Debug.Log($"ZAZ {mode}: {Count(false)} + snow {Count(true)}, engine {engine.enabled}/{engine.forceRenderingOff}");
                Assert.AreEqual(full, engine.enabled && !engine.forceRenderingOff);
                Assert.That(Count(false), Is.InRange(10000, full ? 75000 : 30000));
                Assert.That(Count(true), Is.InRange(100, full ? 5000 : 2500));
                CheckSnowCoverage(car.transform);
            }
            controls.SetPanelProgress(5, 1);
            yield return null;
            Assert.IsTrue(engine.enabled && !engine.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [Test]
        public void SeparateTyreDeflatesExposesRimAndRepairs()
        {
            var root = Spawn();
            var shooter = new GameObject("ZAZ test");
            try
            {
                var car = root.GetComponent<VehicleController>();
                var view = root.GetComponent<VehicleVisuals>();
                root.transform.position = Vector3.up * 5;
                var hub = view.visuals[0];
                var tire = hub.Find("Tire").GetComponent<MeshFilter>();
                var original = tire.sharedMesh;
                var rim = hub.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                var ray = new Ray(hub.position + Vector3.left + Vector3.forward * .26f, Vector3.right);
                var shot = new BulletTrace().Sweep(ray, 1.5f, shooter.transform).First();
                Assert.AreEqual(tire.transform, shot.Target);
                Assert.IsTrue(shot.TryPunctureTyre());
                var flat = view.PunctureAt(0);
                flat.Advance(3);
                flat.Contact(new WheelHit { forwardDir = Vector3.forward }, Vector3.forward * 12, 11);
                Assert.IsTrue(flat.OnRim);
                Assert.AreSame(rim, hub.GetComponent<MeshFilter>().sharedMesh);
                Assert.Less(car.wheels[0].radius, .205f);
                Assert.AreEqual(0, tire.sharedMesh.triangles.Length);
                root.GetComponent<VehicleDamage>().Restore();
                Assert.AreSame(original, tire.sharedMesh);
                Assert.AreEqual(.302f, car.wheels[0].radius, .001f);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(shooter); }
        }

        [UnityTest]
        public IEnumerator CollisionWithPostAndDriveAway()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return CrashAndRecover();
            yield return new ExitPlayMode();
        }

        static IEnumerator CrashAndRecover()
        {
            new GameObject("Listener").AddComponent<AudioListener>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.localScale = new Vector3(80, 1, 80);
            floor.transform.position = Vector3.down * .5f;
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pole.transform.localScale = new Vector3(.26f, 3f, .26f);
            pole.transform.position = new Vector3(0, 1.5f, 5);
            var car = Spawn().GetComponent<VehicleController>();
            car.transform.position = Vector3.up * .08f;
            var damage = car.GetComponent<VehicleDamage>();
            var bumper = car.transform.Find("ZAZ968M/Bumper_Front").GetComponent<MeshFilter>();
            var rest = bumper.sharedMesh.vertices;
            float Dent() => bumper.sharedMesh.vertices.Select((v, i) => (v - rest[i]).magnitude).Max();
            Assert.Greater(damage.wheelBreakChance, 0);
            yield return new WaitForSecondsRealtime(.65f);
            Assert.IsTrue(car.wheels.All(w => w.isGrounded));
            car.SetEngineRunning(true);
            car.SetInput(0, 0, false);
            car.body.linearVelocity = car.transform.forward * 11f;
            float impact = 0;
            for (float t = Time.time; Time.time - t < 1.6f;)
            {
                yield return null;
                impact = Mathf.Max(impact, damage.LastCollisionSpeed);
            }
            Debug.Log($"ZAZ post speed {impact:F2} m/s, dent {Dent():F3} m, z={car.transform.position.z:F2}, {car.wheels.Count(w => w.isGrounded)} wheels on road");
            Assert.Greater(impact, 7f);
            Assert.Greater(Dent(), .05f);
            Assert.AreEqual(EngineFault.None, car.Fault);
            Assert.IsTrue(car.wheels.All(w => w.GetGroundHit(out var hit) && hit.collider.gameObject == floor));
            float z = car.transform.position.z;
            car.SetInput(-1, 0, false);
            yield return new WaitForSecondsRealtime(1.7f);
            Assert.Less(car.transform.position.z, z - 1);
            damage.Restore();
            Assert.Less(Dent(), .0001f);
            for (int i = 0; i < 7; i++)
                damage.HitByBullet(car.transform.TransformPoint(0, .61f, 1.8f), -car.transform.forward);
            Assert.AreEqual(EngineFault.None, car.Fault);
            for (int i = 0; i < 8; i++)
                damage.HitByBullet(car.transform.TransformPoint(0, .61f, -1.96f), car.transform.forward);
            Assert.AreEqual(EngineFault.Critical, car.Fault);
            damage.Restore();
            Assert.AreEqual(EngineFault.None, car.Fault);
            var hitWheel = car.GetComponent<VehicleVisuals>().visuals[0];
            for (int i = 0; i < 24 && car.wheels[0].enabled; i++)
                damage.ApplyImpact(hitWheel.position, car.transform.right, 24f);
            Assert.IsFalse(car.wheels[0].enabled);
            damage.Restore();
            Assert.IsTrue(car.wheels.All(w => w.enabled));
            Assert.IsTrue(hitWheel.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator ViewerCanSelectZaz()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.ViewerPath);
            yield return new EnterPlayMode();
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            var entry = viewer.entries.Single(e => e.label.Contains("ЗАЗ-968М"));
            Assert.AreEqual("Автомобили", entry.category);
            viewer.Select(System.Array.IndexOf(viewer.entries, entry));
            yield return null;
            Assert.IsTrue(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Any(r => r.name == "Body" && r.transform.parent.name == "ZAZ968M"));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EntryLightsWindowsAndEngine()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return new WaitForSecondsRealtime(.65f);
            yield return VerifyEntry();
            yield return new ExitPlayMode();
        }

        // Create closures only after the play mode domain reload.
        static IEnumerator VerifyEntry()
        {
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var car = input.vehicles.Single(c => c.transform.Find("ZAZ968M"));
            var model = car.transform.Find("ZAZ968M");
            Assert.IsTrue(car.wheels.All(w => w.isGrounded));
            Assert.IsFalse(car.EngineRunning);
            Assert.IsTrue(car.HandbrakeApplied);
            var access = car.GetComponent<VehicleInteractions>();
            Assert.AreEqual(1, access.AccessDoor(car.transform.TransformPoint(1.3f, 0, .1f)));
            Assert.AreEqual(0, access.AccessDoor(car.transform.TransformPoint(-1.3f, 0, .1f)));
            var hero = input.walker;
            hero.SetWalking(true, car.transform.TransformPoint(-1.5f, .03f, .05f));
            hero.transform.rotation = car.transform.rotation * Quaternion.Euler(0, 90, 0);
            hero.animator.Update(0);
            Physics.SyncTransforms();
            Assert.IsTrue(input.BeginEnterNearestVehicle(), input.Hint);
            var motion = hero.animator.GetComponent<MixamoCarEntry>();
            for (int i = 0; i < 600 && input.IsTransitioning; i++)
            {
                input.AdvanceDoorTransition(1f / 60);
                if (input.IsTransitioning) motion.ApplyEntryPose();
            }
            Assert.AreSame(car, input.vehicle);
            Vector3 Bone(HumanBodyBones id) => car.transform.InverseTransformPoint(hero.animator.GetBoneTransform(id).position);
            Debug.Log($"ZAZ fit hip {Bone(HumanBodyBones.Hips):F3} head {Bone(HumanBodyBones.Head):F3} wrist {Bone(HumanBodyBones.LeftHand):F3} ankle {Bone(HumanBodyBones.LeftFoot):F3}");
            Assert.That(Bone(HumanBodyBones.Hips).y, Is.InRange(.46f, .58f));
            Assert.That(Bone(HumanBodyBones.LeftFoot).y, Is.InRange(.35f, .415f));
            Assert.That(Bone(HumanBodyBones.RightFoot).z, Is.InRange(.36f, .455f));
            var controls = car.GetComponent<VehicleInteractions>();
            controls.StartEngineWithHeadlights();
            var sound = car.GetComponent<VehicleAudio>();
            Assert.IsTrue(car.GetComponentsInChildren<AudioSource>().Any(a => a.clip == sound.ignitionClip));
            car.AdvanceIgnition(sound.ignitionClip.length + .1f);
            Assert.IsTrue(car.EngineRunning);
            Assert.IsNotNull(sound.loadedEngine.clip);
            Assert.IsTrue(controls.ResolveHeadlights(false));
            car.GetComponent<VehicleEffects>().UpdateEffects(.05f);
            var beams = car.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam").ToArray();
            Assert.AreEqual(2, beams.Length);
            Assert.IsTrue(beams.All(l => l.enabled && l.intensity > 0));
            controls.SetHazards(true);
            controls.SetWindowsOpen(true);
            controls.SetVentsOpen(true);
            var initial = controls.windows[0].position.y;
            controls.Advance(.1f);
            Assert.IsTrue(controls.HazardLit);
            for (int i = 0; i < 8; i++) controls.Advance(.1f);
            Assert.Greater(initial - controls.windows[0].position.y, .33f);
            controls.CloseAll();
            Assert.IsTrue(input.ExitVehicle());
            var damage = car.GetComponent<VehicleDamage>();
            var side = model.Find("Glass_Quarter_L").GetComponent<Renderer>();
            for (int i = 0; i < damage.temperedShatterHits; i++)
                damage.HitGlassWithBullet(side, side.bounds.center, car.transform.right);
            yield return new WaitForSecondsRealtime(.4f);
            Assert.IsTrue(damage.IsGlassBroken(side));
            damage.Restore();
            Assert.IsTrue(side.enabled);
            Assert.IsFalse(damage.IsGlassBroken(side));
            input.enabled = false;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(12);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.IsTrue(car.wheels.All(w => w.isGrounded));
            var position = car.transform.position;
            car.SetEngineRunning(true);
            car.SetInput(1, 0, false);
            yield return new WaitForSecondsRealtime(2f);
            float travel = Vector3.Dot(car.transform.position - position, car.transform.forward);
            Debug.Log($"ZAZ 12 cm snow, 2 s: {travel:F2} m, {car.SpeedKph:F2} km/h, grip {car.wheels[2].forwardFriction.stiffness:F3}");
            Assert.Greater(travel, 1f);
            Assert.Less(car.wheels[2].forwardFriction.stiffness, .82f);
            car.SetInput(0, 0, true);
        }

        [UnityTest]
        public IEnumerator CityRoundTrip()
        {
            PlayerPrefs.DeleteKey(TestYard.Key);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return new WaitForSecondsRealtime(.7f);
            yield return VerifyCity();
            yield return new ExitPlayMode();
        }

        static IEnumerator VerifyCity()
        {
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var input = Object.FindFirstObjectByType<VehicleInput>();
            editor.SetPlacement(true);
            Assert.IsNotNull(Resources.Load<Texture2D>("ZAZ968MPreview"));
            const string key = "catalog:zaz968m";
            VehicleController[] Cars() => Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)
                .Where(c => c.transform.Find("ZAZ968M")).ToArray();
            editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(3, 0, 3), key);
            var first = Cars().Single();
            editor.SetSelectedPaint(2);
            editor.SetSelectedGrime(0);
            editor.SetSelectedVehicleSetup(false, 32, false);
            first.GetComponent<VehicleSnowCover>().SetInitialPercent(73);
            object Call(string method, params object[] args) => typeof(CourtyardObjectEditor).GetMethod(method, Hidden).Invoke(editor, args);
            Call("CopySelected");
            Assert.IsTrue((bool)Call("PasteAt", new Vector3(8, 0, 3)));
            var car = Cars().Single(c => c != first);
            var grime = car.GetComponent<VehicleGrime>();
            Assert.IsTrue(car.GetComponent<VehicleInteractions>().IsPanelOpen(5));
            Assert.AreEqual(73, car.GetComponent<VehicleSnowCover>().InitialPercent);
            Assert.AreEqual(0, grime.Percent);
            Assert.AreEqual(2, car.GetComponent<VehiclePaint>().colourIndex);
            editor.SetSelectedPaint(0);
            editor.SetSelectedVehicleSetup(false, 0, false);
            var prior = input.vehicle;
            input.vehicle = car;
            try
            {
                editor.SetSelectedGrime(100);
                editor.SetSelectedGrime(87);
                Assert.AreEqual(87, grime.Percent);
                var block = new MaterialPropertyBlock();
                car.transform.Find("ZAZ968M/Body").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(.87f, block.GetFloat("_RoadGrime"), .001f);
                car.transform.Find("ZAZ968M/Glass_Windshield").GetComponent<Renderer>().GetPropertyBlock(block, 0);
                Assert.AreEqual(.87f, block.GetFloat("_WindowGrime"), .001f);
                Call("Save");
                Assert.IsFalse((bool)Call("DeleteSelected"));
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(100, grime.Percent);
                Assert.AreEqual(0, first.GetComponent<VehicleGrime>().Percent);
                editor.SetSelectedGrime(68);
                Call("Save");
            }
            finally { input.vehicle = prior; }
            Assert.That(PlayerPrefs.GetString(TestYard.Key), Does.Contain(key));
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
            yield return new WaitForSecondsRealtime(.75f);
            var restored = Cars();
            Assert.AreEqual(2, restored.Length);
            Assert.IsTrue(restored.Single(c => c.GetComponent<VehiclePaint>().colourIndex == 2).GetComponent<VehicleInteractions>().IsPanelOpen(5));
            var copy = restored.Single(c => c.GetComponent<VehiclePaint>().colourIndex == 0);
            Assert.AreEqual(73, copy.GetComponent<VehicleSnowCover>().InitialPercent);
            Assert.IsFalse(copy.GetComponent<VehicleInteractions>().IsPanelOpen(5));
            var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
            foreach (var instance in restored) Assert.Contains(instance.GetComponent<VehicleEffects>(), weather.vehicleEffects);
            var beams = copy.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam").ToArray();
            Assert.AreEqual(2, beams.Length);
            var controls = copy.GetComponent<VehicleInteractions>();
            // This temporary scene only needs the beams. Leave the shared sky material untouched.
            weather.sky = null;
            controls.SetParkedHeadlights(true);
            weather.hour = 0;
            weather.ApplyLighting();
            Assert.IsTrue(beams.All(l => l.intensity > 0));
            var damage = copy.GetComponent<VehicleDamage>();
            var lens = copy.GetComponentsInChildren<Renderer>().First(r => r.name == "Headlight");
            Assert.IsTrue(damage.TryBreakHeadlightGlass(lens));
            weather.ApplyLighting();
            Assert.AreEqual(1, beams.Count(l => l.intensity > 0));
            damage.Restore();
            weather.ApplyLighting();
            Assert.IsTrue(beams.All(l => l.intensity > 0));
            controls.SetParkedHeadlights(false);
            weather.hour = 12;
            weather.ApplyLighting();
            Assert.IsTrue(beams.All(l => l.intensity == 0));
            Assert.AreEqual(0, restored.Single(c => c.GetComponent<VehiclePaint>().colourIndex == 2).GetComponent<VehicleGrime>().Percent);
            Assert.AreEqual(68, restored.Single(c => c.GetComponent<VehiclePaint>().colourIndex != 2).GetComponent<VehicleGrime>().Percent);
        }
    }
}
