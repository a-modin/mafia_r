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
    public sealed class Lc80Tests
    {
        const string Prefab = "Assets/Driving/Models/LC80/LC80 Parked.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static GameObject Spawn() => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));

        [Test]
        public void FactoryPaletteKeepsSavedIndicesAndRepaintsTheWholeTruck()
        {
            var car = Spawn();
            try
            {
                var paint = car.GetComponent<VehiclePaint>();
                var codes = new[] { "6M1", "045", "8K0", "3H4", "202", "1A6", "2AB", "2AC" };
                CollectionAssert.AreEqual(codes, paint.palette.Select(m => m.name.Split(' ')[0]));
                Assert.AreEqual(0, paint.palette[4].GetFloat("_Pearl"));
                var original = car.GetComponentsInChildren<MeshRenderer>(true)
                    .Select(r => (renderer: r, slots: r.sharedMaterials)).ToArray();
                var doors = car.GetComponent<VehicleInteractions>();
                doors.RestoreParkedPanels(63);
                foreach (var panel in doors.panels.Append(doors.lowerTailgate))
                    Assert.IsTrue(panel.GetComponentsInChildren<MeshRenderer>(true)
                        .Any(r => r.sharedMaterials.Any(m => paint.palette.Contains(m))), panel.name);
                for (int i = 0; i < codes.Length; i++)
                {
                    paint.Apply(i);
                    var current = paint.palette[i];
                    Assert.AreEqual(i >= 6, current.IsKeywordEnabled("_SIDE_LIVERY"));
                    if (i >= 6)
                    {
                        Assert.Greater(current.GetVector("_LowerBody").x, 0);
                        Assert.AreEqual(paint.palette[5].color, current.GetColor("_StripeColor"));
                    }
                    foreach (var (renderer, slots) in original)
                    {
                        var changed = renderer.sharedMaterials;
                        for (int j = 0; j < slots.Length; j++)
                            Assert.AreSame(paint.palette.Contains(slots[j]) ? current : slots[j], changed[j], renderer.name);
                    }
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void PanelsWheelsLampsAndSoundAreIndependent()
        {
            var a = Spawn();
            var b = Spawn();
            try
            {
                var car = a.GetComponent<VehicleController>();
                var audio = a.GetComponent<VehicleAudio>();
                Assert.AreEqual("LC80 Engine", audio.engineBank.name);
                Assert.AreEqual("1HDFTStart", audio.ignitionClip.name);
                Assert.IsTrue(car.allWheelDrive);
                var panel = car.GetComponent<VehicleInteractions>();
                Assert.IsFalse(panel.rearEngine);
                Assert.AreEqual(6, panel.panels.Length);
                Assert.IsTrue(panel.panels.All(t => t));
                Assert.IsEmpty(panel.vents);
                Assert.AreEqual(4, panel.windows.Length);
                Assert.AreEqual(6, panel.indicatorLenses.Length);
                panel.RestoreParkedPanels(63);
                foreach (int i in new[] { 0, 1, 2, 3, 4, 5 })
                {
                    Assert.IsTrue(panel.IsPanelOpen(i));
                    Assert.Greater(Quaternion.Angle(Quaternion.identity, panel.panels[i].localRotation), 55f);
                }
                Assert.That(panel.lowerTailgate.forward.y, Is.GreaterThan(.98f));
                Assert.That(panel.panels[5].forward.y, Is.LessThan(-.98f));
                panel.RestoreParkedPanels(0);
                Assert.That(Quaternion.Angle(Quaternion.identity, panel.lowerTailgate.localRotation), Is.LessThan(.01f));
                var views = a.GetComponent<VehicleVisuals>();
                for (int i = 0; i < 4; i++)
                {
                    var hub = views.visuals[i];
                    Assert.AreSame(car.wheels[i], views.wheels[i]);
                    Assert.AreEqual(i < 2 ? 1.425f : -1.425f, hub.localPosition.z, .001f);
                    Assert.AreEqual(i < 2 ? .7975f : .80f, Mathf.Abs(hub.localPosition.x), .001f);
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
                car.GetComponent<VehicleController>().InstallPlates();
                var panel = car.transform.Find("LC80/Bumper_" + (sign > 0 ? "Front" : "Rear")).GetComponent<MeshFilter>();
                var original = panel.sharedMesh.vertices;
                var lenses = car.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == (sign > 0 ? "Headlight" : "Tail light")).ToArray();
                var struck = lenses.Single(r => car.transform.InverseTransformPoint(r.bounds.center).x * side > 0);
                var other = lenses.Single(r => r != struck);
                var rest = struck.transform.localPosition;
                var p = car.transform.TransformPoint(.74f * side, .785f, sign > 0 ? 2.22f : -2.52f);
                damage.ApplyImpact(p, -sign * car.transform.forward, 13f);
                float Shift() => panel.sharedMesh.vertices.Select((v, i) => (original[i] - v).magnitude).Max();
                float dent = Shift();
                Debug.Log($"LC80 bumper {sign}/{side} displacement {dent:F3} m");
                Assert.Greater(dent, .06f);
                Assert.IsTrue(damage.IsLampBroken(struck));
                Assert.IsFalse(damage.IsLampBroken(other));
                Assert.IsFalse(struck.enabled);
                if (sign > 0) Assert.Greater(Vector3.Distance(struck.transform.localPosition, rest), .04f);
                var sheet = car.transform.Find(sign > 0 ? "LC80/Plate_Frame_Front/Front registration"
                    : "LC80/Tailgate/Plate_Frame_Rear/Rear registration");
                var support = sign > 0 ? panel : car.transform.Find("LC80/Tailgate").GetComponent<MeshFilter>();
                var toPlate = sheet.worldToLocalMatrix * support.transform.localToWorldMatrix;
                foreach (var vertex in support.sharedMesh.vertices)
                {
                    var local = toPlate.MultiplyPoint3x4(vertex);
                    if (Mathf.Abs(local.x) < .5f && Mathf.Abs(local.y) < .5f)
                        Assert.Greater(local.z, 0f, "Mounting panel crossed registration");
                }
                damage.ApplyImpact(p, -sign * car.transform.forward, 9f);
                Assert.GreaterOrEqual(Shift(), dent - .001f);
                damage.Restore();
                Assert.Less(Shift(), .0001f);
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
            ground.transform.localScale = new Vector3(500, 1, 16000);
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
                Debug.Log($"LC80 road body offset {car.transform.position.y:F3} m");
                car.SetInput(1, 0, false);
                float t60 = 0, t100 = 0;
                bool awd = false;
                for (float t = dt; t < 115; t += dt)
                {
                    Step();
                    if (t < 1 && car.wheels.All(w => w.motorTorque > 100)) awd = true;
                    if (t60 == 0 && car.SpeedKph >= 60) t60 = t;
                    if (t100 == 0 && car.SpeedKph >= 100) t100 = t;
                }
                Assert.IsTrue(awd, "All four wheels receive torque");
                float top = car.SpeedKph;
                car.SetInput(0, 0, false);
                Run(5);
                Debug.Log($"LC80 road 0-60 {t60:F2}, 0-100 {t100:F2}, max {top:F2}, coast 5 s {car.SpeedKph:F2}");
                car.SetInput(0, 0, false, false, 1);
                for (int i = 0; i < 800 && car.SpeedKph > 80; i++) Step();
                var lights = car.GetComponent<VehicleEffects>();
                lights.UpdateEffects(.1f);
                Assert.AreEqual(2, lights.brakeLights.Length);
                Assert.IsTrue(lights.brakeLights.All(l => l.enabled && l.intensity > 2f));
                Assert.IsTrue(lights.reverseLights.All(l => l.intensity == 0));
                float start = car.transform.position.z;
                for (int i = 0; i < 800 && car.SpeedKph > 1; i++) Step();
                float stop = car.transform.position.z - start;
                car.SetInput(-1, 0, false);
                Run(7);
                Debug.Log($"LC80 80-0 {stop:F2} m, reverse {car.ForwardSpeed * 3.6f:F2} km/h");
                Assert.Less(car.ForwardSpeed, -2f);
                lights.UpdateEffects(.1f);
                Assert.AreEqual(2, lights.reverseLights.Length);
                Assert.IsTrue(lights.reverseLights.All(l => l.enabled && l.intensity > 0));
                car.SetInput(1, 1, false);
                Run(4);
                float turn = Quaternion.Angle(car.transform.rotation, Quaternion.identity);
                Debug.Log($"LC80 turn after reverse and 4 s at full lock: {turn:F2} degrees");
                Assert.Greater(turn, 25);
                Assert.IsTrue(car.wheels.Any(w => w.motorTorque > 0));
                car.SetEngineRunning(false);
                Assert.IsTrue(car.wheels.All(w => w.motorTorque == 0f));
                Assert.That(t100, Is.InRange(11, 15));
                Assert.That(top, Is.InRange(162, 171));
            }
            finally
            {
                Object.DestroyImmediate(car.gameObject);
                Object.DestroyImmediate(ground);
                Physics.simulationMode = previous;
            }
        }

        [UnityTest]
        public IEnumerator ThinSnowClearsMetalBeforePatchMask()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return ThinSnowChecks.Verify("LC80",
                ("Hood", "Hood", -710, 710, 770, 2110),
                // The raised rails are part of Body. Check the crown and each gutter separately.
                ("Body", "Body", -610, 610, -2140, 170),
                ("Body", "Body", 660, 760, -2140, 145),
                ("Body", "Body", -760, -660, -2140, 145),
                ("Glass_Sunroof", "Body", -370, 370, -570, -20),
                ("Body", "Fender 1", 725, 885, 725, 2055),
                ("Body", "Fender -1", -885, -725, 725, 2055),
                ("Glass_Windshield", "Glass_Windshield", -730, 730, 175, 740),
                ("Glass_Rear", "Glass_Rear", -625, 625, -2400, -2210));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ParkedDetailAndEngine()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.transform.Find("LC80"));
            var controls = car.GetComponent<VehicleInteractions>();
            var engine = car.transform.Find("LC80/EngineBay").GetComponent<MeshRenderer>();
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
                Debug.Log($"LC80 {mode}: {Count(false)} + snow {Count(true)}, engine {engine.enabled}/{engine.forceRenderingOff}");
                Assert.AreEqual(full, engine.enabled && !engine.forceRenderingOff);
                Assert.That(Count(false), Is.InRange(10000, full ? 75000 : 30000));
                Assert.That(Count(true), Is.InRange(100, full ? 5000 : 2500));
            }
            controls.SetPanelProgress(4, 1);
            yield return null;
            Debug.Log($"LC80 Low with bonnet open: {Count(false)} + snow {Count(true)}");
            Assert.IsTrue(engine.enabled && !engine.forceRenderingOff);
            controls.SetPanelProgress(4, 0);
            yield return null;
            Assert.IsTrue(engine.forceRenderingOff);
            var hood = controls.panels[4];
            var damage = car.GetComponent<VehicleDamage>();
            damage.wheelBreakChance = 0;
            damage.ApplyImpact(car.transform.TransformPoint(-.48f, 1.09f, 2.12f), -car.transform.forward, 10f);
            yield return null;
            Debug.Log($"LC80 Low with front damage: {Count(false)} + snow {Count(true)}");
            Assert.IsTrue(engine.enabled && !engine.forceRenderingOff);
            damage.Restore();
            yield return null;
            Assert.IsTrue(engine.forceRenderingOff);
            var parent = hood.parent;
            hood.SetParent(null, true);
            yield return null;
            Debug.Log($"LC80 Low without bonnet: {Count(false)} + snow {Count(true)}");
            Assert.IsTrue(engine.enabled && !engine.forceRenderingOff);
            hood.SetParent(parent, true);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [Test]
        public void SeparateTyreDeflatesExposesRimAndRepairs()
        {
            var root = Spawn();
            var shooter = new GameObject("LC80 test");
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
                var ray = new Ray(hub.position + Vector3.left + Vector3.forward * .32f, Vector3.right);
                var shot = new BulletTrace().Sweep(ray, 1.5f, shooter.transform).First();
                Assert.AreEqual(tire.transform, shot.Target);
                Assert.IsTrue(shot.TryPunctureTyre());
                var flat = view.PunctureAt(0);
                flat.Advance(3);
                flat.Contact(new WheelHit { forwardDir = Vector3.forward }, Vector3.forward * 12, 11);
                Assert.IsTrue(flat.OnRim);
                Assert.AreSame(rim, hub.GetComponent<MeshFilter>().sharedMesh);
                Assert.Less(car.wheels[0].radius, .25f);
                Assert.AreEqual(0, tire.sharedMesh.triangles.Length);
                root.GetComponent<VehicleDamage>().Restore();
                Assert.AreSame(original, tire.sharedMesh);
                Assert.AreEqual(.3957f, car.wheels[0].radius, .001f);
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
            var bumper = car.transform.Find("LC80/Bumper_Front").GetComponent<MeshFilter>();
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
            Debug.Log($"LC80 post speed {impact:F2} m/s, dent {Dent():F3} m, z={car.transform.position.z:F2}, {car.wheels.Count(w => w.isGrounded)} wheels on road");
            Assert.Greater(impact, 7f);
            Assert.Greater(Dent(), .05f);
            // A front-mounted diesel takes the load of this centre strike.
            Assert.AreEqual(EngineFault.Worn, car.Fault);
            Assert.IsTrue(car.EngineRunning);
            Assert.IsTrue(car.wheels.All(w => w.GetGroundHit(out var hit) && hit.collider.gameObject == floor));
            float z = car.transform.position.z;
            car.SetInput(-1, 0, false);
            yield return new WaitForSecondsRealtime(1.7f);
            Assert.Less(car.transform.position.z, z - 1);
            damage.Restore();
            Assert.Less(Dent(), .0001f);
            Assert.AreEqual(EngineFault.None, car.Fault);
            for (int i = 0; i < 7; i++)
                damage.HitByBullet(car.transform.TransformPoint(0, .84f, -2.5f), car.transform.forward);
            Assert.AreEqual(EngineFault.None, car.Fault);
            for (int i = 0; i < 8; i++)
                damage.HitByBullet(car.transform.TransformPoint(0, .815f, 2.18f), -car.transform.forward);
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
        public IEnumerator ViewerCanSelectLc80()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.ViewerPath);
            yield return new EnterPlayMode();
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            var entry = viewer.entries.Single(e => e.label.Contains("Toyota Land Cruiser 80"));
            Assert.AreEqual("Автомобили", entry.category);
            viewer.Select(System.Array.IndexOf(viewer.entries, entry));
            yield return null;
            Assert.IsTrue(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Any(r => r.name == "Body" && r.transform.parent.name == "LC80"));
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
            var car = input.vehicles.Single(c => c.transform.Find("LC80"));
            var model = car.transform.Find("LC80");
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
            Debug.Log($"LC80 fit hip {Bone(HumanBodyBones.Hips):F3} head {Bone(HumanBodyBones.Head):F3} wrist {Bone(HumanBodyBones.LeftHand):F3} ankle {Bone(HumanBodyBones.LeftFoot):F3}");
            Assert.That(Bone(HumanBodyBones.Hips).y, Is.InRange(.8f, .88f));
            Assert.That(Bone(HumanBodyBones.LeftFoot).y, Is.InRange(.63f, .75f));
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
            car.GetComponent<VehicleGrime>().Tinting = new VehicleWindowTint { front = 63, rear = 98 };
            controls.SetWindowsOpen(true);
            Assert.IsTrue(controls.WindowsOpen);
            var initial = controls.windows[0].position.y;
            controls.Advance(.1f);
            Assert.IsTrue(controls.HazardLit);
            for (int i = 0; i < 8; i++) controls.Advance(.1f);
            Assert.Greater(initial - controls.windows[0].position.y, .41f);
            var glassBlock = new MaterialPropertyBlock();
            model.Find("Door_Front_L/Glass_Door_FL").GetComponent<Renderer>().GetPropertyBlock(glassBlock, 0);
            Assert.AreEqual(.63f, glassBlock.GetFloat("_WindowTint"), .001f);
            model.Find("Door_Rear_L/Glass_Door_RL").GetComponent<Renderer>().GetPropertyBlock(glassBlock, 0);
            Assert.AreEqual(.98f, glassBlock.GetFloat("_WindowTint"), .001f);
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
            Debug.Log($"LC80 12 cm snow, 2 s: {travel:F2} m, {car.SpeedKph:F2} km/h, grip {car.wheels[2].forwardFriction.stiffness:F3}");
            Assert.Greater(travel, 1f);
            Assert.Less(car.wheels[2].forwardFriction.stiffness, .86f);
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
            Assert.IsNotNull(Resources.Load<Texture2D>("LC80Preview"));
            const string key = "catalog:lc80";
            VehicleController[] Cars() => Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)
                .Where(c => c.transform.Find("LC80")).ToArray();
            editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(3, 0, 3), key);
            var first = Cars().Single();
            editor.SetSelectedPaint(2);
            editor.SetSelectedGrime(0);
            editor.SetSelectedVehicleSetup(false, 32, false);
            first.GetComponent<VehicleSnowCover>().SetInitialPercent(73);
            object Call(string method, params object[] args) => typeof(CourtyardObjectEditor).GetMethod(method, Hidden).Invoke(editor, args);
            var initial = new VehicleWindowTint { rear = 84, front = 36, windshield = 15 };
            var updated = new VehicleWindowTint { rear = 92, front = 41, windshield = 21 };
            editor.SetSelectedTint(initial);
            Call("CopySelected");
            Assert.IsTrue((bool)Call("PasteAt", new Vector3(8, 0, 3)));
            var car = Cars().Single(c => c != first);
            var grime = car.GetComponent<VehicleGrime>();
            Assert.IsTrue(car.GetComponent<VehicleInteractions>().IsPanelOpen(5));
            Assert.AreEqual(73, car.GetComponent<VehicleSnowCover>().InitialPercent);
            Assert.AreEqual(0, grime.Percent);
            Assert.AreEqual(2, car.GetComponent<VehiclePaint>().colourIndex);
            Assert.AreEqual(initial, grime.Tinting);
            editor.SetSelectedPaint(4);
            editor.SetSelectedVehicleSetup(false, 0, false);
            var prior = input.vehicle;
            input.vehicle = car;
            try
            {
                editor.SetSelectedTint(updated);
                Assert.AreEqual(updated, grime.Tinting);
                Assert.AreEqual(initial, first.GetComponent<VehicleGrime>().Tinting);
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(initial, grime.Tinting);
                editor.SetSelectedTint(updated);
                editor.SetSelectedGrime(100);
                editor.SetSelectedGrime(87);
                Assert.AreEqual(87, grime.Percent);
                var block = new MaterialPropertyBlock();
                car.transform.Find("LC80/Body").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(.87f, block.GetFloat("_RoadGrime"), .001f);
                car.transform.Find("LC80/Glass_Windshield").GetComponent<Renderer>().GetPropertyBlock(block, 0);
                Assert.AreEqual(.87f, block.GetFloat("_WindowGrime"), .001f);
                Assert.AreEqual(.21f, block.GetFloat("_WindowTint"), .001f);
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
            var copy = restored.Single(c => c.GetComponent<VehiclePaint>().colourIndex == 4);
            Assert.AreEqual(updated, copy.GetComponent<VehicleGrime>().Tinting);
            Assert.AreEqual(initial, restored.Single(c => c != copy).GetComponent<VehicleGrime>().Tinting);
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
