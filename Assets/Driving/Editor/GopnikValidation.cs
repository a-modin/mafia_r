using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class GopnikValidation
    {
        const string Output = "Artifacts/Gopnik/";
        static GopnikValidation()
        {
            EditorApplication.update += Poll;
            TestRunnerApi.RegisterTestCallback(new Results());
        }

        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Output + "stop.request"))
            {
                File.Delete(Output + "stop.request");
                SessionState.SetBool("GopnikTests", false);
                EditorApplication.isPlaying = false;
                return;
            }
            if (File.Exists(Output + "tests.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "tests.request");
                SessionState.SetBool("GopnikTests", true);
                ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                    testMode = TestMode.EditMode,
                    testNames = new[] { "Driving.Tests.GopnikTests", "Driving.Tests.BoxingOpponentTests" }
                }));
            }
            if (SessionState.GetBool("GopnikTests", false)) return;
            if (!File.Exists(Output + "play.request")) return;
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.SetFloat("GopnikPlayDeadline", (float)EditorApplication.timeSinceStartup + 90f);
                EditorApplication.isPaused = false;
                var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                EditorWindow.GetWindow(gameView).Show();
                EditorApplication.isPlaying = true;
                return;
            }
            EditorApplication.isPaused = false;
            EditorApplication.QueuePlayerLoopUpdate();
            Application.runInBackground = true;
            if ((Time.timeSinceLevelLoad < 3f || Time.frameCount < 20) &&
                EditorApplication.timeSinceStartup < SessionState.GetFloat("GopnikPlayDeadline", 0f)) return;
            File.Delete(Output + "play.request");
            try { CheckPlacement(); }
            catch (Exception e) { File.WriteAllText(Output + "play.txt", "FAIL: " + e); Debug.LogException(e); }
            EditorApplication.isPlaying = false;
        }

        static void CheckPlacement()
        {
            var resident = Array.Find(UnityEngine.Object.FindObjectsByType<GopnikResident>(FindObjectsSortMode.None),
                candidate => candidate.enabled);
            Require(resident, "Resident missing in game scene");
            var walker = resident.GetComponent<WalkingPlayer>();
            var opponent = resident.GetComponent<BoxingOpponent>();
            var driver = UnityEngine.Object.FindFirstObjectByType<VehicleInput>();
            Require(driver && driver.walker, "Player missing");
            Require(walker.IsWalking && walker.controller.isGrounded,
                $"Resident must stand on the ground: walking={walker.IsWalking}, grounded={walker.controller.isGrounded}, position={resident.transform.position}, frames={Time.frameCount}");
            Require(walker.animator.isHuman && walker.animator.avatar.isValid, "Humanoid rig invalid");
            Require(!opponent.Retaliating && !walker.InGuard, "Resident must be peaceful before being hit");
            float entranceDistance = float.PositiveInfinity;
            foreach (var door in UnityEngine.Object.FindObjectsByType<EntranceDoor>(FindObjectsSortMode.None))
                entranceDistance = Mathf.Min(entranceDistance, Vector3.Distance(resident.transform.position, door.transform.position));
            float playerDistance = Vector3.Distance(resident.transform.position, driver.walker.transform.position);
            Require(entranceDistance < 4f, "Resident is too far from an entrance");
            Require(playerDistance < 20f, "Resident is too far from the player start");
            var overlapping = Physics.OverlapCapsule(resident.transform.position + Vector3.up * .35f,
                resident.transform.position + Vector3.up * 1.4f, .27f, ~0, QueryTriggerInteraction.Ignore);
            Require(!Array.Exists(overlapping, c => !c.transform.IsChildOf(resident.transform)), "Resident overlaps scenery");
            var rig = walker.animator;
            var head = rig.GetBoneTransform(HumanBodyBones.Head).position;
            var feet = (rig.GetBoneTransform(HumanBodyBones.LeftFoot).position + rig.GetBoneTransform(HumanBodyBones.RightFoot).position) * .5f;
            Require(head.y - feet.y > 1.2f && head.y - feet.y < 1.9f, "Animated height is incorrect");
            float sole = float.PositiveInfinity;
            var baked = new Mesh();
            try
            {
                foreach (var skin in walker.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(baked);
                    foreach (var vertex in baked.vertices)
                        sole = Mathf.Min(sole, (skin.transform.position + skin.transform.rotation * vertex).y);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(baked); }
            Require(Physics.Raycast(new Vector3(feet.x, resident.transform.position.y + .2f, feet.z),
                Vector3.down, out var floor, .6f, ~0, QueryTriggerInteraction.Ignore), "Ground below soles missing");
            float soleGap = sole - floor.point.y;
            float playerHeight = GopnikInstaller.VisibleBounds(driver.walker.visual.gameObject).size.y;
            float residentHeight = GopnikInstaller.VisibleBounds(walker.visual.gameObject).size.y;
            Require(Mathf.Abs(playerHeight - residentHeight) < .04f,
                $"Resident and player heights differ: player={playerHeight:F3}m resident={residentHeight:F3}m");
            Render(resident.transform, head);
            Require(soleGap >= -.025f && soleGap < .015f, $"Visible soles must meet the ground: gap={soleGap:F4}m");
            File.WriteAllText(Output + "play.txt", $"PASS: grounded humanoid; peaceful idle; no scenery overlap; player height={playerHeight:F3}m; resident height={residentHeight:F3}m; sole gap={soleGap:F4}m; entrance distance={entranceDistance:F2}m; player distance={playerDistance:F2}m; position={resident.transform.position}; head={head}; feet={feet}.\n");
        }

        static void Render(Transform resident, Vector3 head)
        {
            var go = new GameObject("Gopnik validation camera");
            var camera = go.AddComponent<Camera>();
            var target = new RenderTexture(1200, 1000, 24);
            var texture = new Texture2D(1200, 1000, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var position = resident.position;
                camera.transform.position = position + resident.forward * 4f + resident.right * 2f + Vector3.up * 1.8f;
                camera.transform.LookAt(Vector3.Lerp(position, head, .55f));
                camera.fieldOfView = 46f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1200, 1000), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Output + "resident.png", texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(go);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        static void Require(bool value, string message) { if (!value) throw new Exception(message); }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                if (!SessionState.GetBool("GopnikTests", false)) return;
                SessionState.SetBool("GopnikTests", false);
                File.WriteAllText(Output + "tests.txt", $"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}\n");
                TestRunnerApi.SaveResultToFile(result, Output + "tests.xml");
            }
        }
    }
}
