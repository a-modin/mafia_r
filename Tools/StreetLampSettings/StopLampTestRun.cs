using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
namespace Driving.Editor
{
    [InitializeOnLoad]
    static class StopLampTestRun
    {
        static StopLampTestRun() => EditorApplication.update += Stop;
        static void Stop()
        {
            var property=typeof(TestRunnerApi).GetProperty("m_testJobDataHolder",BindingFlags.Static|BindingFlags.NonPublic);
            var holder=property.GetValue(null);
            var runners=(IEnumerable)holder.GetType().GetMethod("GetAllRunners").Invoke(holder,null);
            foreach(var runner in runners)runner.GetType().GetMethod("CancelRun").Invoke(runner,null);
            EditorApplication.update-=Stop;
            System.IO.File.WriteAllText("Artifacts/StreetLampSettings/cancelled.txt","Cancellation requested for all active test runs.");
        }
    }
}
