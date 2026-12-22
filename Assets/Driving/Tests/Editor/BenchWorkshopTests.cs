using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class BenchWorkshopTests
    {
        [TestCase(4f, false)]
        [TestCase(12f, false)]
        [TestCase(4f, true)]
        [TestCase(12f, true)]
        public void CarOnlyMovesBenchWhenEnabled(float speed, bool movable)
        {
            var mode = Physics.simulationMode;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.position = Vector3.up * 99.5f;
                floor.transform.localScale = new Vector3(30, 1, 50);
                var origin = Vector3.up * 100;
                var bench = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/Bench/Courtyard_Bench.prefab"), origin, Quaternion.identity);
                var editor = new GameObject("Courtyard").AddComponent<CourtyardObjectEditor>();
                if (movable) editor.movableBenches = true;
                var seat = editor.PrepareBench(bench);
                var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"), origin - Vector3.forward * 3.2f,
                    Quaternion.identity).GetComponent<Rigidbody>();
                // Compare with an identical coasting car to exclude tyre and suspension losses.
                var control = Object.Instantiate(car, car.position + Vector3.right * 6f, car.rotation);
                control.linearVelocity = car.linearVelocity = Vector3.forward * speed;
                Physics.SyncTransforms();
                if (!movable)
                {
                    Assert.That(seat, Is.Null);
                    for (int i = 0; i < 30; i++) Physics.Simulate(.02f);
                    Assert.That(bench.transform.position, Is.EqualTo(origin));
                    Assert.That(bench.transform.rotation, Is.EqualTo(Quaternion.identity));
                    Assert.That(car.linearVelocity.z, Is.LessThan(control.linearVelocity.z * .5f));
                    return;
                }
                for (int i = 0; i < 50 && seat.position.z < .01f; i++) Physics.Simulate(.02f);
                for (int i = 0; i < 10; i++) Physics.Simulate(.02f);
                Debug.Log($"Bench impact {speed:F1} m/s -> {car.linearVelocity.z:F2} m/s, control {control.linearVelocity.z:F2} m/s, bench travel {seat.position.z:F2} m");
                Assert.That(seat.position.z, Is.GreaterThan(speed * .09f));
                Assert.That(car.linearVelocity.z, Is.InRange(control.linearVelocity.z * .75f, control.linearVelocity.z * .95f));
                car.gameObject.SetActive(false);
                control.gameObject.SetActive(false);
                for (int i = 0; i < 150; i++) Physics.Simulate(.02f);
                Assert.That(seat.linearVelocity.magnitude, Is.LessThan(.1f));
            }
            finally
            {
                Physics.simulationMode = mode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void BenchVariantPreservesSettings()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Bench/Courtyard_Bench.prefab");
            var root = new GameObject("Bench clipboard");
            root.SetActive(false);
            try
            {
                var editor = root.AddComponent<CourtyardObjectEditor>();
                editor.movableBenches = true;
                var type = typeof(CourtyardObjectEditor);
                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                type.GetField("courtyard", hidden).SetValue(editor, root.transform);
                type.GetField("benchPrefab", hidden).SetValue(editor, prefab);
                object Call(string method, params object[] args) => type.GetMethod(method, hidden).Invoke(editor, args);
                var item = JsonUtility.FromJson("{}", type.GetNestedType("Item", BindingFlags.NonPublic));
                var placed = Call("Spawn", item, true);
                var source = root.GetComponentInChildren<BenchMetalWear>(true);
                source.SetMissingBoards(3);
                source.SetBrokenBoards(1);
                source.paintWear = .73f;
                int seed = source.variantSeed;
                Call("SelectOne", placed, false, false);
                Call("CopySelected");
                Assert.IsTrue((bool)Call("PasteAt", Vector3.right * 5));
                var copy = root.GetComponentsInChildren<BenchMetalWear>(true).Single(b => b != source);
                Assert.AreEqual(seed, source.variantSeed);
                Assert.AreNotEqual(seed, copy.variantSeed);
                Assert.AreEqual(1, copy.BrokenBoardCount);
                Assert.AreEqual(3, copy.Boards.Count(b => !b.enabled));
                Assert.AreEqual(.73f, copy.paintWear);
                var body = copy.GetComponent<Rigidbody>();
                Assert.That(body.isKinematic, Is.False);
                var saved = copy.transform.position;
                copy.transform.position += Vector3.forward * 3f;
                type.GetField("open", hidden).SetValue(editor, true);
                Call("ResetPropPhysics");
                Assert.That(body.isKinematic, Is.True);
                Assert.That(Vector3.Distance(copy.transform.position, saved), Is.LessThan(.001f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WorkshopContainsExistingBenchWithItsOriginalSettings()
        {
            const string path = "Assets/Driving/Scenes/BenchWorkshop.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var bench = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BenchMetalWear>()).Single();
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Bench/Courtyard_Bench.prefab").GetComponent<BenchMetalWear>();
                Assert.That(bench.paintWear, Is.EqualTo(source.paintWear));
                Assert.That(bench.chips, Is.EqualTo(source.chips));
                Assert.That(bench.rust, Is.EqualTo(source.rust));
                Assert.That(bench.variantSeed, Is.EqualTo(source.variantSeed));
                Assert.That(bench.woodTint, Is.EqualTo(source.woodTint));
                bench.paintWear = .83f;
                bench.chips = .61f;
                bench.rust = .49f;
                bench.variantSeed = 125;
                bench.woodTint = Color.red;
                bench.Apply();
                var block = new MaterialPropertyBlock();
                var renderers = bench.GetComponentsInChildren<MeshRenderer>();
                Assert.That(renderers.Count(r => r.name.StartsWith("Iron_")), Is.EqualTo(2));
                Assert.That(renderers.Count(r => r.name.StartsWith("Seat_Board_")), Is.EqualTo(10));
                Assert.That(renderers.Count(r => r.name.StartsWith("Back_Board_")), Is.EqualTo(14));
                Assert.That(renderers.Select(r => r.name), Does.Contain("Back_Board_13"));
                Assert.That(renderers.Select(r => r.name), Does.Contain("Back_Board_14"));
                foreach (var renderer in renderers)
                {
                    bool iron = renderer.name.StartsWith("Iron_");
                    var shader = renderer.sharedMaterial.shader;
                    Assert.That(shader.name, Is.EqualTo(iron ? "Driving/Bench Painted Iron" : "Driving/Bench Painted Wood"));
                    Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
                    renderer.GetPropertyBlock(block);
                    Assert.That(block.GetFloat("_Wear"), Is.EqualTo(.83f));
                    Assert.That(block.GetFloat("_Chips"), Is.EqualTo(.61f));
                    Assert.That(block.GetFloat("_VariantSeed"), Is.EqualTo(125));
                    if (iron) Assert.That(block.GetFloat("_Rust"), Is.EqualTo(.49f));
                    else Assert.That(block.GetColor("_Color"), Is.EqualTo(Color.red));
                }
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
