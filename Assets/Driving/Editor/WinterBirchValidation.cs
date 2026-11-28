using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Driving.Editor
{
    [InitializeOnLoad] public static class WinterBirchValidation
    {
        public const string Folder="Artifacts/WinterBirch/";
        static WinterBirchValidation() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            var request=Folder+"command.txt";
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(request))return;
            var command=File.ReadAllText(request).Trim();File.Delete(request);
            try {
                if(command=="tests")Tests();
                else if(command=="play")EditorApplication.isPlaying=true;
                else if(command=="stop")EditorApplication.isPlaying=false;
                else {
                    var type=typeof(WinterBirchValidation).Assembly.GetType("Driving.Editor.WinterBirchInstaller",true);
                    type.GetMethod(char.ToUpperInvariant(command[0])+command.Substring(1),BindingFlags.Public|BindingFlags.Static).Invoke(null,null);
                }
                File.WriteAllText(Folder+"result.txt",command+" PASS "+DateTime.UtcNow.ToString("O"));
            }catch(Exception e) { File.WriteAllText(Folder+"result.txt",command+" FAIL\n"+e);Debug.LogException(e); }
        }
        static void Tests()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode before tests");
            var original=SceneManager.GetActiveScene();var path=original.path;
            Directory.CreateDirectory("Backups/BeforeWinterBirches");
            if(!File.Exists("Backups/BeforeWinterBirches/BeforeTests.unity"))EditorSceneManager.SaveScene(original,"Backups/BeforeWinterBirches/BeforeTests.unity",true);
            if(original.isDirty)EditorSceneManager.SaveScene(original);
            var type=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Driving.Tests").GetType("Driving.Tests.WinterBirchTests");
            int passed=0,failed=0;string report="";
            try {
                foreach(var m in type.GetMethods().Where(m=>m.GetCustomAttributes(false).Any(a=>a.GetType().Name=="TestAttribute"))) {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                    try { m.Invoke(Activator.CreateInstance(type),null);passed++;report+="PASS "+m.Name+"\n"; }
                    catch(Exception e) { failed++;report+="FAIL "+m.Name+"\n"+(e.InnerException??e)+"\n"; }
                }
            }finally { if(!string.IsNullOrEmpty(path))EditorSceneManager.OpenScene(path); }
            File.WriteAllText(Folder+"tests.txt",report+$"\nPassed={passed}; Failed={failed}\n");
            if(failed>0)throw new Exception("Winter birch tests failed: "+failed);
        }
    }
}
