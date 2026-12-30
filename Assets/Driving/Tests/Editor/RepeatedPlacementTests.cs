using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;
using Tool = Driving.CourtyardObjectEditor.Tool;

namespace Driving.Tests
{
    public sealed class RepeatedPlacementTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        public void PlaneHandlePreservesLockedCoordinate(int locked, bool snap)
        {
            var host = new GameObject("Plane drag test");
            try
            {
                var editor = host.AddComponent<CourtyardObjectEditor>();
                editor.enabled = false;
                var camera = host.GetComponent<Camera>();
                camera.enabled = false;
                camera.pixelRect = new Rect(0, 0, 800, 600);
                var root = new GameObject("Target");
                root.transform.SetParent(host.transform);
                var start = new Vector3(.12f, .23f, .34f);
                host.transform.position = start + Vector3.one * 6;
                host.transform.LookAt(start);
                root.transform.position = start;
                var type = typeof(CourtyardObjectEditor);
                object Call(string method, params object[] args) => type.GetMethod(method, Hidden).Invoke(editor, args);
                var itemType = type.GetNestedType("Item", BindingFlags.NonPublic);
                var item = System.Activator.CreateInstance(itemType, true);
                itemType.GetField("model").SetValue(item, (int)Model.Dome);
                type.GetField("view", Hidden).SetValue(editor, camera);
                type.GetField("selected", Hidden).SetValue(editor, Call("Track", root, item, null));
                editor.ChooseTool(Tool.Move);
                editor.GridSnap = snap;

                Vector2 Project(Vector3 point)
                {
                    var screen = camera.WorldToScreenPoint(point);
                    return new Vector2(screen.x, Screen.height - screen.y);
                }
                var normal = Vector3.zero;
                normal[locked] = 1;
                var origin = Project(start);
                var axis = (Project(start + normal) - origin).normalized;
                Assert.AreEqual(locked, Call("HandlesAt", origin + axis * 60, false, Vector2.zero));
                var pointer = origin - axis * 52;
                int handle = (int)Call("HandlesAt", pointer, false, Vector2.zero);
                Assert.AreEqual(3 + locked, handle);
                Call("BeginAxisGrab", pointer, handle, Vector2.zero);
                var ray = camera.ScreenPointToRay(new Vector3(pointer.x, Screen.height - pointer.y, 0));
                Assert.IsTrue(new Plane(normal, start).Raycast(ray, out float distance));
                var delta = new Vector3(1.2f, -.8f, .75f);
                delta[locked] = 0;
                Call("Drag", Project(ray.GetPoint(distance) + delta));
                for (int i = 0; i < 3; i++)
                {
                    float expected = start[i] + delta[i];
                    if (snap && i != locked) expected = Mathf.Round(expected * 2) / 2;
                    Assert.That(root.transform.position[i], Is.EqualTo(expected).Within(.001f));
                }
                Call("EndGrab", true);
                Assert.That(Vector3.Distance(root.transform.position, start), Is.LessThan(.001f));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [TestCase(KeyCode.Delete, 12, false)]
        [TestCase(KeyCode.Backspace, 35, true)]
        public void DeleteCarGroupInOneUndoStep(KeyCode keyCode, int count, bool freezeOne)
        {
            var host = new GameObject("Group deletion test");
            var type = typeof(CourtyardObjectEditor);
            var prefs = (string)type.GetField("SaveKey",BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
            bool existed = PlayerPrefs.HasKey(prefs);
            string previous = PlayerPrefs.GetString(prefs);
            try
            {
                var editor = host.AddComponent<CourtyardObjectEditor>();
                editor.enabled = false;
                object Call(string method, params object[] args) => type.GetMethod(method,Hidden).Invoke(editor,args);
                var itemType = type.GetNestedType("Item",BindingFlags.NonPublic);
                var objects = (IList)type.GetField("objects",Hidden).GetValue(editor);
                var group = (IList)type.GetField("selection",Hidden).GetValue(editor);
                int selectedCount = count + (freezeOne ? 1 : 0);
                var cars = new GameObject[selectedCount+1];
                for (int i=0; i<cars.Length; i++)
                {
                    var car = cars[i] = new GameObject($"Car {i}");
                    car.transform.SetParent(host.transform);
                    var item = System.Activator.CreateInstance(itemType,true);
                    itemType.GetField("model").SetValue(item,(int)Model.Car);
                    itemType.GetField("copyId").SetValue(item,$"car-{i}");
                    Call("Track",car,item,null);
                }
                var original = objects.Cast<object>().ToArray();
                for (int i=selectedCount-1; i>=0; i--) Call("SelectOne",original[i],true,false);
                if (freezeOne) Call("ToggleFreeze",original[1]);
                var evt = new Event { type = EventType.KeyDown, keyCode = keyCode };
                type.GetField("textFieldActive",Hidden).SetValue(editor,true);
                editor.HandleDeleteKey(evt);
                Assert.AreEqual(EventType.KeyDown,evt.type);
                Assert.AreEqual(cars.Length,objects.Count);
                type.GetField("textFieldActive",Hidden).SetValue(editor,false);
                editor.HandleDeleteKey(evt);
                Assert.AreEqual(EventType.Used,evt.type);
                Assert.AreEqual(cars.Length-count,objects.Count);
                Assert.AreEqual(selectedCount-count,group.Count);
                if (freezeOne) Assert.AreSame(original[1],group[0]);
                for (int i=0; i<cars.Length; i++)
                    Assert.AreEqual(i == selectedCount || (freezeOne && i == 1),cars[i].activeSelf);
                StringAssert.DoesNotContain("\"car-0\"",PlayerPrefs.GetString(prefs));
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                CollectionAssert.AreEqual(original,objects);
                Assert.IsTrue(cars.All(c=>c.activeSelf));
                StringAssert.Contains("\"car-0\"",PlayerPrefs.GetString(prefs));
                Assert.IsFalse((bool)Call("UndoLastEdit"));
            }
            finally
            {
                Object.DestroyImmediate(host);
                if (existed) PlayerPrefs.SetString(prefs,previous);
                else PlayerPrefs.DeleteKey(prefs);
            }
        }

        [UnityTest]
        public IEnumerator RepeatedPlacementsKeepSettingsButSaveSeparateFractures()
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
                var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
                var yard = GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform;
                void Click(float x) => editor.ClickMap(new Ray(new Vector3(x, 10, 4), Vector3.down), Vector2.zero);
                Physics.SyncTransforms();
                editor.ChooseModel(Model.StreetLamp);
                Click(8);
                editor.SetSelectedYaw(137);
                Click(12);
                editor.ChooseModel(Model.Crate);
                Click(4);
                var first = yard.GetComponentInChildren<MarketCrate>();
                Assert.IsNotNull(first);
                var streets = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                Assert.That(first.transform.position.y, Is.EqualTo(streets.Banks.SnowSurfaceY(new Vector2(4,4))).Within(.01f));
                Assert.That(first.Rows, Is.EqualTo(4));
                Assert.That(first.Wear, Is.EqualTo(.5f));
                var snow = first.transform.Find("Снег на объекте").GetComponent<Renderer>();
                weather.SetHouseSnowAmount(0);
                Assert.IsFalse(snow.enabled);
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.rows = 5;
                settings.broken = 2;
                settings.missing = 3;
                settings.wear = .78f;
                settings.customSnow = true;
                settings.snowDepth = .04f;
                editor.SetSelectedCrate(settings, false);
                editor.SetSelectedYaw(63);
                yield return null;
                Click(5);
                var second = yard.GetComponentsInChildren<MarketCrate>().Single(c => c != first);
                int seed = second.LayoutSeed;
                Assert.AreNotEqual(first.LayoutSeed, seed);
                settings.seed = seed;
                editor.SetSelectedCrate(settings, true);
                Assert.AreNotEqual(seed, second.LayoutSeed);
                Assert.IsTrue((bool)typeof(CourtyardObjectEditor).GetMethod("UndoLastEdit", Hidden).Invoke(editor, null));
                Assert.AreEqual(seed, second.LayoutSeed);
                Click(6);
                editor.ChooseModel(Model.StreetLamp);
                Click(16);
                var lamps = yard.Cast<Transform>().Where(t => t.name == "Фонарь").ToArray();
                Assert.That(lamps.Length, Is.EqualTo(3));
                foreach (var lamp in lamps) Assert.That(lamp.eulerAngles.y, Is.EqualTo(137).Within(.01f));
                editor.ChooseModel(Model.Crate);
                Click(7);
                yield return null;
                var seeds = yard.GetComponentsInChildren<MarketCrate>().OrderBy(c => c.transform.position.x).Select(c => c.LayoutSeed).ToArray();
                Assert.AreEqual(4, seeds.Length);
                Assert.AreNotEqual(seeds[1], seeds[2]);
                Assert.AreNotEqual(seeds[2], seeds[3]);
                editor.ChooseModel(Model.Car, "catalog:vaz2109");
                Click(-10);
                editor.SetSelectedYaw(85);
                editor.SetSelectedPaint(3);
                editor.SetSelectedGrime(37);
                editor.ChooseModel(Model.Car, "catalog:vaz2107");
                Click(-20);
                editor.SetSelectedYaw(215);
                editor.ChooseModel(Model.Car, "catalog:vaz2109");
                Click(-30);
                var cars = yard.GetComponentsInChildren<VehicleController>().OrderBy(c => c.transform.position.x).ToArray();
                Assert.AreEqual(3, cars.Length);
                Assert.That(cars[0].transform.eulerAngles.y, Is.EqualTo(85).Within(.01f));
                Assert.That(cars[0].GetComponent<VehiclePaint>().colourIndex, Is.EqualTo(3));
                Assert.AreEqual(37, cars[0].GetComponent<VehicleGrime>().Percent);
                Assert.That(cars[1].transform.eulerAngles.y, Is.EqualTo(215).Within(.01f));
                Physics.SyncTransforms();
                object Invoke(string method, params object[] args) =>
                    typeof(CourtyardObjectEditor).GetMethod(method, Hidden).Invoke(editor, args);
                var start = first.transform.position;
                var originalRotation = first.transform.rotation;
                editor.ChooseTool(Tool.Select);
                var camera = Camera.main;
                var cameraPose = new Pose(camera.transform.position, camera.transform.rotation);
                camera.transform.SetPositionAndRotation(start + Vector3.up * 6, Quaternion.Euler(90, 0, 0));
                var group = (IList)typeof(CourtyardObjectEditor).GetField("selection", Hidden).GetValue(editor);
                Vector2 Project(float x)
                {
                    var screen = camera.WorldToScreenPoint(new Vector3(x,start.y,4));
                    return new Vector2(screen.x, Screen.height-screen.y);
                }
                void Box(float from, float to, bool add, bool toggle)
                {
                    Invoke("BeginSelection", default(Ray), Project(from) + Vector2.up*5, add, toggle);
                    Invoke("FinishSelection", Project(to) - Vector2.up*5);
                }
                Box(5,4,false,false);
                Assert.AreEqual(2, group.Count);
                Invoke("FrameSelection");
                foreach (var x in new[] { 4f, 5f })
                {
                    var point = camera.WorldToViewportPoint(new Vector3(x,start.y,4));
                    Assert.That(point.x, Is.InRange(.05f,.95f));
                    Assert.Greater(point.z, 0);
                }
                camera.transform.position = start + Vector3.up * 6;
                Box(5,6,true,false);
                Assert.AreEqual(3, group.Count);
                Box(4,5,false,true);
                Assert.AreEqual(1, group.Count);
                Box(4,5,false,false);
                Assert.AreEqual(2, group.Count);
                camera.transform.SetPositionAndRotation(cameraPose.position, cameraPose.rotation);
                Click(4);
                Assert.AreEqual(1, group.Count);
                Assert.IsNull(typeof(CourtyardObjectEditor).GetField("grabbed", Hidden).GetValue(editor));
                editor.ChooseTool(Tool.Rotate);
                Click(4);
                Invoke("Drag", new Vector2(180, 0));
                Assert.That(Quaternion.Angle(originalRotation, first.transform.rotation), Is.EqualTo(90).Within(.01f));
                Invoke("EndGrab", true);
                Assert.That(Quaternion.Angle(originalRotation, first.transform.rotation), Is.LessThan(.01f));
                Click(4);
                Invoke("Drag", new Vector2(60, 0));
                Invoke("Drag", new Vector2(120, 0));
                Invoke("EndGrab", false);
                Assert.IsTrue((bool)Invoke("UndoLastEdit"));
                Assert.That(Quaternion.Angle(originalRotation, first.transform.rotation), Is.LessThan(.01f));
                editor.ChooseTool(Tool.Move);
                Click(4);
                Invoke("MoveGrab", start + Vector3.right);
                Assert.That(first.transform.position.x, Is.EqualTo(5).Within(.01f));
                Invoke("EndGrab", true);
                Assert.That(first.transform.position.x, Is.EqualTo(4).Within(.01f));
                var selection = typeof(CourtyardObjectEditor).GetField("selected", Hidden).GetValue(editor);
                Invoke("ToggleFreeze", selection);
                editor.SetSelectedYaw(15);
                Assert.IsFalse((bool)Invoke("DeleteSelected"));
                Assert.That(Quaternion.Angle(originalRotation, first.transform.rotation), Is.LessThan(.01f));
                Invoke("ToggleFreeze", selection);
                Invoke("ToggleVisibility", selection);
                Assert.IsFalse(first.gameObject.activeSelf);
                yield return null;
                Assert.AreSame(selection, typeof(CourtyardObjectEditor).GetField("selected", Hidden).GetValue(editor));
                Invoke("ToggleVisibility", selection);
                Assert.IsTrue(first.gameObject.activeSelf);
                void DragAxis(int axis, float pixels)
                {
                    Invoke("BeginAxisGrab", Vector2.zero, axis, Vector2.right * 10);
                    Invoke("Drag", Vector2.right * pixels);
                    Invoke("EndGrab", false);
                }
                editor.GridSnap = false;
                Invoke("CopySelected");
                Invoke("PasteOnce");
                Assert.AreEqual(Tool.Move, typeof(CourtyardObjectEditor).GetField("tool", Hidden).GetValue(editor));
                Assert.AreNotSame(selection, typeof(CourtyardObjectEditor).GetField("selected", Hidden).GetValue(editor));
                Assert.IsTrue((bool)Invoke("UndoLastEdit"));
                Invoke("SelectOne", selection, false, false);
                DragAxis(2, 10);
                Assert.That(first.transform.position.z, Is.EqualTo(start.z + 1).Within(.01f));
                Assert.IsTrue((bool)Invoke("UndoLastEdit"));
                DragAxis(1, 20);
                Assert.That(first.transform.position.y, Is.EqualTo(start.y + 2).Within(.01f));
                editor.ChooseTool(Tool.Rotate);
                DragAxis(0, 5);
                DragAxis(2, 7);
                var tilted = Quaternion.Euler(50,63,70);
                Assert.That(Quaternion.Angle(tilted, first.transform.rotation), Is.LessThan(.1f));
                modes.RestartGame();
                until = Time.realtimeSinceStartup + 25;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                yield return null;
                Assert.IsFalse(editor);
                var crates = Object.FindObjectsByType<MarketCrate>(FindObjectsSortMode.None).OrderBy(c => c.transform.position.x).ToArray();
                CollectionAssert.AreEqual(seeds, crates.Select(c => c.LayoutSeed));
                Assert.That(crates[0].transform.position.y, Is.EqualTo(start.y + 2).Within(.01f));
                Assert.That(Quaternion.Angle(tilted, crates[0].transform.rotation), Is.LessThan(.1f));
                foreach (var crate in crates)
                {
                    Assert.AreEqual((5, 2, 3), (crate.Rows, crate.Broken, crate.Missing));
                    Assert.That(crate.Wear, Is.EqualTo(.78f).Within(.001f));
                    Assert.That(crate.transform.eulerAngles.y, Is.EqualTo(63).Within(.01f));
                    Assert.IsTrue(crate.transform.Find("Снег на объекте").GetComponent<Renderer>().enabled);
                    Assert.IsTrue(crate.GetComponent<BoxCollider>().enabled);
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
    }
}
