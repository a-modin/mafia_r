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
    public sealed class ZjPreview
    {
        const string PathToCar = "Assets/Driving/Models/ZJ/ZJ Parked.prefab";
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
                File.WriteAllBytes("Artifacts/ZJ/" + tag + ".png", img.EncodeToPNG());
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
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.transform.Find("ZJ"));
            var view = new GameObject("ZJ snow camera").AddComponent<Camera>();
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
            void Shot(string name, Vector3 from, float angle, float height = .99f)
            {
                view.transform.position = car.transform.TransformPoint(from);
                view.transform.LookAt(car.transform.TransformPoint(0, height, -.135f), car.transform.up);
                view.fieldOfView = angle * 1.31f;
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
                    view.orthographicSize = 1.78f;
                    view.transform.position = car.transform.TransformPoint(0, 6, -.135f);
                    view.transform.rotation = Quaternion.LookRotation(-car.transform.up, car.transform.right);
                    Frame(view, "SnowTop" + mode);
                    view.orthographic = false;
                    Shot("Left" + mode, new Vector3(-4.58f, 4.23f, 1.55f), 28);
                    Shot("Right" + mode, new Vector3(4.1f, 3.99f, -2.96f), 28);
                    Shot("Side" + mode, new Vector3(-5.3f, 2.44f, .52f), 28);
                    // The cap reaches its contact surface at 50%. Below that only the mask changes.
                    car.GetComponent<VehiclePaint>().Apply(1);
                    foreach (int percent in new[] { 0, 10, 25, 40, 50, 51, 65, 100 })
                    {
                        snow.SetRemainingPercent(percent);
                        Assert.AreEqual(percent, snow.RemainingPercent);
                        string label = $"{mode}{percent:D3}";
                        view.orthographic = true;
                        view.transform.position = car.transform.TransformPoint(0, 6, -.135f);
                        view.transform.rotation = Quaternion.LookRotation(-car.transform.up, car.transform.right);
                        Frame(view, "SnowTop" + label);
                        view.orthographic = false;
                        Shot("Near" + label, new Vector3(-3.2f, 5.5f, 1.4f), 25);
                        Shot("Far" + label, new Vector3(3.2f, 5.5f, -1.4f), 25);
                    }
                    car.GetComponent<VehiclePaint>().Apply(0);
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
                view.transform.position = car.transform.TransformPoint(.01f, 2.3f, 3.65f);
                view.transform.LookAt(car.transform.TransformPoint(0, 1.33f, .52f));
                view.fieldOfView = 29;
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
            var car = input.vehicles.Single(c => c.transform.Find("ZJ"));
            Object.FindFirstObjectByType<SparringArena>().SetSnow(0);
            car.GetComponent<VehicleGrime>().Percent = 7;
            var view = new GameObject("ZJ camera").AddComponent<Camera>();
            view.CopyFrom(Camera.main);
            view.enabled = false;
            view.orthographic = false;
            view.nearClipPlane = .03f;
            view.fieldOfView = 26;
            var rt = RenderTexture.GetTemporary(1440, 900, 24);
            view.targetTexture = rt;
            try
            {
                view.transform.position = car.transform.TransformPoint(-4.9f, 2.23f, 6.55f);
                view.transform.LookAt(car.transform.TransformPoint(.08f, .88f, -.12f));
                VehicleLod.Mode = VehicleLod.Detail.Full;
                yield return new WaitForSecondsRealtime(.65f);
                yield return new WaitForSecondsRealtime(.52f);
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
                view.transform.position = car.transform.TransformPoint(-2.28f, 1.58f, .59f);
                view.transform.LookAt(car.transform.TransformPoint(-.435f, 1.255f, -.04f));
                view.fieldOfView = 34;
                Frame(view, "Seated");
                controls.SetWindowsOpen(false);
                var paint = car.GetComponent<VehiclePaint>();
                paint.Apply(1);
                var grime = car.GetComponent<VehicleGrime>();
                grime.Percent = 0;
                grime.Tinting = new VehicleWindowTint { front = 10, rear = 60 };
                yield return new WaitForSecondsRealtime(1.3f);
                // The next car along the row is between the lens and the Jeep.
                void Profile(string label, float distance, float height, float forward, float fov)
                {
                    view.nearClipPlane = distance - 1.65f;
                    view.transform.position = car.transform.TransformPoint(-distance, height, forward);
                    view.transform.LookAt(car.transform.TransformPoint(0, .83f, -.09f), car.transform.up);
                    view.fieldOfView = fov;
                    Frame(view, label);
                }
                Profile("ArenaSideGuard", 6f, 1.31f, .54f, 33);
                paint.BrushGuardInstalled = false;
                Profile("ArenaSide", 6f, 1.31f, .54f, 33);
                Profile("ArenaProfile", 11.6f, .98f, -.03f, 16.4f);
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
            cam.transform.position = new Vector3(-5, 2.6f, 6.55f);
            cam.transform.LookAt(Vector3.up * .95f);
            var rt = RenderTexture.GetTemporary(960, 600, 24);
            cam.targetTexture = rt;
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(3, -5, -4));
            var buffer = new Texture2D(1, 1);
            var active = RenderTexture.active;
            using var calls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 12);
            try
            {
                cam.enabled = true;
                for (int j = 0; j < 8; j++) yield return null;
                Debug.Log($"ZJ profile empty draw calls {calls.LastValue} valid {calls.Valid}");
                cam.enabled = false;
                foreach (string model in new[] { "ZJ", "VAZ2107" })
                {
                    var path = $"Assets/Driving/Models/{model}/{model} Parked.prefab";
                    var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                    car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    if (model == "ZJ") car.GetComponent<VehiclePaint>().BrushGuardInstalled = true;
                    car.GetComponent<Rigidbody>().useGravity = false;
                    car.GetComponent<VehicleSnowCover>().SetInitialPercent(0);
                    foreach (var mode in new[] { VehicleLod.Detail.Full, VehicleLod.Detail.Low })
                    {
                        VehicleLod.Mode = mode;
                        yield return new WaitForSecondsRealtime(.6f);
                        cam.enabled = true;
                        for (int j = 0; j < 8; j++) yield return null;
                        Debug.Log($"ZJ profile {model} {mode} draw calls {calls.LastValue} valid {calls.Valid}");
                        cam.enabled = false;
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
                        if (model == "ZJ")
                            Debug.Log($"ZJ parts {mode} {parts.Count} {materials.Count} " + string.Join("|", parts));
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
                        Debug.Log($"ZJ compare {model} {mode} visible {tris} tris {draws} submeshes, 960x600 render + readback median {ms[10]:F3} ms");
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
                    File.WriteAllBytes("Artifacts/ZJ/Game" + name + ".png", img.EncodeToPNG());
                }
                var dirt = car.GetComponent<VehicleGrime>();
                var cover = car.GetComponent<VehicleSnowCover>();
                var panel = car.GetComponent<VehicleInteractions>();
                var paint = car.GetComponent<VehiclePaint>();
                var from = new Vector3(-4.84f, 2.89f, 6.69f);
                var at = new Vector3(0, .909f, -.10f);
                dirt.Percent = 0;
                Shot("Icon", from, at, 26);
                cam.backgroundColor = new Color(.27f, .32f, .39f);
                car.GetComponent<VehicleController>().InstallPlates();
                Shot("Front", from, at, 26);
                // Fixed transverse camera for comparing wheel centres and bodywork.
                var side = RenderTexture.GetTemporary(1620, 734, 24);
                try
                {
                    cam.targetTexture = side;
                    cam.orthographic = true;
                    cam.orthographicSize = 1.135f;
                    cam.transform.position = new Vector3(-8, .86f, -.095f);
                    cam.transform.rotation = Quaternion.LookRotation(Vector3.right);
                    Frame(cam, "SideGreen");
                    paint.Apply(1);
                    dirt.Tinting = new VehicleWindowTint { rear = 60, front = 10, windshield = 5 };
                    cam.backgroundColor = new Color(.73f, .765f, .8f);
                    Frame(cam, "SideBlack");
                    paint.BrushGuardInstalled = true;
                    Frame(cam, "SideGuard");
                    paint.BrushGuardInstalled = false;
                    dirt.Tinting = default;
                    paint.Apply(0);
                }
                finally
                {
                    cam.backgroundColor = new Color(.27f, .32f, .39f);
                    cam.orthographic = false;
                    cam.targetTexture = rt;
                    RenderTexture.ReleaseTemporary(side);
                }
                paint.BrushGuardInstalled = true;
                Shot("Guard", from, at, 26);
                Shot("GuardDetail", new Vector3(-1.28f,1.36f,4.59f),new Vector3(0,.71f,2.12f),32);
                paint.Apply(1);
                Shot("Black", from, at, 26);
                for (int i = 0; i < paint.palette.Length; i++)
                {
                    paint.Apply(i);
                    Shot("Colour" + i, from, at, 26);
                }
                paint.Apply(0);
                dirt.Tinting = new VehicleWindowTint { rear = 95, front = 45, windshield = 15 };
                Shot("Tint", from, at, 26);
                dirt.Tinting = new VehicleWindowTint { rear = 100, front = 100, windshield = 100 };
                Shot("TintMax", from, at, 26);
                dirt.Tinting = default;
                Shot("Broadside", new Vector3(-8.9f, 1.27f, -.16f), at, 24);
                Shot("Rear", new Vector3(5.44f, 2.7f, -6.86f), at, 26);
                Shot("Driver", new Vector3(-.403f, 1.349f, -.125f), new Vector3(-.32f, 1.115f, .61f), 68);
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
                Shot("Wipe", new Vector3(.1f, 2.91f, 3.92f), new Vector3(0, 1.33f, .53f), 25);
                cover.SetInitialPercent(0);
                dirt.Percent = 0;
                panel.RestoreParkedPanels(63);
                Shot("Open", new Vector3(-6.1f, 4.2f, 7.24f), new Vector3(0, 1.03f, 0), 27);
                Shot("Engine", new Vector3(.18f, 2.46f, 3.43f), new Vector3(0, .99f, 1.47f), 36f);
                Shot("Boot", new Vector3(.14f, 1.49f, -4.48f), new Vector3(0, 1.2f, -1.33f), 36f);
                panel.RestoreParkedPanels(0);
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0;
                damage.ApplyImpact(new Vector3(-.69f, .84f, 2.22f), Vector3.back, 14);
                Shot("Crush", from, at, 26);
                Shot("CrushTop", new Vector3(.01f, 4.65f, 1.99f), new Vector3(0, .8f, 1.71f), 27);
                damage.Restore();
                Shot("Repaired", from, at, 26);
                Shot("RepairedTop", new Vector3(.01f, 4.65f, 1.99f), new Vector3(0, .8f, 1.71f), 27);
                damage.ApplyImpact(new Vector3(.71f, .81f, -2.52f), Vector3.forward, 13);
                Shot("RearCrush", new Vector3(5.44f, 2.7f, -6.86f), at, 26);
                Shot("RearCrushTop", new Vector3(.01f, 4.65f, -2.2f), new Vector3(0, .8f, -1.96f), 27);
                damage.Restore();
                Shot("RearRepaired", new Vector3(5.44f, 2.7f, -6.86f), at, 26);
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
