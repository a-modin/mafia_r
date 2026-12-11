using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class EngineCharringValidation
    {
        const string Output = "Artifacts/VAZ2107_EngineFit/";
        static EngineCharringValidation()
        {
            EditorApplication.update += Poll;
            TestRunnerApi.RegisterTestCallback(new Results());
        }
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Output + "charring-tests.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(Output + "charring-tests.request");
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                testMode = TestMode.EditMode, testNames = new[] { "Driving.Tests.EngineCharringTests" }
            }));
        }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                TestRunnerApi.SaveResultToFile(result, Output + "charring-tests.xml");
            }
        }
    }
}
