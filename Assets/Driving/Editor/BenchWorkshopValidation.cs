using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class BenchWorkshopValidation
    {
        const string Folder = "Artifacts/BenchWorkshop/";
        static BenchWorkshopValidation()
        {
            EditorApplication.update += Poll;
            TestRunnerApi.RegisterTestCallback(new Results());
        }
        static void Poll()
        {
            string request = Folder + "command.txt";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(request)) return;
            string command = File.ReadAllText(request).Trim();
            File.Delete(request);
            if (command == "create") { BenchWorkshopEditor.CreateScene(); return; }
            if (command == "test" || command == "all" || command == "bench")
            {
                var api = ScriptableObject.CreateInstance<TestRunnerApi>();
                api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode,
                    testNames = command == "all" ? null : command == "bench" ? new[] { "Driving.Tests.BenchWorkshopTests" } :
                        new[] { "Driving.Tests.BenchWorkshopTests", "Driving.Tests.SceneModeSwitchTests" } }));
            }
        }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Folder + "tests.txt", $"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}\n{result.Message}\n{result.StackTrace}");
                TestRunnerApi.SaveResultToFile(result, Folder + "tests.xml");
            }
        }
    }
}
