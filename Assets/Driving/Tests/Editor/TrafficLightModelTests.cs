using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class TrafficLightModelTests
    {
        static void CheckSignal(TrafficLightModel model, SignalColour expected)
        {
            Assert.IsTrue(model);
            Assert.AreEqual(expected, model.Signal);
            Assert.AreEqual(3, model.lenses.Length);
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < 3; i++)
            {
                var lens = model.lenses[i];
                Assert.IsFalse(ShaderUtil.ShaderHasError(lens.sharedMaterial.shader));
                lens.GetPropertyBlock(block);
                Assert.AreEqual(i == (int)expected ? 1f : 0f, block.GetFloat("_Lit"));
            }
            Assert.IsTrue(model.glow.enabled);
            Assert.Greater(model.glow.intensity, 1f);
            // The broad light should reach a passer-by two metres from the pole.
            Vector3 shoulder = model.transform.TransformPoint(new Vector3(1.2f, 1.5f, -1.6f));
            Assert.Greater(model.glow.range, Vector3.Distance(model.glow.transform.position, shoulder));
            Assert.AreEqual(LightRenderMode.ForcePixel, model.glow.renderMode);
            Assert.IsTrue(model.halo.enabled);
            Assert.IsTrue(model.spill.enabled);
            Assert.AreEqual(LightType.Spot, model.spill.type);
            Assert.IsTrue(model.spill.cookie);
            Assert.GreaterOrEqual(model.spill.spotAngle, 110f);
            Assert.Greater(model.spill.intensity, 0f);
            Assert.AreEqual(model.glow.color, model.spill.color);
            Assert.AreSame(model.glow.transform, model.spill.transform.parent);
            Vector3 beam = model.transform.InverseTransformDirection(model.spill.transform.forward);
            Assert.Less(beam.y, -.85f);
            Assert.Less(beam.z, -.2f);
            Assert.Less(model.transform.InverseTransformPoint(model.spill.transform.position).y +
                beam.y * model.spill.range, 0, "Beam should reach the ground");
            Assert.AreSame(model.glow.transform, model.halo.transform);
            Assert.IsTrue(model.halo.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsFalse(ShaderUtil.ShaderHasError(model.halo.sharedMaterial.shader));
            model.halo.GetPropertyBlock(block);
            Assert.AreEqual(model.glow.color, block.GetColor("_Tint"));
            var offset = model.glow.transform.position - model.lenses[(int)expected].transform.position;
            Assert.That(Vector3.Dot(offset, -model.transform.forward), Is.EqualTo(.065f).Within(.001f));
        }

        [Test]
        public void SingleSidedHeadUsesIndependentLenses()
        {
            var prefab = Resources.Load<GameObject>("TrafficLight");
            Assert.IsNotNull(Resources.Load<Texture2D>("TrafficLightPreview"));
            var a = Object.Instantiate(prefab);
            var b = Object.Instantiate(prefab);
            try
            {
                var light = a.GetComponent<TrafficLightModel>();
                var pole = a.GetComponent<CapsuleCollider>();
                Assert.That(pole.height, Is.GreaterThan(3f));
                Assert.That(a.GetComponent<BoxCollider>().size.z, Is.EqualTo(.19f).Within(.001f));
                Assert.That(light.lenses.All(lens => lens.bounds.max.z < 0 && lens.bounds.size.x > .19f));
                var housing = a.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Housing");
                var points = housing.sharedMesh.vertices.Select(p => housing.transform.TransformPoint(p)).ToArray();
                foreach (var lens in light.lenses)
                {
                    float y = lens.transform.position.y;
                    float lip = points.Where(p => p.y > y && p.y < y + .14f).Min(p => p.z);
                    Assert.That(-.09f - lip, Is.EqualTo(.058f).Within(.001f));
                }
                a.transform.rotation = Quaternion.Euler(0, 90, 0);
                foreach (var c in new[]{SignalColour.Amber, SignalColour.Green, SignalColour.Red})
                {
                    light.SetSignal(c);
                    CheckSignal(light, c);
                    CheckSignal(b.GetComponent<TrafficLightModel>(), SignalColour.Red);
                }
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void SnowFollowsTheFiveUpperSurfacesAndCanBeHidden()
        {
            var root = Object.Instantiate(Resources.Load<GameObject>("TrafficLight"));
            try
            {
                root.transform.SetPositionAndRotation(new Vector3(12, 0, 6), Quaternion.Euler(0, 67, 0));
                var snow = root.AddComponent<CourtyardPropSnow>();
                snow.SetDepth(TrafficLightModel.MaxSnowDepth);
                var points = snow.CoverMesh.vertices;
                Assert.That(points.Min(p => p.y), Is.GreaterThan(2.46f));
                float Depth(float x, float z, float y) => points
                    .Where(p => Mathf.Abs(p.x - x) < .025f && Mathf.Abs(p.z - z) < .025f && Mathf.Abs(p.y - y) < .08f)
                    .Max(p => p.y) - y;
                Assert.That(points.Min(p => p.z), Is.InRange(-.149f, -.146f));
                float roof = Depth(-.288f, 0, 3.11f);
                float red = Depth(-.291f, -.119f, 3.085f);
                float amber = Depth(-.291f, -.119f, 2.822f);
                float green = Depth(-.291f, -.119f, 2.548f);
                float post = Depth(0, 0, 3.161f);
                Assert.That(roof, Is.GreaterThan(red));
                Assert.That(red, Is.GreaterThan(Mathf.Max(amber, green)));
                Assert.That(post, Is.InRange(.009f, Mathf.Min(amber, green)));
                snow.SetDepth(0);
                Assert.IsFalse(snow.CoverRenderer.enabled);
                snow.SetDepth(.015f);
                Assert.IsTrue(snow.CoverRenderer.enabled);
                Assert.That(snow.VisibleDepth, Is.EqualTo(.015f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void GeometryMovesSnowLightsAndCollidersWithoutMovingTheFoot()
        {
            var root = Object.Instantiate(Resources.Load<GameObject>("TrafficLight"));
            try
            {
                var model = root.GetComponent<TrafficLightModel>();
                var snow = root.AddComponent<CourtyardPropSnow>();
                snow.SetDepth(.035f);
                var housing = root.transform.Find("Signal/Housing").GetComponent<MeshFilter>();
                var post = root.transform.Find("Signal/Post").GetComponent<MeshFilter>();
                var original = housing.sharedMesh;
                foreach (var (height, length) in new[] { (500, 160), (200, 15), (316, 58) })
                {
                    var settings = TrafficLightModel.Settings.Default;
                    settings.heightCm = height;
                    settings.visorMm = length;
                    model.Apply(settings, SignalColour.Green);
                    var vertices = housing.sharedMesh.vertices.Select(p => housing.transform.TransformPoint(p)).ToArray();
                    float h = height * .01f;
                    Assert.That(post.transform.TransformPoint(post.sharedMesh.bounds.min).y, Is.EqualTo(0f).Within(.001f));
                    Assert.That(post.transform.TransformPoint(post.sharedMesh.bounds.max).y, Is.EqualTo(h).Within(.002f));
                    Assert.That(root.GetComponent<CapsuleCollider>().height, Is.EqualTo(h).Within(.001f));
                    Assert.That(root.GetComponent<BoxCollider>().center.y, Is.EqualTo(h - .46f).Within(.001f));
                    Assert.That(model.glow.transform.position.y, Is.EqualTo(h - .729f).Within(.001f));
                    foreach (var lens in model.lenses)
                    {
                        float y = lens.transform.position.y;
                        float lip = vertices.Where(p => p.y > y && p.y < y + .14f).Min(p => p.z);
                        Assert.That(-.09f - lip, Is.EqualTo(length * .001f).Within(.001f));
                    }
                    var cover = snow.CoverMesh.vertices;
                    Assert.That(cover.Min(p => p.z), Is.EqualTo(-.09f - length * .001f).Within(.002f));
                    Assert.That(cover.Max(p => p.y), Is.EqualTo(h + .011f).Within(.004f));
                    Assert.That(original.bounds.max.z, Is.EqualTo(.148f).Within(.001f));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void HaloAndIlluminationAreIndependentAcrossColours()
        {
            var root = Object.Instantiate(Resources.Load<GameObject>("TrafficLight"));
            try
            {
                var model = root.GetComponent<TrafficLightModel>();
                var settings = TrafficLightModel.Settings.Default;
                var block = new MaterialPropertyBlock();
                settings.lightPercent = 0;
                settings.haloPercent = 200;
                model.Apply(settings, SignalColour.Green);
                Assert.AreEqual(0, model.glow.intensity);
                Assert.AreEqual(0, model.spill.intensity);
                model.halo.GetPropertyBlock(block);
                Assert.AreEqual(2 * model.glow.color, block.GetColor("_Tint"));
                settings.lightPercent = 150;
                settings.haloPercent = 0;
                model.Apply(settings, SignalColour.Green);
                Assert.That(model.spill.intensity, Is.EqualTo(.65f * 1.5f).Within(.001f));
                model.SetSignal(SignalColour.Red);
                Assert.That(model.spill.intensity, Is.EqualTo(1.675f).Within(.001f));
                model.SetSignal(SignalColour.Amber);
                Assert.That(model.glow.intensity, Is.EqualTo(1.8f).Within(.001f));
                Assert.That(model.spill.intensity, Is.EqualTo(.85f * 1.5f).Within(.001f));
                model.halo.GetPropertyBlock(block);
                Assert.AreEqual(Color.clear, block.GetColor("_Tint"));
                model.Apply(default, SignalColour.Green);
                CheckSignal(model, SignalColour.Green);
            }
            finally { Object.DestroyImmediate(root); }
        }

        static IEnumerator Load(string path)
        {
            var load = SceneManager.LoadSceneAsync(path);
            while (!load.isDone) yield return null;
            Assert.AreEqual(path, SceneManager.GetActiveScene().path);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ViewerAndCityPreserveIndependentColours()
        {
            yield return new EnterPlayMode();
            yield return CheckScenes();
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckScenes()
        {
            yield return Load(SceneModeSwitch.ViewerPath);
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            Assert.IsNotNull(viewer, SceneManager.GetActiveScene().path);
            var asset = Resources.Load<GameObject>("TrafficLight");
            var entry = viewer.entries.Single(e => e.prefab == asset);
            Assert.AreEqual("Окружение", entry.category);
            viewer.Select(System.Array.IndexOf(viewer.entries, entry));
            yield return null;
            var signal = Object.FindFirstObjectByType<TrafficLightModel>();
            Assert.IsTrue(signal, "No signal in viewer");
            CheckSignal(signal, SignalColour.Red);
            Assert.Greater(signal.GetComponent<CourtyardPropSnow>().VisibleDepth, 0);
            signal.SetSignal(SignalColour.Green);
            yield return null;
            CheckSignal(signal, SignalColour.Green);
            var custom = new TrafficLightModel.Settings { heightCm = 390, visorMm = 124, lightPercent = 155, haloPercent = 0 };
            viewer.ApplySignalSettings(custom);
            yield return null;
            Assert.AreEqual(custom, signal.Current);
            Assert.AreEqual(SignalColour.Green, signal.Signal);
            viewer.Select(0);
            yield return null;
            Assert.IsFalse(signal);

            var key = TestYard.Key;
            var previous = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                yield return Load(SceneModeSwitch.CourtyardPath);
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                Assert.IsTrue(editor, "City editor missing");
                object Call(string method, params object[] args) => typeof(CourtyardObjectEditor)
                    .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(editor, args);
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.TrafficLight, new Vector3(12, 0, 6));
                signal = Object.FindFirstObjectByType<TrafficLightModel>();
                editor.SetSelectedSignal(SignalColour.Amber);
                CheckSignal(signal, SignalColour.Amber);
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                CheckSignal(signal, SignalColour.Red);
                var snow = signal.GetComponent<CourtyardPropSnow>();
                Call("SetSnowAmount", 1f);
                Assert.AreEqual(TrafficLightModel.MaxSnowDepth, snow.VisibleDepth);
                editor.SetSelectedSignalSnow(0);
                Assert.AreEqual(0, snow.VisibleDepth);
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(TrafficLightModel.MaxSnowDepth, snow.VisibleDepth);
                editor.SetSelectedSignalSnow(.025f);
                Call("SetSnowAmount", 0f);
                Assert.AreEqual(.025f, snow.VisibleDepth);
                editor.SetSelectedSignal(SignalColour.Green);
                editor.SetSelectedSignalSettings(custom);
                Assert.AreEqual(custom, signal.Current);
                Assert.IsTrue((bool)Call("UndoLastEdit"));
                Assert.AreEqual(TrafficLightModel.Settings.Default, signal.Current);
                editor.SetSelectedSignalSettings(custom);
                Call("CopySelected");
                Assert.IsTrue((bool)Call("PasteAt", new Vector3(16, 0, 6)));
                var copy = Object.FindObjectsByType<TrafficLightModel>(FindObjectsSortMode.None).Single(t => t != signal);
                Assert.AreEqual(custom, copy.Current);
                Assert.AreEqual(SignalColour.Green, copy.Signal);
                editor.SetSelectedSignalSettings(TrafficLightModel.Settings.Default);
                CheckSignal(copy, SignalColour.Green);
                Assert.AreEqual(custom, signal.Current);
                Assert.AreEqual(.025f, copy.GetComponent<CourtyardPropSnow>().VisibleDepth);
                editor.SetSelectedSignalSnow(0f);
                editor.SetSelectedSignal(SignalColour.Amber);
                Call("Save");
                yield return Load(SceneModeSwitch.CourtyardPath);
                var restored = Object.FindObjectsByType<TrafficLightModel>(FindObjectsSortMode.None)
                    .OrderBy(t => t.transform.position.x).ToArray();
                Assert.AreEqual(2, restored.Length);
                Assert.AreEqual(custom, restored[0].Current);
                Assert.AreEqual(SignalColour.Green, restored[0].Signal);
                Assert.AreEqual(TrafficLightModel.Settings.Default, restored[1].Current);
                CheckSignal(restored[1], SignalColour.Amber);
                Assert.AreEqual(.025f, restored[0].GetComponent<CourtyardPropSnow>().VisibleDepth);
                Assert.AreEqual(0f, restored[1].GetComponent<CourtyardPropSnow>().VisibleDepth);
            }
            finally
            {
                if (string.IsNullOrEmpty(previous)) PlayerPrefs.DeleteKey(key);
                else PlayerPrefs.SetString(key, previous);
            }
        }
    }
}
