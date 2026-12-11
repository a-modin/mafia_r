using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class FootstepAudioValidation
    {
        const string Output = "Artifacts/SnowFootstepAudio/";
        static FootstepAudioValidation()
        {
            EditorApplication.update += Poll;
            TestRunnerApi.RegisterTestCallback(new Results());
        }
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Output + "tests.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            string scope = File.ReadAllText(Output + "tests.request").Trim();
            File.Delete(Output + "tests.request");
            if (scope == "all")
            {
                File.WriteAllText(Output + "tests.txt", "REFUSED: full suite contains scene builders; run it only in an isolated project copy.\n");
                return;
            }
            SessionState.SetBool("SnowFootstepTestRun", true);
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                testMode = TestMode.EditMode,
                testNames = new[] { "Driving.Tests.FootstepAudioTests", "Driving.Tests.DeformableSnowTests.FootstepsAlternateAndKeepSpacingAcrossFrameRates" }
            }));
        }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                if (!SessionState.GetBool("SnowFootstepTestRun", false)) return;
                SessionState.SetBool("SnowFootstepTestRun", false);
                Directory.CreateDirectory(Output);
                File.WriteAllText(Output + "tests.txt", $"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}\n");
                TestRunnerApi.SaveResultToFile(result, Output + "tests.xml");
            }
        }
    }
}
