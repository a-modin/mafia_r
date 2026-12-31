using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class BmwE34Tests
    {
        const string Prefab = "Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab";

        [Test]
        public void NarrowCentreImpactFoldsBothGrillesAndBumperAndRepairResetsThem()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                var model = car.transform.Find("BMW_E34");
                var panels = new[] { "Kidney_L", "Kidney_R", "Grille_Carrier", "Bumper_Front", "Bumper_Front/Intake_Lower" }
                    .Select(path => model.Find(path).GetComponent<MeshFilter>()).ToArray();
                var rest = panels.ToDictionary(p => p, p => p.sharedMesh.vertices);
                var lenses = model.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight").ToArray();
                float Dent(MeshFilter p) => p.sharedMesh.vertices.Select((v, i) =>
                    -p.transform.TransformVector(v - rest[p][i]).z).Max();
                var point = new Vector3(0, .45f, 2.35f);
                damage.ApplyImpact(point, Vector3.back, 4f);
                Assert.That(Dent(panels[3]), Is.InRange(.001f, .02f));
                Assert.IsTrue(lenses.All(l => l.enabled && !damage.IsLampBroken(l)));

                damage.ApplyImpact(point, Vector3.back, 16f);
                foreach (var panel in panels) Assert.Greater(Dent(panel), .19f, panel.name);
                foreach (var lens in lenses)
                    Assert.AreEqual(Mathf.Abs(lens.transform.position.x) < .45f, damage.IsLampBroken(lens));
                damage.Restore();
                foreach (var panel in panels) CollectionAssert.AreEqual(rest[panel], panel.sharedMesh.vertices, panel.name);
                Assert.IsTrue(lenses.All(l => l.enabled && !damage.IsLampBroken(l)));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase(-1, "L")]
        [TestCase(1, "R")]
        public void CornerHitMovesTheWholeLampAndOnlyBreaksTheStruckSide(int side, string suffix)
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab),
                new Vector3(5, 0, 7), Quaternion.Euler(0, 39, 0));
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                var model = car.transform.Find("BMW_E34");
                var lamps = model.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight")
                    .OrderByDescending(l => side * model.InverseTransformPoint(l.transform.position).x).ToArray();
                var lens = lamps[0].transform;
                var beam = car.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam")
                    .OrderBy(l => Vector3.Distance(l.transform.position, lens.position)).First();
                beam.enabled = true;
                var parts = new[] { "Optic_Low_", "Bezel_Low_", "Reflector_Low_" }
                    .Select(n => model.Find(n + suffix)).Append(beam.transform).ToArray();
                var offsets = parts.ToDictionary(p => p, p => lens.InverseTransformPoint(p.position));
                var fog = model.Find("Bumper_Front/Lens_Fog_" + suffix).GetComponent<Renderer>();
                var turn = model.Find("PositionLamp_" + suffix).GetComponent<Renderer>();
                var rest = parts.Concat(lamps.Select(l => l.transform)).Append(turn.transform).Append(fog.transform)
                    .ToDictionary(t => t, t => (t.localPosition, t.localRotation));
                float Retreat(Transform t) => Vector3.Dot(t.parent.TransformPoint(rest[t].localPosition) - t.position, car.transform.forward);
                float last = 0;
                for (int i = 0; i < 2; i++)
                {
                    damage.ApplyImpact(car.transform.TransformPoint(.53f * side, .58f, 2.32f), -car.transform.forward, 15f);
                    Assert.Greater(Retreat(lens), last + .05f);
                    last = Retreat(lens);
                    Assert.IsTrue(lamps.Take(2).All(l => damage.IsLampBroken(l) && !l.enabled));
                    Assert.IsTrue(lamps.Skip(2).All(l => !damage.IsLampBroken(l) && l.enabled && Mathf.Abs(Retreat(l.transform)) < .001f));
                    Assert.IsFalse(beam.enabled || fog.enabled || turn.enabled);
                    Assert.Greater(Retreat(fog.transform), .12f);
                    foreach (var part in parts)
                        Assert.Less(Vector3.Distance(offsets[part], lens.InverseTransformPoint(part.position)), .0001f, part.name);
                }
                damage.Restore();
                Assert.IsTrue(beam.enabled && turn.enabled && fog.enabled);
                foreach (var t in parts.Append(lens).Append(turn.transform).Append(fog.transform))
                {
                    Assert.AreEqual(rest[t].localPosition, t.localPosition, t.name);
                    Assert.Less(Quaternion.Angle(rest[t].localRotation, t.localRotation), .1f, t.name);
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase(-1, "L")]
        [TestCase(1, "R")]
        public void RearCornerCrushCarriesBothLampBanksAndKeepsTheFarSideIntact(int side, string suffix)
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab),
                new Vector3(3, 0, 9), Quaternion.Euler(0, 46, 0));
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                var model = car.transform.Find("BMW_E34");
                var panels = new[] { "Bumper_Rear", "Trunk", "Trunk/Trunk_Inner", "Tail_Filler_" + suffix,
                    "Reflector_Stop_" + suffix, "Optic_FogRear_" + suffix, "Reflector_TurnRear_" + suffix,
                    "Trunk/Reflector_Tail_" + suffix, "Trunk/Optic_Reverse_" + suffix }
                    .Select(n => model.Find(n).GetComponent<MeshFilter>()).ToArray();
                var rest = panels.ToDictionary(p => p, p => p.sharedMesh.vertices);
                var lights = model.GetComponentsInChildren<Renderer>().Where(r =>
                    r.name is "Tail light" or "Reverse light" || r.name.StartsWith("TailLamp_") ||
                    r.name.StartsWith("RearIndicator_")).ToArray();
                Assert.AreEqual(10, lights.Length);
                bool Near(Component t) => model.InverseTransformPoint(t.transform.position).x * side > 0;
                var glow = car.GetComponentsInChildren<Light>().Where(l =>
                    l.name is "Brake glow" or "Reverse glow" or "Rear indicator glow").ToArray();
                var starts = glow.ToDictionary(l => l, l => l.transform.localPosition);
                foreach (var light in glow) light.enabled = true;
                void Strike(float speed) => damage.ApplyImpact(car.transform.TransformPoint(.56f * side, .5f, -2.35f),
                    car.transform.forward, speed);
                Strike(4f);
                Assert.IsTrue(lights.All(l => l.enabled));
                Strike(15f);
                foreach (var panel in panels)
                {
                    var shift = panel.sharedMesh.vertices.Select((v, i) =>
                        Vector3.Dot(panel.transform.TransformVector(v - rest[panel][i]), car.transform.forward));
                    Assert.Greater(shift.Max(), .18f, panel.name);
                    Assert.IsTrue(panel.GetComponent<Renderer>().enabled, panel.name);
                }
                foreach (var lens in lights) Assert.AreEqual(!Near(lens), lens.enabled, lens.name);
                Assert.AreEqual(6, glow.Length);
                foreach (var light in glow)
                {
                    Assert.AreEqual(!Near(light), light.enabled, light.name);
                    if (Near(light)) Assert.Greater(light.transform.localPosition.z - starts[light].z, .15f);
                }
                damage.Restore();
                foreach (var panel in panels) CollectionAssert.AreEqual(rest[panel], panel.sharedMesh.vertices, panel.name);
                Assert.IsTrue(lights.All(l => l.enabled));
                Assert.IsTrue(glow.All(l => l.enabled && l.transform.localPosition == starts[l]));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [UnityTest]
        public IEnumerator DislodgedTrunkKeepsItsBrokenLensesAndRepairsWithTheCar()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            yield return CheckTrunkAfterImpact();
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckTrunkAfterImpact()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab),
                new Vector3(0, 100, 0), Quaternion.identity);
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                var trunk = car.transform.Find("BMW_E34/Trunk");
                var bumper = car.transform.Find("BMW_E34/Bumper_Rear").GetComponent<MeshFilter>();
                var rest = bumper.sharedMesh.vertices;
                void Hit(float x) => damage.ApplyImpact(car.transform.TransformPoint(x, .55f, -2.35f),
                    car.transform.forward, 17f);
                Hit(.24f);
                yield return null;
                yield return null;
                var lid = Object.FindObjectsByType<PhysicalLid>(FindObjectsSortMode.None).Single(l =>
                    l.TryGetComponent<HingeJoint>(out var joint) && joint.connectedBody == car.GetComponent<Rigidbody>());
                Assert.IsFalse(trunk.gameObject.activeSelf);
                Assert.Greater(bumper.sharedMesh.vertices.Select((v, i) =>
                    bumper.transform.TransformVector(v - rest[i]).magnitude).Max(), .26f);
                Renderer LightOnLid(string side) => lid.transform.Find("TailLamp_" + side).GetComponent<Renderer>();
                Assert.IsFalse(LightOnLid("R").enabled);
                Assert.IsTrue(LightOnLid("L").enabled);
                Hit(-.47f);
                yield return null;
                yield return null;
                Assert.IsFalse(LightOnLid("L").enabled);
                damage.Restore();
                Assert.IsTrue(trunk.gameObject.activeSelf && trunk.Find("Plate_Frame_Rear"));
                Assert.IsFalse(lid.gameObject.activeSelf);
                Assert.IsTrue(trunk.Find("TailLamp_R").GetComponent<Renderer>().enabled);
            }
            finally { Object.Destroy(car); }
        }

        [Test]
        public void SedanHasFactoryPaintAndSixCylinderBank()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var controller = prefab.GetComponent<VehicleController>();
            Assert.IsFalse(controller.frontWheelDrive);
            Assert.AreEqual(1480, controller.body.mass);
            Assert.AreEqual(230, controller.maxSpeedKph);
            var paint = prefab.GetComponent<VehiclePaint>();
            Assert.AreEqual("086 Schwarz", paint.ColourName);
            Assert.IsTrue(paint.palette.All(m => m.HasProperty("_RoadGrime")));
            var audio = prefab.GetComponent<VehicleAudio>();
            Assert.AreEqual("M50B25Start", audio.ignitionClip.name);
            Assert.AreEqual(48, audio.engineBank.Count);
            Assert.AreEqual(48, Enumerable.Range(0, 48).Select(audio.engineBank.Loop).Distinct().Count());
            var mapped = Resources.Load<VehicleLodCatalog>("VehicleLodCatalog").entries.Select(e => e.source).ToHashSet();
            foreach (string part in new[] { "Body", "Trunk", "Hood", "WheelFront_L", "Door_Front_L", "Body/Снег · Body" })
                Assert.IsTrue(mapped.Contains(prefab.transform.Find("BMW_E34/" + part).GetComponent<MeshFilter>().sharedMesh), part);
        }

        [Test]
        public void RearTrimFacesIntoTheCabinAndOpenBoot()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("BMW_E34");
            void Check(string part, Vector3 start, Vector3 end)
            {
                var panel = model.Find(part);
                var mesh = panel.GetComponent<MeshFilter>().sharedMesh;
                var points = mesh.vertices.Select(v => model.InverseTransformPoint(panel.TransformPoint(v))).ToArray();
                var indices = mesh.triangles;
                var ray = new Ray(start, end - start);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var b = points[indices[i + 1]];
                    var c = points[indices[i + 2]];
                    var plane = new Plane(a, b, c);
                    if (Vector3.Dot(ray.direction, plane.normal) >= 0 ||
                        !plane.Raycast(ray, out float distance) || distance > (end - start).magnitude) continue;
                    var p = ray.GetPoint(distance);
                    bool Inside(Vector3 u, Vector3 v) =>
                        Vector3.Dot(plane.normal, Vector3.Cross(v - u, p - u)) >= -1e-6f;
                    if (Inside(a, b) && Inside(b, c) && Inside(c, a)) return;
                }
                Assert.Fail($"Gap in {part} from {start} to {end}");
            }
            foreach (int side in new[] { -1, 1 })
            {
                Check("Cabin_Liner", new Vector3(0, .73f, -.65f), new Vector3(side * .87f, .73f, -1.12f));
                Check("Cabin_Liner", new Vector3(0, 1.11f, -1.2f), new Vector3(side * .86f, 1.11f, -1.2f));
                Check("Boot_Jamb", new Vector3(side * .59f, .86f, -2.31f), new Vector3(side * .59f, .86f, -2.05f));
                Check("Boot_Jamb", new Vector3(side * .63f, 1.05f, -1.92f), new Vector3(side * .63f, .85f, -1.92f));
            }
        }

        [Test]
        public void HeadlightGlassAndTyreSidewallsUseTheIntendedSurfaces()
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var lenses = car.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Headlight").ToArray();
            Assert.AreEqual(4, lenses.Length);
            foreach (var lens in lenses)
            {
                var glass = lens.sharedMaterial;
                Assert.AreEqual("Driving/Fluted headlight glass", glass.shader.name);
                Assert.AreEqual("Transparent", glass.GetTag("RenderType", false));
                Assert.That(glass.color.a, Is.InRange(.3f, .4f));
                Assert.IsTrue(glass.HasProperty("_EmissionColor"));
            }
            foreach (var wheel in car.GetComponent<VehicleVisuals>().visuals)
            {
                var mesh = wheel.GetComponent<MeshFilter>().sharedMesh;
                var points = mesh.vertices;
                var normals = mesh.normals;
                var rubber = mesh.GetTriangles(0).Distinct().ToArray();
                float Radius(int i) => new Vector2(points[i].y, points[i].z).magnitude;
                Assert.That(rubber.Min(Radius), Is.InRange(.197f, .198f), wheel.name);
                foreach (var i in rubber.Where(i => Radius(i) > .23f && Radius(i) < .28f))
                    Assert.Greater(normals[i].x * Mathf.Sign(points[i].x), .9f, wheel.name);
            }
        }

        [Test]
        public void OpenCompartmentsHaveFloorsAndClearOpenings()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).transform.Find("BMW_E34");
            Assert.IsNull(model.Find("Lamp_Panel_Rear"));
            var catalog = Resources.Load<VehicleLodCatalog>("VehicleLodCatalog");
            Assert.Contains(model.Find("BayAccessories").GetComponent<MeshFilter>().sharedMesh, catalog.underHood);
            foreach (var name in new[] { "Boot_Liner", "EngineBay" })
            {
                var part = model.Find(name);
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var points = mesh.vertices.Select(v => model.InverseTransformPoint(part.TransformPoint(v))).ToArray();
                var triangles = mesh.triangles;
                float Floor(float x, float z)
                {
                    // The front half of the boot extends underneath the rear parcel shelf.
                    float y = name == "Boot_Liner" && z > -1.8f ? .8f : 1f;
                    var ray = new Ray(new Vector3(x, y, z), Vector3.down);
                    float height = -1;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        var a = points[triangles[i]];
                        var b = points[triangles[i + 1]];
                        var c = points[triangles[i + 2]];
                        var plane = new Plane(a, b, c);
                        if (plane.normal.y <= 0 || !plane.Raycast(ray, out float t)) continue;
                        var p = ray.GetPoint(t);
                        bool Inside(Vector3 u, Vector3 v) =>
                            Vector3.Dot(plane.normal, Vector3.Cross(v - u, p - u)) >= -1e-6f;
                        if (Inside(a, b) && Inside(b, c) && Inside(c, a)) height = Mathf.Max(height, p.y);
                    }
                    return height;
                }
                foreach (float x in new[] { -.38f, 0, .38f })
                foreach (float z in new[] { 1.32f, 1.61f, 1.95f })
                    if (name == "Boot_Liner") Assert.That(Floor(x, -z), Is.InRange(.39f, .43f));
                    else Assert.That(Floor(x, z), Is.InRange(.24f, .29f));
            }
        }

        [UnityTest]
        public IEnumerator OccupiedCarGrimeCanBeSavedAndUndone()
        {
            PlayerPrefs.DeleteKey(TestYard.Key);
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            editor.SetPlacement(true);
            editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(3, 0, 3), "catalog:bmw-e34");
            var car = Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)
                .Single(c => c.transform.Find("BMW_E34"));
            var grime = car.GetComponent<VehicleGrime>();
            int previous = grime.Percent;
            var original = driver.vehicle;
            driver.vehicle = car;
            try
            {
                editor.SetSelectedGrime(87);
                Assert.AreEqual(87, grime.Percent);
                var block = new MaterialPropertyBlock();
                car.transform.Find("BMW_E34/Body").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(.87f, block.GetFloat("_RoadGrime"), .001f);
                car.transform.Find("BMW_E34/Glass_Windshield").GetComponent<Renderer>().GetPropertyBlock(block, 0);
                Assert.AreEqual(.87f, block.GetFloat("_WindowGrime"), .001f);

                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                object Call(string method) => typeof(CourtyardObjectEditor).GetMethod(method, Hidden).Invoke(editor, null);
                Call("Save");
                StringAssert.Contains("\"grimePercent\":87", PlayerPrefs.GetString(TestYard.Key));
                Assert.IsFalse((bool)Call("DeleteSelected"));
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(previous, grime.Percent);
                Assert.AreSame(car, driver.vehicle);
            }
            finally { driver.vehicle = original; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CityCarLightsSnowAndDamage()
        {
            PlayerPrefs.SetString(TestYard.Key, Resources.Load<TextAsset>("DefaultCity").text);
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            for (int i = 0; i < 10; i++) yield return null;
            var car = Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)
                .Single(c => c.transform.Find("BMW_E34"));
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var model = car.transform.Find("BMW_E34");
            var beams = car.GetComponentsInChildren<Light>().Where(l => l.name == "Headlight beam").ToArray();
            var cap = car.GetComponent<VehicleSnowCover>();
            var lamps = car.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight").ToArray();
            var damage = car.GetComponent<VehicleDamage>();
            var block = new MaterialPropertyBlock();
            lamps[0].GetPropertyBlock(block);
            Debug.Log($"E34: at {car.transform.position} walker {driver.walker.transform.position} beams {beams[0].intensity} glow {block.GetColor("_EmissionColor")} cover {cap.InitialPercent}");
            Assert.Contains(car, driver.vehicles);
            Assert.Less(Vector3.Distance(car.transform.position, driver.walker.transform.position), 2.8f);
            Assert.AreEqual("086 Schwarz", car.GetComponent<VehiclePaint>().ColourName);
            Assert.AreEqual(30, car.GetComponent<VehicleGrime>().Percent);
            Assert.AreEqual(65, cap.InitialPercent);
            Assert.IsTrue(model.Find("Body/Снег · Body").GetComponent<Renderer>().enabled);
            Assert.IsTrue(car.EngineRunning);
            Assert.AreEqual(4, beams.Length);
            Assert.AreEqual(4, lamps.Length);
            Assert.IsTrue(beams.All(l => l.enabled && l.intensity > 0));
            Assert.Greater(block.GetColor("_EmissionColor").maxColorComponent, 0);
            var signals = car.GetComponent<VehicleInteractions>();
            Assert.AreEqual(4, signals.indicatorLenses.Length);
            signals.SetHazards(true);
            signals.Advance(.1f);
            foreach (var lens in signals.indicatorLenses)
            {
                var amber = lens.sharedMaterial;
                Assert.AreEqual("Driving/Amber indicator", amber.shader.name);
                Assert.That(amber.color.r, Is.GreaterThan(.9f));
                Assert.That(amber.color.g, Is.InRange(.35f, .55f));
                Assert.That(amber.color.b, Is.LessThan(.08f));
                lens.GetPropertyBlock(block);
                Assert.Greater(block.GetColor("_EmissionColor").r, 0);
            }
            signals.Advance(.5f);
            foreach (var lens in signals.indicatorLenses)
            {
                lens.GetPropertyBlock(block);
                Assert.AreEqual(0f, block.GetColor("_EmissionColor").maxColorComponent);
            }
            signals.SetHazards(false);
            Assert.IsTrue(damage.TryBreakHeadlightGlass(lamps[0]));
            Assert.IsFalse(lamps[0].enabled);
            Assert.AreEqual(3, beams.Count(l => l.enabled));
            Assert.IsTrue(model.Find("Reflector_Low_L").GetComponent<Renderer>().enabled);
            damage.Restore();
            Assert.IsTrue(lamps[0].enabled);
            var rear = car.GetComponent<VehicleEffects>().brakeLenses[0];
            damage.ApplyImpact(rear.bounds.center, car.transform.forward, 8);
            Assert.IsFalse(rear.enabled);
            Assert.IsTrue(model.Find("Reflector_Stop_L").GetComponent<Renderer>().enabled);
            damage.Restore();
            Assert.IsTrue(rear.enabled);
            VehicleLod.Mode = VehicleLod.Detail.Low;
            try
            {
                yield return new WaitForSecondsRealtime(.55f);
                // The wait can expire during a long frame before VehicleLod.LateUpdate applies it.
                yield return null;
                Assert.IsTrue(model.Find("WheelFront_L").GetComponent<MeshFilter>().sharedMesh.name.EndsWith("LOD1"));
                var engine = model.Find("BayAccessories").GetComponent<Renderer>();
                Assert.IsTrue(engine.forceRenderingOff);
                var controls = car.GetComponent<VehicleInteractions>();
                var hood = model.Find("Hood/Hood_Inner");
                var trunk = model.Find("Trunk/Trunk_Inner");
                float hoodY = hood.position.y, trunkY = trunk.position.y;
                controls.RestoreParkedPanels((1 << 4) | (1 << 5));
                yield return null;
                Assert.IsFalse(engine.forceRenderingOff);
                Assert.Greater(hood.position.y, hoodY + .25f);
                Assert.Greater(trunk.position.y, trunkY + .20f);
                controls.RestoreParkedPanels(0);
            }
            finally { VehicleLod.Mode = VehicleLod.Detail.Auto; }
            yield return new ExitPlayMode();
        }
    }
}
