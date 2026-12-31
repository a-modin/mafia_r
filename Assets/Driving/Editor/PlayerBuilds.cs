using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
namespace Driving.Editor
{
    public static class PlayerBuilds
    {
        static readonly string[] Scenes={SceneModeSwitch.LoadingPath,SceneModeSwitch.StartupPath,SceneModeSwitch.CourtyardPath,SceneModeSwitch.GamePath,SceneModeSwitch.DamagePath,SceneModeSwitch.RagdollPath,SceneModeSwitch.ViewerPath,SceneModeSwitch.WorkshopPath,SceneModeSwitch.BenchWorkshopPath,SceneModeSwitch.CombatPath,SceneModeSwitch.StreetWorkshopPath,SceneModeSwitch.BusPath,SceneModeSwitch.SoundPath,SceneModeSwitch.TrafficPath};
        [MenuItem("Driving/Build Windows")]
        public static void Windows()=>Build(BuildTarget.StandaloneWindows64,"Builds/Updated/Windows/Drive 01.exe");
        [MenuItem("Driving/Build macOS")]
        public static void Mac()=>Build(BuildTarget.StandaloneOSX,"Builds/Updated/macOS/Drive 01.app");
        static void Build(BuildTarget target,string output)
        {
            foreach(string scene in Scenes)
                if(!File.Exists(scene)) throw new InvalidOperationException("Missing scene: "+scene);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report=BuildPipeline.BuildPlayer(Scenes,output,target,BuildOptions.None);
            if(report.summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed: "+report.summary.result);
            Debug.Log("BUILD_READY: "+output);
        }
    }
}
