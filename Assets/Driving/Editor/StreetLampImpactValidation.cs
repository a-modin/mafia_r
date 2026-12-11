using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class StreetLampImpactValidation
    {
        const string Output = "Artifacts/StreetLampImpact/";
        static StreetLampImpactValidation()
        {
            EditorApplication.update += Poll;
            TestRunnerApi.RegisterTestCallback(new Results());
        }
        static GameObject probe, probeCar;
        static float probeStarted;
        static VehicleInput crashInput;
        static StreetLampImpact crashLamp;
        static float crashStarted, impactAt, peakSpeed;
        static int captureFrame;
        static MeshFilter crashFilter;
        static Vector3[] originalPoints, originalHood;
        static MeshFilter hood;
        static System.Text.StringBuilder crashReport;
        static void AdvanceRealCrash()
        {
            if (!crashLamp || !crashInput || !crashInput.vehicle) return;
            var car = crashInput.vehicle;
            peakSpeed = Mathf.Max(peakSpeed, car.SpeedKph);
            if (impactAt == 0 && crashLamp.BendDegrees > 0) { impactAt = Time.time; car.SetInput(0,0,true); }
            float elapsed = impactAt > 0 ? Time.time - impactAt : -1;
            if (impactAt > 0 && elapsed >= captureFrame * .1f && captureFrame < 15)
            {
                var renderer = crashFilter.GetComponent<Renderer>();
                var points = crashFilter.sharedMesh.vertices;
                float moved = 0, screenX = 0;
                var camera = Camera.main;
                for (int i = 0; i < originalPoints.Length; i++)
                {
                    var position = crashFilter.transform.TransformPoint(points[i]);
                    moved = Mathf.Max(moved, Vector3.Distance(position, originalPoints[i]));
                    if (camera) screenX = Mathf.Max(screenX, Mathf.Abs(camera.WorldToScreenPoint(position).x - camera.WorldToScreenPoint(originalPoints[i]).x));
                }
                float hoodDent = 0f;
                var hoodPoints = hood.sharedMesh.vertices;
                for (int i = 0; i < originalHood.Length; i++)
                    hoodDent = Mathf.Max(hoodDent, hood.transform.TransformVector(hoodPoints[i] - originalHood[i]).magnitude);
                var snow = Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None);
                var bulb = crashLamp.GetComponentInChildren<Light>(true);
                var sparks = bulb.GetComponentInChildren<ParticleSystem>();
                crashReport.AppendLine($"light={bulb.enabled}, intensity={bulb.intensity:F2}, sparks={sparks?.particleCount}");
                crashReport.AppendLine($"t={elapsed:F3}, speedPeak={peakSpeed:F2}kph, bend={crashLamp.BendDegrees:F3}, meshDisplacement={moved:F3}, lateralPixels={screenX:F1}, hoodDent={hoodDent:F3}m, staticBatch={renderer.isPartOfStaticBatch}, clumps={snow.Count(c => !c.IsCrumb)}, crumbs={snow.Count(c => c.IsCrumb)}");
                File.WriteAllText(Output + "real-crash.txt", crashReport.ToString());
                ScreenCapture.CaptureScreenshot(Output + "real-crash-" + captureFrame + ".png");
                captureFrame++;
            }
            if ((impactAt > 0 && elapsed > 3.6f) || Time.time - crashStarted > 20)
            {
                crashInput.enabled = true;
                crashInput = null; crashLamp = null;
            }
        }
        static void Poll()
        {
            if (EditorApplication.isPlaying && File.Exists(Output + "real-crash.request") && Time.timeSinceLevelLoad > 3)
            {
                File.Delete(Output + "real-crash.request");
                crashInput = Object.FindFirstObjectByType<VehicleInput>();
                crashLamp = Object.FindObjectsByType<StreetLampImpact>(FindObjectsSortMode.None).First(x=>x.name=="Parking crash-test street light");
                crashFilter = crashLamp.transform.Find("Imported lamp visual").GetComponentInChildren<MeshFilter>();
                hood = crashInput.vehicle.GetComponentsInChildren<MeshFilter>().First(f => f.name == "Hood");
                originalHood = hood.sharedMesh.vertices;
                originalPoints = crashFilter.sharedMesh.vertices.Select(v=>crashFilter.transform.TransformPoint(v)).ToArray();
                crashReport = new System.Text.StringBuilder();
                crashReport.AppendLine($"readable={crashFilter.sharedMesh.isReadable}, vertices={originalPoints.Length}, lamp={crashLamp.transform.position}, scale={crashFilter.transform.lossyScale}");
                var bulbBefore = crashLamp.GetComponentInChildren<Light>(true);
                crashReport.AppendLine($"Before impact: lit={bulbBefore.isActiveAndEnabled}, intensity={bulbBefore.intensity:F2}");
                crashInput.enabled = false;
                crashInput.vehicle.SetEngineRunning(true);
                crashInput.vehicle.SetInput(1,0,false);
                crashStarted = Time.time; impactAt = 0; peakSpeed=0; captureFrame=0;
            }
            if (EditorApplication.isPlaying) AdvanceRealCrash();
            if (EditorApplication.isPlaying && File.Exists(Output + "collision.request"))
            {
                File.Delete(Output + "collision.request");
                BeginCollisionProbe();
            }
            if (EditorApplication.isPlaying && probe && Time.time - probeStarted > 1f)
            {
                var impact = probe.GetComponent<StreetLampImpact>();
                var model = probe.transform.Find("Imported lamp visual").GetComponent<MeshFilter>();
                float tip = model.sharedMesh.vertices[2].x;
                File.WriteAllText(Output + "collision.txt", $"tipX={tip}, bend={impact.BendDegrees}, snowShed={impact.SnowShed}\n");
                Object.Destroy(probe); Object.Destroy(probeCar);
                probe = null;
            }
            if (EditorApplication.isPlaying && Time.timeSinceLevelLoad > 3 && File.Exists(Output + "inspect.request"))
            {
                File.Delete(Output + "inspect.request");
                var input = Object.FindFirstObjectByType<VehicleInput>();
                var lamps = Object.FindObjectsByType<StreetLampImpact>(FindObjectsSortMode.None);
                File.WriteAllText(Output + "runtime.txt", $"car={input.vehicle?.name}, position={input.vehicle?.transform.position}, walking={input.walker.IsWalking}, seatedParent={input.walker.transform.parent?.name}, lamps={lamps.Length}\n");
                var testLamp = Object.FindObjectsByType<StreetLampImpact>(FindObjectsSortMode.None).FirstOrDefault(x => x.name == "Parking crash-test street light");
                if (testLamp && input.vehicle)
                {
                    var delta = testLamp.transform.position - input.vehicle.transform.position;
                    File.WriteAllText(Output + "parking-runtime.txt", $"car={input.vehicle.transform.position}, lamp={testLamp.transform.position}, ahead={Vector3.Dot(delta, input.vehicle.transform.forward)}, lateral={Vector3.Dot(delta, input.vehicle.transform.right)}, snow={testLamp.transform.Find("Снег на плафоне").GetComponent<Renderer>().enabled}, collider={testLamp.GetComponent<Collider>().enabled}, seated={!input.walker.IsWalking && input.walker.transform.parent == input.vehicle.transform}\n");
                }
                if (testLamp)
                {
                    var filter = testLamp.transform.Find("Imported lamp visual").GetComponentInChildren<MeshFilter>();
                    File.WriteAllText(Output + "shaft-heights.txt", string.Join("\n", filter.sharedMesh.vertices.Select(v=>testLamp.transform.InverseTransformPoint(filter.transform.TransformPoint(v))).Where(v=>v.y<2f).GroupBy(v=>Mathf.Round(v.y*100f)/100f).OrderBy(g=>g.Key).Select(g=>$"{g.Key}: {g.Count()} vertices")));
                }
                ScreenCapture.CaptureScreenshot(Output + (testLamp ? "parking-lot.png" : "ring-road.png"));
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Output + "parking.request"))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
                File.Delete(Output + "parking.request");
                SetupParking();
                EditorApplication.isPlaying = true;
                return;
            }
            if (File.Exists(Output + "preview.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "preview.request");
                Setup();
                EditorApplication.isPlaying = true;
                return;
            }
            if (!File.Exists(Output + "tests.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            var command = File.ReadAllText(Output + "tests.request").Trim();
            File.Delete(Output + "tests.request");
            SessionState.SetString("LampImpactTestRun", command);
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                testMode = TestMode.EditMode,
                testNames = command == "all" ? null : new[] { "Driving.Tests.StreetLampImpactTests", "Driving.Tests.StreetLampImpactPlayTests" }
            }));
        }
        static void BeginCollisionProbe()
        {
            probe = new GameObject("Lamp collision probe");
            probe.transform.position = new Vector3(0, 1000, 0);
            var filter = new GameObject("Imported lamp visual").AddComponent<MeshFilter>();
            filter.transform.SetParent(probe.transform, false);
            filter.sharedMesh = new Mesh { vertices = new[] { Vector3.zero, new Vector3(.06f, 0, 0), new Vector3(0, 6.8f, 0) }, triangles = new[] { 0, 1, 2 } };
            var collider = probe.AddComponent<BoxCollider>(); collider.center = Vector3.up * 3.4f; collider.size = new Vector3(.15f, 6.8f, .15f);
            probe.AddComponent<StreetLampImpact>().Configure(null, null);
            probeCar = new GameObject("Lamp probe car");
            probeCar.transform.position = probe.transform.position + new Vector3(-2, .5f, 0);
            probeCar.AddComponent<BoxCollider>();
            var body = probeCar.AddComponent<Rigidbody>(); body.useGravity = false;
            var car = probeCar.AddComponent<VehicleController>(); car.enabled = false;
            body.linearVelocity = Vector3.right * 12f;
            probeStarted = Time.time;
        }
        [MenuItem("Driving/Lamps/Prepare ring road crash test")]
        public static void Setup()
        {
            var scene = EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            var input = Object.FindObjectsByType<VehicleInput>(FindObjectsSortMode.None).First(x => x.gameObject.scene == scene);
            var car = input.vehicle ? input.vehicle : input.vehicles.First(x => x);
            Directory.CreateDirectory(Output);
            if (!File.Exists(Output + "before-ring-spawn.unity")) EditorSceneManager.SaveScene(scene, Output + "before-ring-spawn.unity", true);
            input.startOnFoot = false;
            input.vehicle = car;
            car.transform.SetPositionAndRotation(new Vector3(180f, .08f, RingRoad.HalfLength - RingRoad.StreetHalfWidth), Quaternion.Euler(0, -90, 0));
            car.CaptureSpawnPose();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Output + "spawn.txt", "Player seated in " + car.name + " at " + car.transform.position + "; heading west along the northern ring road.\n");
        }
        [MenuItem("Driving/Lamps/Prepare parking lot crash test")]
        public static void SetupParking()
        {
            var scene = EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            Directory.CreateDirectory(Output);
            if (!File.Exists(Output + "before-parking-spawn.unity")) EditorSceneManager.SaveScene(scene, Output + "before-parking-spawn.unity", true);
            var input = Object.FindObjectsByType<VehicleInput>(FindObjectsSortMode.None).First(x => x.gameObject.scene == scene);
            var world = Object.FindObjectsByType<WorldAtmosphere>(FindObjectsSortMode.None).First(x => x.gameObject.scene == scene);
            var lamp = world.transform.Find("Parking crash-test street light");
            if (!lamp)
            {
                var template = world.streetLights.First(x => x && x.transform.parent.Find("Imported lamp visual")).transform.parent;
                lamp = Object.Instantiate(template, world.transform, false);
                lamp.name = "Parking crash-test street light";
                var light = lamp.GetComponentInChildren<Light>();
                world.streetLights = world.streetLights.Append(light).ToArray();
                var bulb = lamp.Find("Warm lamp").GetComponent<Renderer>();
                if (bulb) world.streetBulbs = world.streetBulbs.Append(bulb).ToArray();
                if (!lamp.TryGetComponent<Collider>(out _))
                {
                    var shaft = lamp.gameObject.AddComponent<CapsuleCollider>();
                    shaft.radius = .165f; shaft.height = 6.6f;
                    shaft.center = new Vector3(-.01f, 3.3f, .0065f);
                }
            }
            float z = SnowRoadNetwork.PracticeLot.center.y;
            world.practiceImpactLight = lamp.GetComponentInChildren<Light>(true);
            lamp.SetPositionAndRotation(new Vector3(180f, 0f, z), Quaternion.Euler(0, 110f, 0));
            var car = input.vehicle ? input.vehicle : input.vehicles.First(x => x);
            input.startOnFoot = false; input.vehicle = car;
            car.transform.SetPositionAndRotation(new Vector3(145f, .08f, z), Quaternion.Euler(0, 90, 0));
            car.CaptureSpawnPose();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Output + "parking-spawn.txt", $"car={car.name}, position={car.transform.position}, forward={car.transform.forward}, lamp={lamp.position}, run-up=35m\n");
        }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                string run = SessionState.GetString("LampImpactTestRun", "");
                if (string.IsNullOrEmpty(run)) return;
                TestRunnerApi.SaveResultToFile(result, Output + run + ".xml");
                SessionState.EraseString("LampImpactTestRun");
            }
        }
    }
}
