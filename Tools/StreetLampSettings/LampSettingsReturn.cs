using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Driving.Editor
{
    public static class LampSettingsReturn
    {
        public static void Open()
        {
            var scene=EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            var roots=scene.GetRootGameObjects();
            if(roots.Count(r=>r.name.StartsWith("Courtyard dumpster "))!=3)
                throw new System.Exception("Expected three preserved containers.");
            File.WriteAllText("Artifacts/StreetLampSettings/returned-scene.txt","PASS: original courtyard opened; three containers present; no scene rebuild or save performed.\n");
        }
    }
}
