using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;

namespace Driving.Tests
{
    public sealed class CrateStackTests
    {
        static object Call(CourtyardObjectEditor editor, string name, params object[] args) =>
            typeof(CourtyardObjectEditor).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, args);

        static CrateImpact[] Boxes() => Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
            .OrderBy(c => c.transform.position.y).ToArray();

        static bool Snow(CrateImpact box) => box.transform.Find("Снег на объекте").GetComponent<Renderer>().enabled;

        [Test]
        public void DistantCrateTracksBoardLayoutWearAndPalletChanges()
        {
            var root = Object.Instantiate(Resources.Load<GameObject>("MarketCrate/Crate"));
            try
            {
                var crate = root.AddComponent<MarketCrate>();
                crate.Initialize();
                crate.EnableLod();
                var group = root.GetComponent<LODGroup>();
                var levels = group.GetLODs();
                Assert.AreEqual(2, levels.Length);
                var far = levels[1].renderers.Single();
                var mesh = far.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsFalse(levels[0].renderers.Contains(far));
                Assert.IsFalse(levels[0].renderers.Any(r => r.name == "Снег на объекте"));
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(far.sharedMaterial.shader));
                crate.SetWear(.73f);
                Assert.That(far.sharedMaterial.GetFloat("_Wear"), Is.EqualTo(.73f));
                foreach (int rows in new[] { 3, 5, 4 })
                {
                    crate.SetLayout(rows, 42, 0, 0);
                    var full = mesh.vertices;
                    Assert.AreEqual((9 + 4 * rows) * 12, mesh.GetIndexCount(0) / 3);
                    crate.SetDamage(2, 0);
                    Assert.IsFalse(full.SequenceEqual(mesh.vertices));
                    crate.SetDamage(2, 1);
                    Assert.AreEqual(full.Length - 24, mesh.vertexCount);
                    Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
                    Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length);
                    Assert.AreEqual(mesh.vertexCount, mesh.uv3.Length);
                    crate.SetDamage(0, 0);
                    CollectionAssert.AreEqual(full, mesh.vertices);
                }
                crate.SetLayout(4, 0, 0, 0, true);
                Assert.IsFalse(far.gameObject.activeSelf);
                crate.SetLayout(4, 0, 0, 0);
                Assert.IsTrue(far.gameObject.activeSelf && group.enabled);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PalletUsesCrateWearDamageSnowAndRestoresBox()
        {
            var root = Object.Instantiate(Resources.Load<GameObject>("MarketCrate/Crate"));
            try
            {
                var crate = root.AddComponent<MarketCrate>();
                crate.Initialize();
                var wood = root.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("Продольная")).sharedMaterial;
                var box = root.AddComponent<BoxCollider>();
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.pallet = true;
                crate.SetLayout(4, 0, 0, 0, settings.pallet);
                crate.FitCollider(box);
                Assert.That(box.size, Is.EqualTo(new Vector3(1.2f, settings.Height, .8f)));
                var deck = root.transform.Find("Палет/Настил 1").GetComponent<MeshFilter>();
                Assert.That(deck.GetComponent<Renderer>().sharedMaterial, Is.SameAs(wood));
                crate.SetWear(.92f);
                Assert.That(wood.GetFloat("_Wear"), Is.EqualTo(.92f));
                var snow = root.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(.03f);
                var cap = root.transform.Find("Снег на объекте").GetComponent<MeshFilter>();
                int full = cap.sharedMesh.vertexCount;
                float length = deck.sharedMesh.bounds.size.x;
                crate.SetDamage(1, 1);
                Assert.That(deck.sharedMesh.bounds.size.x, Is.LessThan(length * .75f));
                Assert.IsFalse(root.transform.Find("Палет/Настил 0").gameObject.activeSelf);
                Assert.That(cap.sharedMesh.vertexCount, Is.GreaterThan(0).And.LessThan(full));
                crate.ShuffleDamage();
                Assert.That(crate.LayoutSeed, Is.Not.Zero);
                crate.SetLayout(4, 0, 0, 0, false);
                crate.FitCollider(box);
                Assert.IsFalse(deck.gameObject.activeInHierarchy);
                Assert.That(box.size.y, Is.EqualTo(MarketCrate.HeightForRows(4)));
                Assert.AreEqual(8, root.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.StartsWith("Продольная")));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [UnityTest]
        public IEnumerator FixedPalletSupportsWalkingAndKeepsSnow()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var root = new GameObject("Test yard");
            var editor = root.AddComponent<CourtyardObjectEditor>();
            editor.enabled = false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CourtyardObjectEditor);
            type.GetField("courtyard", flags).SetValue(editor, root.transform);
            Call(editor, "RegisterTemplates");
            var itemType = type.GetNestedType("Item", BindingFlags.NonPublic);
            var item = JsonUtility.FromJson("{\"model\":16,\"noCollisions\":true,\"crate\":{\"rows\":4,\"pallet\":true}}", itemType);
            // Keep the test platform clear of the active courtyard terrain.
            var origin = Vector3.up * 100;
            itemType.GetField("position").SetValue(item, origin);
            var placed = Call(editor, "Spawn", item, false);
            var pallet = root.GetComponentInChildren<CrateImpact>();
            var collider = pallet.GetComponent<BoxCollider>();
            var body = pallet.GetComponent<Rigidbody>();
            Assert.IsTrue(collider.enabled);
            Assert.IsTrue(body.isKinematic);
            Assert.IsTrue(Snow(pallet));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = origin + Vector3.down * .5f;
            floor.transform.localScale = new Vector3(5, 1, 5);
            var walker = new GameObject("Walker").AddComponent<CharacterController>();
            walker.height = 1.8f;
            walker.radius = .29f;
            walker.center = Vector3.up * .9f;
            walker.skinWidth = .025f;
            walker.stepOffset = .22f;
            walker.transform.position = origin + new Vector3(0, .03f, -1.2f);
            Physics.SyncTransforms();
            int supported = 0;
            for (int step = 0; step < 60; step++)
            {
                walker.Move(new Vector3(0, -.04f, .04f));
                if (Mathf.Abs(walker.transform.position.z) > .25f) continue;
                Assert.That(walker.isGrounded, Is.True);
                Assert.That(walker.bounds.min.y - origin.y, Is.EqualTo(MarketCrate.PalletHeight).Within(.035f));
                supported++;
            }
            Assert.That(supported, Is.GreaterThan(8));
            Assert.That(walker.transform.position.z, Is.GreaterThan(.9f));
            Assert.That(walker.bounds.min.y - origin.y, Is.EqualTo(0f).Within(.035f));
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(origin, body.position);
            Assert.IsTrue(Snow(pallet));
            type.GetField("open", flags).SetValue(editor, true);
            Call(editor, "ResetPropPhysics");
            Assert.IsTrue(collider.enabled);
            Assert.AreSame(placed, Call(editor, "Pick", new Ray(origin + Vector3.up * 3, Vector3.down)));
            itemType.GetField("noCollisions").SetValue(item, false);
            type.GetField("open", flags).SetValue(editor, false);
            Call(editor, "ResetPropPhysics");
            Assert.IsTrue(collider.enabled);
            Assert.IsFalse(body.isKinematic);
            yield return new ExitPlayMode();
        }

        [Test]
        public void PileSnowFollowsSideAndInvertedBottomAndSkipsCoveredBoards()
        {
            var prefab = Resources.Load<GameObject>("MarketCrate/Crate");
            var root = Object.Instantiate(prefab);
            var upper = Object.Instantiate(prefab);
            try
            {
                var origin = new Vector3(0, 100, 0);
                MarketCrate Prepare(GameObject box)
                {
                    var crate = box.AddComponent<MarketCrate>();
                    crate.Initialize();
                    box.layer = 28;
                    crate.FitCollider(box.AddComponent<BoxCollider>());
                    box.AddComponent<CrateImpact>();
                    box.GetComponent<Rigidbody>().isKinematic = true;
                    crate.PileSnow = true;
                    return crate;
                }
                var lower = Prepare(root);
                Prepare(upper);
                upper.SetActive(false);
                int Samples(float roll)
                {
                    root.transform.SetPositionAndRotation(origin, Quaternion.Euler(0, 0, roll) * prefab.transform.rotation);
                    Physics.SyncTransforms();
                    int vertices = 0;
                    lower.BuildSnow((point, _) => vertices++, (_, _, _) => { });
                    return vertices;
                }
                Assert.Greater(Samples(90), 100);
                Assert.AreEqual(0, Samples(45));
                int full = Samples(180);
                Assert.Greater(full, 100);
                upper.transform.SetPositionAndRotation(origin + Vector3.up, root.transform.rotation);
                upper.SetActive(true);
                Assert.Less(Samples(180), full / 5);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(upper);
            }
        }

        [UnityTest]
        public IEnumerator ScatterStrokeFallsSettlesSnowsAndUndoesTogether()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while ((modes.IsLoading || SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.ChooseModel(Model.Crate);
                editor.ChooseTool(CourtyardObjectEditor.Tool.Scatter);
                Physics.SyncTransforms();
                void Paint(float x, bool start) =>
                    Call(editor, "UpdateScatter", new Ray(new Vector3(x, 10, 4), Vector3.down), start);
                IEnumerator Settle()
                {
                    float deadline = Time.time + 12;
                    while (Boxes().Any(b => b.Dropping) && Time.time < deadline) yield return null;
                    foreach (var b in Boxes())
                    {
                        var body = b.GetComponent<Rigidbody>();
                        Assert.IsFalse(b.Dropping, $"Still moving at {body.position}, {body.linearVelocity}, {body.angularVelocity}");
                        Assert.IsTrue(body.isKinematic);
                    }
                }
                Paint(8, true);
                int first = Boxes().Length;
                Assert.That(first, Is.InRange(1, 6));
                Paint(8, false);
                Assert.AreEqual(first, Boxes().Length);
                Paint(10, false);
                var boxes = Boxes();
                Assert.That(boxes.Length, Is.GreaterThan(first));
                foreach (var box in boxes)
                {
                    Assert.IsFalse(Snow(box));
                    Assert.IsTrue(box.Dropping && box.GetComponent<Rigidbody>().useGravity);
                    Assert.Greater(box.transform.position.y, 1f);
                    var crate = box.GetComponent<MarketCrate>();
                    Assert.That(crate.Broken + crate.Missing, Is.InRange(0, crate.DamageLimit));
                    Assert.AreNotEqual(0, crate.LayoutSeed);
                }
                yield return Settle();
                Assert.IsTrue(boxes.Any(Snow));
                Assert.IsTrue(boxes.Any(b => b.transform.position.y < 1));
                Assert.IsTrue((bool)Call(editor, "UndoLastEdit"));
                Assert.IsEmpty(Boxes());

                var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
                platform.transform.position = new Vector3(8, 2, 4);
                platform.transform.localScale = new Vector3(9, 1, 9);
                Physics.SyncTransforms();
                Paint(8, true);
                yield return new WaitForSeconds(.55f);
                Paint(8, true);
                yield return Settle();
                Assert.IsTrue(Boxes().Any(Snow));
                var expected = Boxes().Select(b => b.GetComponent<MarketCrate>())
                    .Select(c => (c.LayoutSeed, c.Broken, c.Missing, c.transform.position, c.transform.rotation, snowy: Snow(c.GetComponent<CrateImpact>()))).ToArray();
                Assert.IsNotEmpty(expected);
                Call(editor, "Save");
                modes.RestartGame();
                until = Time.realtimeSinceStartup + 25;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                yield return null;
                var restored = Boxes();
                Assert.AreEqual(expected.Length, restored.Length);
                foreach (var box in restored)
                {
                    var crate = box.GetComponent<MarketCrate>();
                    var before = expected.Single(e => e.position == box.transform.position);
                    Assert.That(box.GetComponent<BoxCollider>().bounds.min.y, Is.GreaterThanOrEqualTo(2.46f));
                    Assert.That(Quaternion.Angle(before.rotation, box.transform.rotation), Is.LessThan(.1f));
                    Assert.AreEqual((before.LayoutSeed, before.Broken, before.Missing),
                        (crate.LayoutSeed, crate.Broken, crate.Missing));
                    Assert.AreEqual(before.snowy, Snow(box));
                }
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FireLowersCrateAndLeavesBoardsAboveMeltedSnow()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while ((modes.IsLoading || SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.ChooseModel(Model.Crate);
                Physics.SyncTransforms();
                editor.ClickMap(new Ray(new Vector3(8, 10, 4), Vector3.down), Vector2.zero, false);
                editor.SetPlacement(false);
                var box = Boxes().Single();
                var snow = DeformableSnow.FireSurface(box.gameObject);
                Assert.IsTrue(snow && snow.HasStreetSnow);
                var centre = box.transform.position;
                float initial = snow.StreetStainHeight(centre);
                float outside = snow.StreetStainHeight(centre + Vector3.right * 2);
                box.Ignite();
                for (int i = 0; i < 36; i++) box.Burn(.25f);
                for (float end = Time.time + .7f; Time.time < end;) yield return null;
                float middle = snow.StreetStainHeight(centre);
                float foot = box.Shape.bounds.min.y;
                Assert.That(middle, Is.InRange(.1f, initial - .1f));
                Assert.That(foot, Is.InRange(middle - .09f, middle + .02f));
                for (int i = 0; i < 32; i++) box.Burn(.25f);
                for (float end = Time.time + .7f; Time.time < end;) yield return null;
                Assert.Less(box.Shape.bounds.min.y, foot - .05f);
                Assert.IsNull(box.Remains);
                box.Burn(1f);
                Assert.IsTrue(box.Remains.activeSelf);
                Assert.AreEqual(1f, box.Flame);
                yield return null;
                float final = snow.StreetStainHeight(centre);
                var boards = box.Remains.transform.position;
                TestContext.WriteLine($"Snow {initial:F3} -> {middle:F3} -> {final:F3}, boards {boards.y:F3}");
                Assert.Less(final, middle - .05f);
                Assert.That(boards.y, Is.InRange(final, final + .05f));
                Assert.AreEqual(outside, snow.StreetStainHeight(centre + Vector3.right * 2), .001f);
                var away = Matrix4x4.TRS(Vector3.one * 500, Quaternion.identity, Vector3.one).inverse;
                snow.TrimTracks(Vector3.one * 500, GeometryUtility.CalculateFrustumPlanes(away));
                Assert.AreEqual(final, snow.StreetStainHeight(centre), .001f);
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StackPlacementEditingReloadAndVehicleImpact()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while ((modes.IsLoading || SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                editor.ChooseModel(Model.Crate);
                void Place(float x, bool offset = false)
                {
                    Physics.SyncTransforms();
                    editor.ClickMap(new Ray(new Vector3(x, 10, 4), Vector3.down), Vector2.zero, offset);
                }
                Place(8);
                editor.SetSelectedYaw(30);
                var damaged = CourtyardObjectEditor.CrateSettings.Default;
                damaged.broken = 2;
                damaged.missing = 2;
                editor.SetSelectedCrate(damaged, false);
                Call(editor, "ShowCratePreview", new Vector3(8, 1, 4), Quaternion.Euler(0, 30, 0));
                var ghost = GameObject.Find("Предпросмотр стопки");
                Assert.That(ghost.GetComponentsInChildren<Collider>(), Is.Empty);
                Assert.That(ghost.GetComponentInChildren<MeshRenderer>().sharedMaterial.color.a, Is.InRange(.1f, .8f));
                int previewSeed = ghost.GetComponent<MarketCrate>().LayoutSeed;
                Place(8.08f);
                Assert.IsFalse(ghost.activeSelf);
                Place(8.11f, true);
                var boxes = Boxes();
                Assert.AreEqual(3, boxes.Length);
                var bottom = boxes[0];
                var middle = boxes[1];
                var top = boxes[2];
                Assert.AreEqual(previewSeed, middle.GetComponent<MarketCrate>().LayoutSeed);
                Assert.AreNotEqual(previewSeed, top.GetComponent<MarketCrate>().LayoutSeed);
                Vector3 Pos(CrateImpact c) => c.transform.position;
                Assert.That(Pos(middle).x, Is.EqualTo(8).Within(.001f));
                Assert.That(Pos(top).x, Is.EqualTo(8.11f).Within(.001f));
                Assert.That(Pos(top).y - Pos(bottom).y, Is.EqualTo(.65f).Within(.001f));
                Assert.That(top.transform.eulerAngles.y, Is.EqualTo(30).Within(.01f));
                Assert.IsTrue(Snow(top) && !Snow(middle) && !Snow(bottom));
                editor.SetPlacement(false);
                editor.SetPlacement(true);
                void Select(CrateImpact box)
                {
                    Physics.SyncTransforms();
                    var direction = new Vector3(-1, -.25f, 0);
                    editor.ClickMap(new Ray(Pos(box) + Vector3.up * .08f - direction, direction), Vector2.zero);
                    Call(editor, "EndGrab", false);
                }
                Select(middle);
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.pallet = true;
                editor.SetSelectedCrate(settings, false);
                Assert.IsTrue(middle.GetComponent<MarketCrate>().IsPallet);
                Assert.That(Pos(top).y - Pos(middle).y, Is.EqualTo(MarketCrate.PalletHeight).Within(.001f));
                settings.pallet = false;
                settings.rows = 5;
                editor.SetSelectedCrate(settings, false);
                Assert.That(Pos(top).y - Pos(middle).y, Is.EqualTo(.4f).Within(.001f));
                Assert.IsTrue((bool)Call(editor, "DeleteSelected"));
                Assert.That(Pos(top).y - Pos(bottom).y, Is.EqualTo(.325f).Within(.001f));
                Assert.IsTrue((bool)Call(editor, "UndoLastEdit"));
                Assert.That(Pos(top).y - Pos(bottom).y, Is.EqualTo(.725f).Within(.001f));
                Select(middle);
                Call(editor, "BeginGrab", Vector2.zero, Pos(middle));
                Call(editor, "MoveGrab", Pos(middle) + Vector3.right * 2);
                Call(editor, "EndGrab", false);
                Assert.That(Pos(top).x, Is.EqualTo(10.11f).Within(.001f));
                Assert.IsTrue(Snow(bottom));
                Assert.IsTrue((bool)Call(editor, "UndoLastEdit"));
                Assert.IsFalse(Snow(bottom));
                Assert.That(Pos(top).x, Is.EqualTo(8.11f).Within(.001f));
                Select(bottom);
                Call(editor, "BeginGrab", Vector2.zero, Pos(bottom));
                Call(editor, "MoveGrab", Pos(bottom) + Vector3.right * 3);
                Call(editor, "EndGrab", false);
                Assert.That(Pos(middle).x, Is.EqualTo(11).Within(.001f));
                Assert.That(Pos(top).x, Is.EqualTo(11.11f).Within(.001f));
                Assert.IsTrue((bool)Call(editor, "UndoLastEdit"));
                Assert.That(Pos(top).x, Is.EqualTo(8.11f).Within(.001f));
                editor.Place(Model.Car, new Vector3(8, .02f, -1), "catalog:vaz2107");
                modes.RestartGame();
                until = Time.realtimeSinceStartup + 25;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                yield return null;
                editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                boxes = Boxes();
                Assert.AreEqual(3, boxes.Length);
                Assert.That(Pos(boxes[2]).y - Pos(boxes[0]).y, Is.EqualTo(.725f).Within(.001f));
                Assert.IsTrue(!Snow(boxes[0]) && !Snow(boxes[1]) && Snow(boxes[2]));
                var poses = boxes.Select(Pos).ToArray();
                var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single();
                var body = car.body;
                float idle = Time.time;
                while (Time.time < idle + .65f && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(boxes.All(c => !c.Loose));
                for (int i = 0; i < boxes.Length; i++)
                    Assert.That(Vector3.Distance(Pos(boxes[i]), poses[i]), Is.LessThan(.001f));
                body.linearVelocity = Vector3.forward * 16;
                until = Time.realtimeSinceStartup + 6;
                while (Time.realtimeSinceStartup < until && !boxes.Any(c => c.Loose)) yield return null;
                Assert.IsTrue(boxes.All(c => c.Loose), $"Car at {body.position}, stack at {Pos(boxes[0])}");
                float start = Time.time;
                while (Time.time < start + .55f && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(body.position.z, Is.GreaterThan(4), "The car should push through the lightweight stack");
                Assert.That(boxes.Max(c => Pos(c).x) - boxes.Min(c => Pos(c).x), Is.GreaterThan(.3f));
                Assert.IsTrue(boxes.All(c => !Snow(c)));
                editor.SetPlacement(true);
                for (int i = 0; i < boxes.Length; i++)
                {
                    Assert.That(Vector3.Distance(Pos(boxes[i]), poses[i]), Is.LessThan(.001f));
                    Assert.IsTrue(boxes[i].GetComponent<Rigidbody>().isKinematic);
                }
                Assert.IsTrue(Snow(boxes[2]));
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }
    }
}
