// Optional validation helper for a disposable editor project, in Assets/Driving/Tests/Editor.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Object = UnityEngine.Object;

namespace Driving.Tests
{
    public sealed class ZazPreview
    {
        const string PathToCar = "Assets/Driving/Models/ZAZ968M/ZAZ968M Parked.prefab";
        static void Frame(Camera cam, string tag)
        {
            var active = RenderTexture.active;
            var img = new Texture2D(cam.targetTexture.width, cam.targetTexture.height, TextureFormat.RGB24, false);
            try
            {
                cam.Render();
                RenderTexture.active = cam.targetTexture;
                img.ReadPixels(new Rect(0, 0, img.width, img.height), 0, 0);
                img.Apply();
                File.WriteAllBytes("Artifacts/ZAZ968M/" + tag + ".png", img.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = active;
                Object.DestroyImmediate(img);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SnowCover()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return new WaitForSecondsRealtime(.6f);
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.transform.Find("ZAZ968M"));
            // Leave room for both side cameras and keep texture visible on the white cap.
            Object.FindFirstObjectByType<SparringArena>().SetSnow(0);
            car.GetComponent<Rigidbody>().position += Vector3.left * 10;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) light.intensity = .58f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.52f, .58f, .65f);
            var view = new GameObject("ZAZ snow camera").AddComponent<Camera>();
            view.CopyFrom(Camera.main);
            view.enabled = false;
            view.orthographic = false;
            view.nearClipPlane = .03f;
            var rt = RenderTexture.GetTemporary(1440, 900, 24);
            view.targetTexture = rt;
            var snow = car.GetComponent<VehicleSnowCover>();
            var controls = car.GetComponent<VehicleInteractions>();
            car.GetComponent<VehiclePaint>().Apply(0);
            car.GetComponent<VehicleGrime>().Percent = 0;
            void Shot(string name, Vector3 from, float angle, float height = .79f)
            {
                view.transform.position = car.transform.TransformPoint(from);
                view.transform.LookAt(car.transform.TransformPoint(0, height, -.135f), car.transform.up);
                view.fieldOfView = angle;
                Frame(view, "Snow" + name);
            }
            try
            {
                snow.SetInitialPercent(100);
                foreach (var mode in new[] { VehicleLod.Detail.Full, VehicleLod.Detail.Low })
                {
                    VehicleLod.Mode = mode;
                    yield return new WaitForSecondsRealtime(.7f);
                    Assert.AreEqual(100, snow.RemainingPercent);
                    view.orthographic = true;
                    view.orthographicSize = 1.42f;
                    view.transform.position = car.transform.TransformPoint(0, 6, -.135f);
                    view.transform.rotation = Quaternion.LookRotation(-car.transform.up, car.transform.right);
                    Frame(view, "SnowTop" + mode);
                    view.orthographic = false;
                    Shot("Left" + mode, new Vector3(-4.58f, 4.23f, 1.55f), 28);
                    Shot("Right" + mode, new Vector3(4.1f, 3.99f, -2.96f), 28);
                    Shot("Side" + mode, new Vector3(-5.3f, 2.44f, .52f), 28);
                }
                VehicleLod.Mode = VehicleLod.Detail.Full;
                yield return new WaitForSecondsRealtime(.7f);
                Shot("Front", new Vector3(-3.85f, 2.5f, 4.64f), 25, .71f);
                Shot("Rear", new Vector3(.9f, 2.45f, -5.06f), 26, .71f);
                snow.SetInitialPercent(50);
                Shot("Half", new Vector3(-4.58f, 4.23f, 1.55f), 28);
                snow.SetInitialPercent(100);
                controls.SetPanelProgress(4, 1);
                controls.SetPanelProgress(5, 1);
                Shot("Open", new Vector3(-4.9f, 3.55f, 3.6f), 29);
                Shot("OpenRear", new Vector3(4.35f, 4.1f, -4.46f), 29);
                controls.SetPanelProgress(4, 0);
                controls.SetPanelProgress(5, 0);
                car.SetEngineRunning(true);
                controls.SetWipersEnabled(true);
                for (int i = 0; i < 90; i++) controls.Advance(.1f);
                view.transform.position = car.transform.TransformPoint(.01f, 2.1f, 3f);
                view.transform.LookAt(car.transform.TransformPoint(0, 1.16f, .52f));
                view.fieldOfView = 24;
                Frame(view, "SnowWipe");
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                VehicleLod.Mode = VehicleLod.Detail.Auto;
                Object.Destroy(view.gameObject);
            }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }


        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator InArena()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return new WaitForSecondsRealtime(.8f);
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var car = input.vehicles.Single(c => c.transform.Find("ZAZ968M"));
            Object.FindFirstObjectByType<SparringArena>().SetSnow(0);
            car.GetComponent<VehicleGrime>().Percent = 7;
            var view = new GameObject("ZAZ camera").AddComponent<Camera>();
            view.CopyFrom(Camera.main);
            view.enabled = false;
            view.orthographic = false;
            view.nearClipPlane = .03f;
            view.fieldOfView = 26;
            var rt = RenderTexture.GetTemporary(1440, 900, 24);
            view.targetTexture = rt;
            try
            {
                view.transform.position = car.transform.TransformPoint(-3.82f, 1.66f, 4.87f);
                view.transform.LookAt(car.transform.TransformPoint(.08f, .61f, -.12f));
                VehicleLod.Mode = VehicleLod.Detail.Full;
                yield return new WaitForSecondsRealtime(.65f);
                Frame(view, "Arena");
                VehicleLod.Mode = VehicleLod.Detail.Low;
                yield return new WaitForSecondsRealtime(.65f);
                Frame(view, "ArenaLow");
                VehicleLod.Mode = VehicleLod.Detail.Full;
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
                var controls = car.GetComponent<VehicleInteractions>();
                controls.StartEngineWithHeadlights();
                controls.SetWindowsOpen(true);
                yield return new WaitForSecondsRealtime(2.2f);
                Frame(view, "ArenaLight");
                view.transform.position = car.transform.TransformPoint(-2.01f, 1.24f, .45f);
                view.transform.LookAt(car.transform.TransformPoint(-.32f, .92f, -.08f));
                view.fieldOfView = 34;
                Frame(view, "Seated");
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                VehicleLod.Mode = VehicleLod.Detail.Auto;
            }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator Compare()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var cam = new GameObject("Benchmark camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.gameObject.AddComponent<AudioListener>();
            cam.enabled = false;
            cam.fieldOfView = 27;
            cam.transform.position = new Vector3(-4, 2.1f, 5.3f);
            cam.transform.LookAt(Vector3.up * .69f);
            var rt = RenderTexture.GetTemporary(960, 600, 24);
            cam.targetTexture = rt;
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(3, -5, -4));
            var buffer = new Texture2D(1, 1);
            var active = RenderTexture.active;
            try
            {
                foreach (string model in new[] { "ZAZ968M", "VAZ2107" })
                {
                    var path = $"Assets/Driving/Models/{model}/{model} Parked.prefab";
                    var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                    car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    car.GetComponent<Rigidbody>().useGravity = false;
                    car.GetComponent<VehicleSnowCover>().SetInitialPercent(0);
                    foreach (var mode in new[] { VehicleLod.Detail.Full, VehicleLod.Detail.Low })
                    {
                        VehicleLod.Mode = mode;
                        yield return new WaitForSecondsRealtime(.6f);
                        int tris = 0, draws = 0;
                        var parts = new System.Collections.Generic.List<string>();
                        var materials = new System.Collections.Generic.HashSet<Material>();
                        foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
                        {
                            if (!r.enabled || r.forceRenderingOff) continue;
                            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                            int start = tris;
                            for (int i = 0; i < mesh.subMeshCount; i++)
                            {
                                int n = (int)mesh.GetIndexCount(i);
                                if (n > 0) draws++;
                                if (mesh.GetTopology(i) == MeshTopology.Triangles) tris += n / 3;
                            }
                            if (tris > start)
                            {
                                parts.Add($"{r.name}={tris - start}");
                                materials.UnionWith(r.sharedMaterials);
                            }
                        }
                        if (model == "ZAZ968M")
                            Debug.Log($"ZAZ parts {mode} {parts.Count} {materials.Count} " + string.Join("|", parts));
                        var ms = new double[21];
                        for (int i = -5; i < ms.Length; i++)
                        {
                            var clock = System.Diagnostics.Stopwatch.StartNew();
                            cam.Render();
                            RenderTexture.active = rt;
                            buffer.ReadPixels(new Rect(480, 300, 1, 1), 0, 0, false);
                            if (i >= 0) ms[i] = clock.Elapsed.TotalMilliseconds;
                        }
                        Array.Sort(ms);
                        Debug.Log($"ZAZ compare {model} {mode} visible {tris} tris {draws} submeshes, 960x600 render + readback median {ms[10]:F3} ms");
                    }
                    Object.Destroy(car);
                    yield return null;
                }
            }
            finally
            {
                VehicleLod.Mode = VehicleLod.Detail.Auto;
                RenderTexture.active = active;
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(buffer);
            }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void Preview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathToCar);
            var car = Object.Instantiate(prefab);
            var audio = car.GetComponent<VehicleAudio>();
            var mix = audio.engineBank.CreateMixer();
            var start = audio.ignitionClip;
            var starter = new float[start.samples];
            Assert.AreEqual(48000, start.frequency);
            Assert.AreEqual(1, start.channels);
            Assert.IsTrue(start.GetData(starter, 0));
            using (var output = new BinaryWriter(File.Create("Artifacts/ZAZ968M/MeMZ968.f32")))
            {
                foreach (float sample in starter) output.Write(sample);
                var buf = new float[480];
                for (int i = 0; i < 850; i++)
                {
                    float rpm = i < 130 ? 800 : i < 347 ? Mathf.Lerp(800, 3710, (i - 130) / 217f) : i < 371 ? Mathf.Lerp(3710, 2370, (i - 347) / 24f)
                        : i < 560 ? Mathf.Lerp(2370, 3900, (i - 371) / 189f) : Mathf.Lerp(3900, 800, (i - 560) / 228f);
                    float load = i < 130 || (i >= 347 && i < 371) || i > 560 ? 0f : .93f;
                    mix.SetControls(rpm, load);
                    mix.Render(buf);
                    foreach (float sample in buf) output.Write(sample * Mathf.Clamp01(i / 6f) * Mathf.Clamp01((850 - i) / 12f));
                }
            }
            var asyncWas = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.69f, .72f, .8f);
            var sun = new GameObject("Key").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(3, -5, -4));
            sun.intensity = 1.05f;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.26f, .31f, .365f, 0);
            cam.nearClipPlane = .02f;
            var rt = RenderTexture.GetTemporary(1296, 864, 24);
            var original = RenderTexture.active;
            var img = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            try
            {
                cam.targetTexture = rt;
                void Shot(string name, Vector3 from, Vector3 at, float angle = 23f)
                {
                    cam.transform.position = from;
                    cam.transform.LookAt(at);
                    cam.fieldOfView = angle;
                    cam.Render();
                    RenderTexture.active = rt;
                    img.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    img.Apply();
                    File.WriteAllBytes("Artifacts/ZAZ968M/Game" + name + ".png", img.EncodeToPNG());
                }
                var dirt = car.GetComponent<VehicleGrime>();
                var cover = car.GetComponent<VehicleSnowCover>();
                var panel = car.GetComponent<VehicleInteractions>();
                var paint = car.GetComponent<VehiclePaint>();
                var from = new Vector3(-3.94f, 2.1f, 4.7f);
                var at = new Vector3(0, .66f, -.08f);
                dirt.Percent = 0;
                Shot("Icon", from, at, 26);
                cam.backgroundColor = new Color(.27f, .32f, .39f);
                car.GetComponent<VehicleController>().InstallPlates();
                Shot("Front", from, at, 26);
                Shot("Rear", new Vector3(4.21f, 2.25f, -5.1f), at, 26);
                Shot("Driver", new Vector3(-.315f, 1.16f, -.24f), new Vector3(-.185f, .9f, .53f), 68);
                foreach (int value in new[] { 50, 100 })
                {
                    dirt.Percent = value;
                    Shot("Dust" + value, from, at, 26);
                }
                dirt.Percent = 25;
                cover.SetInitialPercent(100);
                Shot("Snow", from, at, 26);
                car.GetComponent<VehicleController>().SetEngineRunning(true);
                panel.SetWipersEnabled(true);
                for (int i = 0; i < 90; i++) panel.Advance(.1f);
                Shot("Wipe", new Vector3(.1f, 1.92f, 3.4f), new Vector3(0, 1.16f, .53f), 25);
                cover.SetInitialPercent(0);
                dirt.Percent = 0;
                panel.RestoreParkedPanels(51);
                Shot("Open", new Vector3(-5f, 3.55f, 5.75f), new Vector3(0, .79f, 0), 27);
                Shot("Engine", new Vector3(.3f, 2.1f, -3.15f), new Vector3(0, .78f, -1.5f), 36f);
                Shot("Boot", new Vector3(.3f, 2.15f, 3), new Vector3(0, .74f, 1.15f), 36f);
                panel.RestoreParkedPanels(0);
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                damage.ApplyImpact(new Vector3(-.5f, .5f, 1.78f), Vector3.back, 14);
                Shot("Crush", from, at, 26);
                damage.Restore();
                Shot("Repaired", from, at, 26);
                Assert.IsTrue(car.GetComponentsInChildren<MeshRenderer>().All(r => r.sharedMaterials.All(m => m && m.shader.isSupported)));
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncWas;
                RenderTexture.active = original; cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(img);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
