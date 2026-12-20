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

        [UnityTest]
        public IEnumerator StackPlacementEditingReloadAndVehicleImpact()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            const string key = CourtyardObjectEditor.YardKey;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while (SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath && Time.realtimeSinceStartup < until)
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
                Call(editor, "ShowCratePreview", new Vector3(8, 1, 4), 30f);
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
                while (editor && Time.realtimeSinceStartup < until) yield return null;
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
