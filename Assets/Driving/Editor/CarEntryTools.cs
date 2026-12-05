using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    // Local trial of the supplied Mixamo take; reports and pictures stay outside Assets.
    [InitializeOnLoad]
    public static class CarEntryTools
    {
        const string Folder = "Assets/Driving/Models/TripoHero/";
        const string Output = "Artifacts/CarEntry/";
        static CarEntryTools() { EditorApplication.update += Poll; TestRunnerApi.RegisterTestCallback(new Results()); }
        static void Poll()
        {
            if (!EditorApplication.isCompiling && !EditorApplication.isUpdating && EditorApplication.isPlaying && SessionState.GetBool("CarEntryPreview", false))
            {
                try { AdvancePreview(); }
                catch (Exception e) { SessionState.SetBool("CarEntryPreview", false); File.WriteAllText(Output + "play-error.txt", e.ToString()); Debug.LogException(e); }
                return;
            }
            var request = Output + "command.txt";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(request)) return;
            var command = File.ReadAllText(request).Trim();
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(request);
            try
            {
                if (command == "setup") Setup();
                if (command == "blender-entry") SetupBlenderEntry();
                if (command == "clean-bake") BlenderEntryBake.Bake();
                if (command == "probe") Probe();
                if (command == "validate") Validate();
                if (command == "tests") ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                    testMode = TestMode.EditMode,
                    testNames = new[] { "Driving.Tests.MixamoCarEntryTests", "Driving.Tests.SedanEntryTests", "Driving.Tests.EntryTimelineTests", "Driving.Tests.DeepMotionAnimationTests", "Driving.Tests.HeroAnimationTests", "Driving.Tests.VehicleInteractionsTests", "Driving.Tests.CameraControlsTests" }
                }));
                if (command == "preview") Preview();
                if (command == "contacts") { SessionState.SetBool("CarEntryContacts", true); Preview(); }
            }
            catch (Exception e) { File.WriteAllText(Output + "error.txt", e.ToString()); Debug.LogException(e); }
        }

        [MenuItem("Driving/Animations/Try imported car entry")]
        public static void Setup()
        {
            SetupEntry("Entering Car.fbx", "Entering Car", "MixamoEnterCar");
        }

        public static void SetupBlenderEntry()
        {
            SetupEntry("Car Entry Blender.fbx", "Car Entry Blender", "BlenderEnterCar");
        }

        static void SetupEntry(string fileName, string clipName, string stateName)
        {
            Directory.CreateDirectory(Output);
            string path = Folder + fileName;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = true;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            if (clips.Length != 1) throw new Exception("Expected one car entry take");
            var take = clips[0];
            take.name = clipName;
            take.loopTime = false;
            take.loopPose = false;
            take.lockRootRotation = true;
            take.keepOriginalOrientation = true;
            take.lockRootHeightY = true;
            take.keepOriginalPositionY = true;
            take.lockRootPositionXZ = true;
            take.keepOriginalPositionXZ = true;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__"));
            if (!clip.humanMotion) throw new Exception("Entry clip is not humanoid");
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "Hero.controller");
            var machine = controller.layers[0].stateMachine;
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
            if (!state) state = machine.AddState(stateName, new Vector3(500, 250));
            state.motion = clip;
            state.speed = 1f;
            state.writeDefaultValues = true;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            File.WriteAllText(Output + "setup.txt", $"PASS {clip.name}: humanoid={clip.humanMotion}, length={clip.length:F3}s, fps={clip.frameRate}, frames={take.firstFrame}..{take.lastFrame}");
            if (stateName == "MixamoEnterCar") Probe();
        }

        static void Probe()
        {
            var hero = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Hero.fbx"));
            try
            {
                hero.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                hero.transform.localScale = Vector3.one * 1.8f;
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Folder + "Hero.controller");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                var report = new StringBuilder();
                for (int i = 0; i <= 20; i++)
                {
                    animator.Play("MixamoEnterCar", 0, i / 20f);
                    animator.Update(0);
                    report.Append($"{i / 20f:F2} root={hero.transform.position:F3}");
                    foreach (var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.RightHand, HumanBodyBones.LeftHand })
                        report.Append($" {bone}={animator.GetBoneTransform(bone).position:F3}");
                    report.AppendLine();
                }
                File.WriteAllText(Output + "probe.txt", report.ToString());
            }
            finally { UnityEngine.Object.DestroyImmediate(hero); }
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static void Validate()
        {
            var report = new StringBuilder();
            foreach (string name in new[] { "VAZ2107", "MercedesW140" })
            {
                var car = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{name}/{name} Parked.prefab"));
                var root = new GameObject("Car entry validation walker");
                var driver = new GameObject("Car entry validation driver");
                var cameraObject = new GameObject("Car entry validation camera");
                try
                {
                    car.transform.SetPositionAndRotation(new Vector3(800, .65f, 800), Quaternion.Euler(0, 37, 0));
                    var vehicle = car.GetComponent<VehicleController>();
                    vehicle.body.isKinematic = true;
                    var panels = car.GetComponent<VehicleInteractions>();
                    var closedDoor = panels.panels[0].localRotation;
                    var walker = root.AddComponent<WalkingPlayer>();
                    var hero = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Hero.fbx"), root.transform);
                    hero.transform.localScale = Vector3.one * 1.8f;
                    walker.visual = hero.transform;
                    walker.animator = hero.GetComponent<Animator>();
                    walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Folder + "Hero.controller");
                    walker.SetWalking(true, car.transform.TransformPoint(new Vector3(-1.8f, -.04f, -.2f)));
                    walker.animator.Rebind();
                    walker.animator.Update(0);
                    var original = root.transform.position;
                    var input = driver.AddComponent<VehicleInput>();
                    input.vehicles = new[] { vehicle };
                    input.walker = walker;
                    Require(input.BeginEnterNearestVehicle(), "Entry did not start: " + name);
                    Require(!walker.controller.enabled && walker.ControlsLocked, "Entry must disable collision and controls");
                    var entry = hero.GetComponent<MixamoCarEntry>();
                    Require(entry, "Imported clip was not selected");
                    var camera = cameraObject.AddComponent<Camera>();
                    camera.orthographic = true;
                    camera.orthographicSize = 2.1f;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.26f, .3f, .36f);
                    camera.transform.position = car.transform.TransformPoint(new Vector3(-5, 2.4f, 3.1f));
                    camera.transform.LookAt(car.transform.TransformPoint(new Vector3(-.5f, .55f, -.1f)));
                    var light = cameraObject.AddComponent<Light>();
                    light.type = LightType.Directional;
                    light.intensity = 1.2f;
                    for (int frame = 0; frame < 480 && input.IsTransitioning; frame++)
                    {
                        input.AdvanceDoorTransition(1f / 60);
                        if (walker.animator.enabled)
                        {
                            walker.animator.Update(1f / 60);
                            entry.ApplyEntryPose();
                        }
                        Require(float.IsFinite(root.transform.position.x), "Invalid root position");
                        if (frame < 260) Require(input.vehicle == null, "Imported animation completed too early");
                        if (frame == 90 || frame == 150 || frame == 210 || frame == 270 || frame == 330 || frame == 390)
                            Capture(camera, $"{name}-{frame:000}", hero);
                    }
                    Require(!input.IsTransitioning && input.vehicle == vehicle && !walker.IsWalking, "Entry did not complete");
                    Require(root.transform.parent == car.transform && !walker.animator.enabled, "Seated pose must follow car and stay visible");
                    var target = car.transform.InverseTransformPoint(panels.panels[0].position) + new Vector3(.34f, panels.useZhiguliDrivingPose ? -.140f : -.195f, -.63f) + panels.driverSeatOffset;
                    if (panels.useZhiguliDrivingPose) target = car.transform.InverseTransformPoint(panels.panels[0].position) + new Vector3(.446584f, -.139389f, -.713257f);
                    var hips = car.transform.InverseTransformPoint(walker.animator.GetBoneTransform(HumanBodyBones.Hips).position);
                    File.WriteAllText(Output + name + "-pose.txt", $"target={target:F4} hips={hips:F4} leftFoot={car.transform.InverseTransformPoint(walker.animator.GetBoneTransform(HumanBodyBones.LeftFoot).position):F4} rightFoot={car.transform.InverseTransformPoint(walker.animator.GetBoneTransform(HumanBodyBones.RightFoot).position):F4} state={walker.animator.GetCurrentAnimatorStateInfo(0).shortNameHash} time={walker.animator.GetCurrentAnimatorStateInfo(0).normalizedTime}");
                    Require(Vector3.Distance(target, hips) < .025f, $"Seat mismatch: {name} target={target}, hip={hips}");
                    Require(Quaternion.Angle(panels.panels[0].localRotation, closedDoor) < .1f, "Door must close: " + name);
                    Capture(camera, name + "-seated", hero);
                    walker.SetWalking(true, original);
                    Require(walker.animator.enabled && walker.animator.speed == 1 && walker.controller.enabled && !walker.ControlsLocked, "Exit must restore walking playback");
                    walker.animator.Update(0);
                    Require(input.vehicle == vehicle, "Validation lost vehicle");
                    // OnDisable calls CancelAccess in play mode; invoke it explicitly in edit mode.
                    input.vehicle = null;
                    Require(input.BeginEnterNearestVehicle(), "Repeat entry did not start");
                    input.AdvanceDoorTransition(.3f);
                    typeof(VehicleInput).GetMethod("CancelAccess", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(input, null);
                    Require(!input.IsTransitioning && walker.controller.enabled && !walker.ControlsLocked && walker.animator.speed == 1, "Cancellation did not restore walking");
                    Require(Vector3.Distance(root.transform.position, original) < .001f, "Cancellation must restore original position");
                    report.AppendLine($"PASS {name}: imported entry at normal speed, exact seat, closed door, visible driver, walking restored, cancellation restored.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(driver);
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(car);
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                }
            }
            File.WriteAllText(Output + "validation.txt", report.ToString());
        }

        static void Capture(Camera camera, string name, GameObject hero = null)
        {
            // Bake before rendering multiple poses within one editor update;
            // otherwise Unity reuses its skinning cache from the first render.
            var skins = hero ? hero.GetComponentsInChildren<SkinnedMeshRenderer>() : Array.Empty<SkinnedMeshRenderer>();
            var snapshots = new System.Collections.Generic.List<GameObject>();
            var meshes = new System.Collections.Generic.List<Mesh>();
            foreach (var skin in skins)
            {
                var mesh = new Mesh();
                skin.BakeMesh(mesh);
                meshes.Add(mesh);
                var snapshot = new GameObject("Entry pose snapshot");
                // Baked humanoid vertices are in metres in the renderer's oriented frame.
                // The FBX mesh node carries an additional centimetre conversion.
                snapshot.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                snapshot.AddComponent<MeshFilter>().sharedMesh = mesh;
                snapshot.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                skin.enabled = false;
                snapshots.Add(snapshot);
            }
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1000, 700, 24);
            var texture = new Texture2D(1000, 700, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1000, 700), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Output + name + ".png", texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(texture);
                foreach (var snapshot in snapshots) UnityEngine.Object.DestroyImmediate(snapshot);
                foreach (var mesh in meshes) UnityEngine.Object.DestroyImmediate(mesh);
                foreach (var skin in skins) skin.enabled = true;
            }
        }

        static void Preview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            SessionState.SetBool("CarEntryPreview", true);
            EditorApplication.isPlaying = true;
        }

        static VehicleInput previewInput;
        static double previewStarted;
        static int previewStage;
        static bool observedWalk;
        static Quaternion previewClosedDoor;
        static StringBuilder previewReport;
        static BlenderEntryBake.PlaybackCheck sourceCheck;
        static void AdvancePreview()
        {
            if (!previewInput)
            {
                if (Time.timeSinceLevelLoad < 1f) return;
                previewInput = UnityEngine.Object.FindFirstObjectByType<VehicleInput>();
                if (!previewInput || !previewInput.walker || !previewInput.walker.IsWalking) return;
                var car = previewInput.vehicles.First(v => v && v.name.Contains("2107"));
                var place = car.transform.TransformPoint(new Vector3(-2.2f, 0, -1.35f));
                if (Physics.Raycast(place + Vector3.up * 3, Vector3.down, out var floor, 6, ~0, QueryTriggerInteraction.Ignore)) place.y = floor.point.y + .04f;
                previewInput.walker.SetWalking(true, place);
                previewInput.walker.transform.rotation = car.transform.rotation * Quaternion.Euler(0, 90, 0);
                previewInput.walker.animator.Update(0);
                var camera = Camera.main.GetComponent<TopDownCamera>();
                camera.orbitDistance = 5.5f;
                camera.SetOrbitMode(true);
                previewClosedDoor = car.GetComponent<VehicleInteractions>().panels[0].localRotation;
                previewReport = new StringBuilder();
                sourceCheck = new BlenderEntryBake.PlaybackCheck(car.transform,car.GetComponent<VehicleInteractions>().panels[0],previewInput.walker.animator.transform);
                Require(previewInput.BeginEnterNearestVehicle(), "Play mode entry did not start");
                Require(Vector3.Distance(place,previewInput.walker.transform.position)<.005f,"Walker jumped on entry input");
                observedWalk = false;
                previewStarted = EditorApplication.timeSinceStartup;
                previewStage = 0;
                return;
            }
            double elapsed = EditorApplication.timeSinceStartup - previewStarted;
            bool contacts = SessionState.GetBool("CarEntryContacts", false);
            var playback = previewInput.walker.animator.GetComponent<MixamoCarEntry>();
            if (previewInput.IsTransitioning && playback && !playback.DirectPlayback)
            {
                var rigDuringApproach = previewInput.walker.animator;
                if (rigDuringApproach.enabled && rigDuringApproach.GetCurrentAnimatorStateInfo(0).IsName("Walk"))
                    observedWalk = true;
                var approachDoor = previewInput.TransitionVehicle.GetComponent<VehicleInteractions>().panels[0];
                Require(Quaternion.Angle(previewClosedDoor, approachDoor.localRotation)<.1f,"Door opened during approach");
            }
            if (!contacts && previewInput.IsTransitioning && playback && playback.DirectPlayback)
            {
                sourceCheck.Check(playback.Progress);
                float frame = 1f + playback.Progress * 156f;
                var vehicle = previewInput.TransitionVehicle;
                var panel = vehicle.GetComponent<VehicleInteractions>().panels[0];
                float angle = Quaternion.Angle(previewClosedDoor, panel.localRotation);
                previewReport.AppendLine($"{frame:F3} {angle:F3}");
                if (previewStage < 3 && frame >= new[] { 35f, 80f, 113f }[previewStage])
                {
                    CaptureContacts(vehicle.transform, previewStage);
                    previewStage++;
                }
            }
            if (contacts && previewStage < 6 && playback && playback.DirectPlayback
                && playback.Progress >= new[] { .20f, .30f, .40f, .50f, .60f, .78f }[previewStage])
            {
                CaptureContacts(previewInput.TransitionVehicle.transform, previewStage);
                previewStage++;
            }
            if (previewInput.IsTransitioning && elapsed < 20) return;
            Require(!previewInput.IsTransitioning && previewInput.vehicle && !previewInput.walker.IsWalking, "Play mode entry did not complete");
            var seatedCar = previewInput.vehicle;
            var rig = previewInput.walker.animator;
            Require(!rig.enabled && previewInput.walker.visual.gameObject.activeInHierarchy, "Play mode lost visible driver");
            Require(observedWalk, "Walk animation missing during approach");
            Require(previewStage >= 3, "Missing direct playback samples");
            var seatedPanel = seatedCar.GetComponent<VehicleInteractions>().panels[0];
            Require(Quaternion.Angle(previewClosedDoor, seatedPanel.localRotation) < .1f, "Driver door did not close");
            foreach (var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                previewReport.AppendLine($"{bone} {seatedCar.transform.InverseTransformPoint(rig.GetBoneTransform(bone).position):F4}");
            var drivingCamera = Camera.main.GetComponent<TopDownCamera>();
            drivingCamera.SetOrbitMode(false);
            float drivingHeight = drivingCamera.heightDistance * drivingCamera.HeightScale * Mathf.Sin(60f*Mathf.Deg2Rad);
            Require(Mathf.Abs(drivingHeight-28f)<.01f,"Unexpected driving camera height: "+drivingHeight);
            previewReport.AppendLine($"Walk observed before entry; driving camera height {drivingHeight:F2} m");
            sourceCheck.Check(1f);
            previewReport.AppendLine($"Compared {sourceCheck.Samples} samples to Blender, max bone error {sourceCheck.BoneError:F5} m, door error {sourceCheck.DoorError:F5} m / {sourceCheck.AngleError:F3} deg");
            File.WriteAllText(Output + "blender-door-play.txt", previewReport.ToString());
            Capture(Camera.main, "play-seated");
            Require(previewInput.ExitVehicle(), "Play mode exit blocked");
            Require(rig.enabled && rig.speed == 1 && previewInput.walker.IsWalking, "Play mode walking not restored");
            File.WriteAllText(Output + "play-validation.txt", $"PASS: entered {seatedCar.name} with supplied clip in Play Mode; visible seated driver, closed door, exited, normal walking restored. Ready for E beside the driver's door.");
            SessionState.SetBool("CarEntryPreview", false);
            SessionState.SetBool("CarEntryContacts", false);
            previewInput = null;
        }

        static void CaptureContacts(Transform car, int stage)
        {
            var camera = Camera.main;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            bool ortho = camera.orthographic;
            float size = camera.orthographicSize;
            float fov = camera.fieldOfView;
            try
            {
                camera.fieldOfView = 40;
                camera.orthographic = false;
                camera.transform.position = car.TransformPoint(new Vector3(-3.3f, 1.55f, -1.65f));
                camera.transform.LookAt(car.TransformPoint(new Vector3(-.7f, .8f, .15f)));
                Capture(camera, $"contact-{stage}-side", previewInput.walker.visual.gameObject);
                camera.orthographic = true;
                camera.orthographicSize = 1.25f;
                camera.transform.position = car.TransformPoint(new Vector3(-3.2f, 3.1f, .8f));
                camera.transform.LookAt(car.TransformPoint(new Vector3(-.65f, .7f, .10f)));
                Capture(camera, $"contact-{stage}-above", previewInput.walker.visual.gameObject);
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.orthographic = ortho;
                camera.orthographicSize = size;
                camera.fieldOfView = fov;
            }
        }

        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                Directory.CreateDirectory(Output);
                File.WriteAllText(Output + "tests.txt", $"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}");
                TestRunnerApi.SaveResultToFile(result, Output + "tests.xml");
            }
        }
    }
}
