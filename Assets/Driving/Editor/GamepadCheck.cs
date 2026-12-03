using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class GamepadCheck
    {
        static GamepadCheck() => EditorApplication.update += Poll;
        static void Poll()
        {
            const string folder="Artifacts/DualSense/";
            string file=folder+"command.txt";
            if(!File.Exists(file)||EditorApplication.isCompiling||EditorApplication.isUpdating) return;
            string command=File.ReadAllText(file).Trim(); File.Delete(file);
            if(command=="quit")
            {
                if(EditorApplication.isPlaying) { File.WriteAllText(folder+"result.txt","Stop Play mode before restart"); return; }
                EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets(); EditorApplication.Exit(0); return;
            }
            if(command=="damagepreview")
            {
                var driver=Object.FindFirstObjectByType<VehicleInput>();
                var car=driver.vehicle ? driver.vehicle : driver.vehicles[0]; var damage=car.GetComponent<VehicleDamage>();
                Renderer pane=null; foreach(var r in car.GetComponentsInChildren<Renderer>()) if(r.name=="Glass_FL_Main") pane=r;
                var go=new GameObject("Damage preview camera"); var view=go.AddComponent<Camera>();
                view.CopyFrom(Camera.main); view.enabled=false; view.orthographic=false; view.fieldOfView=48;
                go.transform.position=car.transform.position-car.transform.right*5+Vector3.up*2.4f+car.transform.forward*3;
                go.transform.LookAt(car.transform.position+Vector3.up*.8f);
                try
                {
                    damage.ApplyImpact(pane.bounds.center,car.transform.right,12);
                    SnowPrototypeTools.Capture("damage-preview",view);
                    File.WriteAllText("Artifacts/VehicleDamage/preview.txt","Broken panes="+damage.BrokenGlassCount+"; render complete");
                }
                finally { damage.Restore(); Object.DestroyImmediate(go); }
                return;
            }
            var result=new StringBuilder();
            result.AppendLine("Playing: "+EditorApplication.isPlaying);
#if ENABLE_INPUT_SYSTEM
            result.AppendLine("Input System backend: enabled");
#else
            result.AppendLine("Input System backend: DISABLED — restart required");
#endif
            foreach(var device in InputSystem.devices) result.AppendLine(device.displayName+" | "+device.layout+" | enabled="+device.enabled);
            result.AppendLine("Gamepad connected: "+GamepadControls.Connected);
            File.WriteAllText(folder+"result.txt",result.ToString());
        }
    }
}
