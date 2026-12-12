using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    public static class CombatSandboxTools
    {
        public const string ScenePath="Assets/Driving/Scenes/CombatSandbox.unity";
        const string Report="Artifacts/CombatSandbox/validation.txt";
        static double started;
        const string ValidationKey="Driving.CombatSandbox.Validating";
        [InitializeOnLoadMethod]
        static void ResumeValidation()
        {
            if(SessionState.GetBool(ValidationKey,false)) EditorApplication.playModeStateChanged+=OnPlayMode;
        }
        [MenuItem("Driving/Combat/Open comparison arena")]
        public static void Open()
        {
            if(EditorApplication.isPlaying) { Debug.LogWarning("Сначала останови Play Mode."); return; }
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if(!File.Exists(ScenePath)) Build();
            EditorSceneManager.OpenScene(ScenePath);
        }
        public static void Build()
        {
            var previous=SceneManager.GetActiveScene();
            bool additive=!string.IsNullOrEmpty(previous.path);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,additive?NewSceneMode.Additive:NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            var arena=new GameObject("Combat sandbox").AddComponent<CombatSandbox>();
            const string folder="Assets/Driving/Models/TripoHero/";
            arena.heroPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(folder+"Hero.fbx");
            arena.heroController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder+"Hero.controller");
            EditorSceneManager.SaveScene(scene,ScenePath);
            if(additive) EditorSceneManager.CloseScene(scene,true);
            if(previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
        // Batch entry point. Never opens or saves the driving scene.
        public static void Validate()
        {
            Directory.CreateDirectory("Artifacts/CombatSandbox");
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(ValidationKey,true);
            EditorApplication.playModeStateChanged+=OnPlayMode;
            EditorApplication.isPlaying=true;
        }
        static void OnPlayMode(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(ValidationKey,false) || state!=PlayModeStateChange.EnteredPlayMode) return;
            started=EditorApplication.timeSinceStartup;
            EditorApplication.update+=Check;
        }
        static void Check()
        {
            if(Time.timeSinceLevelLoad<.5f && EditorApplication.timeSinceStartup-started<15) return;
            EditorApplication.update-=Check;
            try
            {
                var arena=UnityEngine.Object.FindFirstObjectByType<CombatSandbox>();
                Require(arena,"Arena missing");
                var player=GameObject.Find("Игрок");
                Require(player && player.GetComponent<CharacterController>().isGrounded,"Player must stand on floor");
                var walker=player.GetComponent<WalkingPlayer>();
                Require(walker && walker.animator.isHuman && walker.animator.runtimeAnimatorController &&
                    walker.GetComponentInChildren<SkinnedMeshRenderer>(), "Animated hero missing");
                walker.MoveWithStick(Vector2.right,Quaternion.identity,.2f,true);
                Require(walker.IsRunning && player.transform.position.x>0 && walker.animator.GetBool("Running"),"Hero must run");
                Require(GameObject.Find("Враг: обход справа"),"Flanker missing");
                Require(Physics.Linecast(new Vector3(-2,1,-9),new Vector3(-2,1,-3),out var hit) && hit.collider.name=="Укрытие у старта","Cover must block a shot");
                arena.coverEnabled=false; arena.ResetRound();
                Require(!Physics.Linecast(new Vector3(-2,1,-9),new Vector3(-2,1,-3)),"Disabling cover must clear the shot");
                arena.coverEnabled=true; arena.mode=CombatSandbox.CombatMode.Tactical; arena.ResetRound();
                Require(Physics.Linecast(new Vector3(-2,1,-9),new Vector3(-2,1,-3)),"Restart must restore cover");
                Require(Mathf.CeilToInt(100/CombatSandbox.Settings(CombatSandbox.CombatMode.Tactical).damage)==3,"Tactical survival");
                Require(Mathf.CeilToInt(100/CombatSandbox.Settings(CombatSandbox.CombatMode.Balanced).damage)==5,"Balanced survival");
                Require(Mathf.CeilToInt(100/CombatSandbox.Settings(CombatSandbox.CombatMode.Action).damage)==10,"Action survival");
                Require(Camera.main && Camera.main.orthographic,"Top-down camera missing");
                var enemy=GameObject.Find("Враг: обход справа");
                enemy.transform.position=new Vector3(-2,.95f,-3); Physics.SyncTransforms();
                var origin=new Vector3(-2,1.1f,-9);
                for(int i=0;i<3;i++) arena.FirePlayer(origin,Vector3.forward,0);
                arena.AdvanceRounds(.2f);
                Require(arena.AliveEnemies==3,"Cover must protect the target from player bullets");
                arena.coverEnabled=false; arena.ResetRound();
                enemy.transform.position=new Vector3(-2,.95f,-3); Physics.SyncTransforms();
                for(int i=0;i<3;i++) arena.FirePlayer(origin,Vector3.forward,0);
                arena.AdvanceRounds(.01f);
                Require(arena.AliveEnemies==3,"No damage before arrival");
                arena.AdvanceRounds(.2f);
                Require(arena.AliveEnemies==2,"Three unobstructed player hits must defeat an enemy");
                arena.coverEnabled=true; arena.ResetRound();
                Require(arena.AliveEnemies==3 && arena.PlayerHealth==100,"Restart must restore enemies and player");
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var camera=Camera.main;
                    var target=new RenderTexture(1280,900,24);
                    var old=RenderTexture.active;
                    var image=new Texture2D(1280,900,TextureFormat.RGB24,false);
                    try
                    {
                        camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
                        image.ReadPixels(new Rect(0,0,1280,900),0,0); image.Apply();
                        File.WriteAllBytes("Artifacts/CombatSandbox/arena.png",image.EncodeToPNG());
                    }
                    finally { camera.targetTexture=null; RenderTexture.active=old; UnityEngine.Object.Destroy(image); target.Release(); UnityEngine.Object.Destroy(target); }
                }
                File.WriteAllText(Report,"PASS: Play Mode startup; grounded player; flanker; physical cover blocks fire; disabled cover clears fire; restart restores cover; 3/5/10 hit survival; top-down camera; bullets blocked by cover; three hits defeat enemy; restart restores combatants.\n");
                Finish(0);
            }
            catch(Exception ex) { File.WriteAllText(Report,"FAIL: "+ex); Debug.LogException(ex); Finish(1); }
        }
        static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
        static void Finish(int code)
        {
            SessionState.SetBool(ValidationKey,false);
            EditorApplication.playModeStateChanged-=OnPlayMode;
            EditorApplication.isPlaying=false;
            EditorApplication.delayCall+=()=>EditorApplication.Exit(code);
        }
    }
}
