using System.IO;
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class StreetLampSettingsValidation
    {
        const string Folder="Artifacts/StreetLampSettings/";
        static string run;
        static double runtimeAfter;
        static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static StreetLampSettingsValidation() { EditorApplication.update+=Poll;TestRunnerApi.RegisterTestCallback(new Results()); }
        static void Poll()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if(File.Exists(Folder+"runtime.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Folder+"runtime.request");
                EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
                SessionState.SetBool("LampSettingsRuntime",true);EditorApplication.isPlaying=true;return;
            }
            if(SessionState.GetBool("LampSettingsRuntime",false) && EditorApplication.isPlaying)
            {
                if(runtimeAfter==0) { runtimeAfter=EditorApplication.timeSinceStartup+6;return; }
                if(EditorApplication.timeSinceStartup<runtimeAfter)return;
                SessionState.SetBool("LampSettingsRuntime",false);runtimeAfter=0;
                try { ValidateRuntime(); }
                catch(Exception e) { File.WriteAllText(Folder+"runtime.txt",e.ToString());Debug.LogException(e); }
                return;
            }
            if(EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Folder+"tests.request")) return;
            run=File.ReadAllText(Folder+"tests.request").Trim();File.Delete(Folder+"tests.request");
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter{testMode=TestMode.EditMode,
                testNames=run=="all" ? null : new[]{"Driving.Tests.StreetLampSettingsTests","Driving.Tests.SnowAndLightsTests.StreetLampAgeingDistribution","Driving.Tests.SnowAndLightsTests.TwoCourtyardLampsDipTwiceThenThreeTimes"}}));
        }
        static void ValidateRuntime()
        {
            var editor=UnityEngine.Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>();
            var tracked=(System.Collections.IDictionary)typeof(CourtyardObjectEditor).GetField("byRoot",Hidden).GetValue(editor);
            object chosen=null;GameObject post=null;
            foreach(System.Collections.DictionaryEntry pair in tracked)
            {
                var root=((Transform)pair.Key).gameObject;
                if(root.activeInHierarchy && root.TryGetComponent<StreetLampImpact>(out _) && root.GetComponentInChildren<Light>())
                { chosen=pair.Value;post=root;if(root.TryGetComponent<KioskStreetLamp>(out _))break; }
            }
            if(!post)throw new Exception("No selectable street lamp.");
            float hour=world.hour;var original=world.CaptureStreetLampSettings(post);
            try
            {
                world.hour=0;world.ApplyLighting();
                world.ApplyStreetLampSettings(post,new StreetLampSettings{colour=StreetLampSettings.Colour.Orange,condition=StreetLampSettings.Condition.Working});
                var light=post.GetComponentInChildren<Light>(true);
                if(light.color.r<light.color.b*2 || light.intensity<3)throw new Exception("Orange/working override failed in scene.");
                world.ApplyStreetLampSettings(post,new StreetLampSettings{colour=StreetLampSettings.Colour.White,condition=StreetLampSettings.Condition.Broken});
                if(light.intensity!=0)throw new Exception("Broken override failed in scene.");
                world.streetLights=world.streetLights.ToArray();
                world.ApplyStreetLampSettings(post,new StreetLampSettings{colour=StreetLampSettings.Colour.White,condition=StreetLampSettings.Condition.Dim});
                if(light.intensity<.7f || light.intensity>1.5f)throw new Exception("Dim override failed after rebuilding lamp states.");
                File.WriteAllText(Folder+"runtime.txt","PASS: individual orange/working, white/broken and white/dim settings work on actual selectable scene lamp, including light-array rebuild.\n");
            }
            finally { world.ApplyStreetLampSettings(post,original);world.hour=hour;world.ApplyLighting(); }
            var camera=editor.GetComponent<TopDownCamera>();camera.SetFreeMode(true);
            editor.transform.position=post.transform.position+new Vector3(9,9,-11);
            editor.transform.LookAt(post.transform.position+Vector3.up*3.5f);
            typeof(TopDownCamera).GetField("freeYaw",Hidden).SetValue(camera,editor.transform.eulerAngles.y);
            typeof(TopDownCamera).GetField("freePitch",Hidden).SetValue(camera,editor.transform.eulerAngles.x);
            typeof(CourtyardObjectEditor).GetField("selected",Hidden).SetValue(editor,chosen);
            typeof(CourtyardObjectEditor).GetMethod("SetOpen",Hidden).Invoke(editor,new object[]{true});
            typeof(CourtyardObjectEditor).GetField("scroll",Hidden).SetValue(editor,new Vector2(0,470));
            ScreenCapture.CaptureScreenshot(Folder+"lamp-settings-ui.png");
        }
        sealed class Results:ICallbacks
        {
            public void RunStarted(ITestAdaptor a){} public void TestStarted(ITestAdaptor a){} public void TestFinished(ITestResultAdaptor a){}
            public void RunFinished(ITestResultAdaptor result)
            {
                if(string.IsNullOrEmpty(run))return;
                File.WriteAllText(Folder+run+".txt",$"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}\n{result.Message}\n{result.StackTrace}");
                TestRunnerApi.SaveResultToFile(result,Folder+run+".xml");run=null;
            }
        }
    }
}
