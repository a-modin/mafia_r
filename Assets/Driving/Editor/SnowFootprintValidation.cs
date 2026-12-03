using System.IO;
using UnityEditor;
using UnityEngine;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class SnowFootprintValidation
    {
        static SnowFootprintValidation() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            const string request="Artifacts/SnowFootprints/validate.request";
            if(!File.Exists(request)||!EditorApplication.isPlaying||EditorApplication.isCompiling) return;
            File.Delete(request);
            Object.FindFirstObjectByType<VehicleInput>().walker.gameObject.AddComponent<SnowWalkingCheck>();
        }
    }
    // Explicitly invoked Play Mode check; never saved with the scene.
    public sealed class SnowWalkingCheck : MonoBehaviour
    {
        WalkingPlayer walker; VehicleInput input; SnowFootprints feet;
        float time; int stationaryCount=-1;
        void Start()
        {
            input=Object.FindFirstObjectByType<VehicleInput>(); walker=GetComponent<WalkingPlayer>(); feet=GetComponent<SnowFootprints>();
            if(input.vehicle && !input.ExitVehicle()) { Debug.LogError("Footprint validation: exit blocked"); Destroy(this); return; }
            input.enabled=false; walker.enabled=false;
        }
        void Update()
        {
            time+=Time.deltaTime;
            Vector2 movement=time<2.5f?Vector2.up:time<3.5f?new Vector2(0.4f,1):time<4.5f?Vector2.down:Vector2.zero;
            walker.Move(movement,Time.deltaTime);
            if(time>4.7f && stationaryCount<0) stationaryCount=feet.FootprintCount;
            if(time<5.5f) return;
            string report="Metal Play Mode: walked forward, curved, reversed, stopped.\n"+
                "Footprints="+feet.FootprintCount+", stationary start="+stationaryCount+", stationary end="+feet.FootprintCount+"\n"+
                "Grounded="+walker.controller.isGrounded+", position="+transform.position+"\n"+
                "PASS="+(feet.FootprintCount>15 && stationaryCount==feet.FootprintCount && walker.controller.isGrounded);
            File.WriteAllText("Artifacts/SnowFootprints/play-validation.txt",report);
            SnowPrototypeTools.Capture("footprints-game");
            var go=new GameObject("Temporary footprint detail camera"); var view=go.AddComponent<Camera>();
            view.CopyFrom(Camera.main); view.enabled=false; view.orthographicSize=2.5f;
            go.transform.rotation=Quaternion.Euler(60,0,0);
            go.transform.position=transform.position-Vector3.forward*3-view.transform.forward*10;
            try { SnowPrototypeTools.Capture("footprints-detail",view); } finally { Destroy(go); }
            walker.enabled=true; input.enabled=true; Destroy(this);
        }
    }
}
