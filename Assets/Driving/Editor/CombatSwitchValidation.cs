using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class CombatSwitchValidation
    {
        const string Folder="Artifacts/CombatSandbox/";
        static int stage;
        static double deadline;
        static string original;
        static CombatSandbox arena;
        static CombatSandbox.CombatMode previousMode;
        static SceneModeSwitch switcher;
        static CombatSwitchValidation() => EditorApplication.update+=Poll;
        static void Poll()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if(stage==0)
            {
                if(!File.Exists(Folder+"switch.request") || !EditorApplication.isPlaying) return;
                File.Delete(Folder+"switch.request");
                original=SceneManager.GetActiveScene().path;
                if(original==SceneModeSwitch.CombatPath) original=SceneModeSwitch.GamePath;
                switcher=UnityEngine.Object.FindFirstObjectByType<SceneModeSwitch>();
                if(!switcher) { Complete("FAIL: Scene switcher missing"); return; }
                stage=1; deadline=EditorApplication.timeSinceStartup+90;
                switcher.SwitchTo(SceneModeSwitch.CombatPath);
            }
            if(EditorApplication.timeSinceStartup>deadline) { Complete("FAIL: scene switching timed out at stage "+stage); return; }
            try
            {
                string current=SceneManager.GetActiveScene().path;
                if(stage==1 && current==SceneModeSwitch.CombatPath)
                {
                    arena=UnityEngine.Object.FindFirstObjectByType<CombatSandbox>();
                    if(!arena || !Camera.main) return;
                    previousMode=arena.mode; arena.mode=CombatSandbox.CombatMode.Action;
                    stage=2; switcher.SwitchTo(original);
                }
                else if(stage==2 && current==original)
                {
                    Require(!arena.gameObject.activeInHierarchy,"Arena did not suspend");
                    Require(Camera.main && Camera.main.gameObject.scene.path==original,"Original camera did not resume");
                    stage=3; switcher.SwitchTo(SceneModeSwitch.CombatPath);
                }
                else if(stage==3 && current==SceneModeSwitch.CombatPath)
                {
                    Require(arena==UnityEngine.Object.FindFirstObjectByType<CombatSandbox>(),"Arena recreated instead of resumed");
                    Require(arena.mode==CombatSandbox.CombatMode.Action,"Arena state lost");
                    Require(Camera.main && Camera.main.gameObject.scene.path==SceneModeSwitch.CombatPath,"Combat camera did not resume");
                    arena.mode=previousMode; arena.ResetRound();
                    stage=4; switcher.SwitchTo(original);
                }
                else if(stage==4 && current==original)
                    Complete("PASS: game -> combat -> game -> combat -> game; suspended roots; correct active cameras; combat state preserved; returned to original scene.");
            }
            catch(Exception ex) { Complete("FAIL: "+ex); }
        }
        static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
        static void Complete(string result)
        {
            File.WriteAllText(Folder+"switch-validation.txt",result); stage=0;
            Debug.Log(result);
        }
    }
}
