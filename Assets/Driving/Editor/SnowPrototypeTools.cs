using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class SnowPrototypeTools
    {
        const string Folder="Artifacts/DeformableSnow/";
        static SnowPrototypeTools() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            string path=Folder+"command.txt";
            if(!File.Exists(path)||EditorApplication.isCompiling||EditorApplication.isUpdating) return;
            string command=File.ReadAllText(path).Trim(); File.Delete(path);
            try
            {
                if(command=="install" && !EditorApplication.isPlayingOrWillChangePlaymode) { Install(); EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); AssetDatabase.SaveAssets(); }
                if(command=="play") EditorApplication.isPlaying=true;
                if(command=="stop") EditorApplication.isPlaying=false;
                if(command=="capture") Capture("game-camera");
                if(command=="inspect-mesh")
                {
                    var cam=Camera.main;
                    var meshView=SceneMeshView.For(cam);
                    try {
                        foreach(SceneMeshView.Mode mode in System.Enum.GetValues(typeof(SceneMeshView.Mode)))
                        { meshView.SetMode(mode); Capture("mesh-"+mode,cam); }
                    } finally { meshView.SetMode(SceneMeshView.Mode.Normal); }
                }
                if(command=="driving-mode" && EditorApplication.isPlaying)
                    Object.FindFirstObjectByType<SceneModeSwitch>().SendMessage("SwitchTo",SceneModeSwitch.GamePath);
                if(command=="height-check")
                {
                    var snow=DeformableSnow.Active;
                    var tile=snow.transform.Find("Snow 24,24").GetComponent<MeshFilter>();
                    float original=snow.SnowHeight;
                    float VertexHeight() => tile.transform.TransformPoint(tile.sharedMesh.vertices[0]).y;
                    try
                    {
                        snow.SetSnowHeight(.10f);
                        float low=VertexHeight();
                        snow.SetSnowHeight(.60f);
                        float high=VertexHeight();
                        if(high-low<.08f) throw new System.Exception("Snow geometry failed to rise");
                        Debug.Log($"Snow slider mesh check: {low:F3} m -> {high:F3} m");
                    }
                    finally { snow.SetSnowHeight(original); }
                }
                if(command=="plough-check")
                {
                    var snow=DeformableSnow.Active;
                    var tile=snow.transform.Find("Snow 24,24").GetComponent<MeshFilter>();
                    float initial=snow.SnowHeight;
                    try
                    {
                        snow.SetSnowHeight(.30f);
                        var pristine=tile.sharedMesh;
                        // Centred over one grid column and two rows in the swept strip.
                        float crest=Mathf.Max(snow.UndisturbedDepthAt(122.5f,122.1875f),
                            snow.UndisturbedDepthAt(122.5f,121.875f));
                        foreach(float bottom in new[]{crest-.11f,crest-.12f})
                        {
                            snow.PushSnow(new Vector2(122.5f,122.5f),Vector2.up,.2f,Vector2.one*bottom,1.4f);
                            snow.SendMessage("FlushPloughedSnow");
                            if(tile.sharedMesh!=pristine)
                                throw new System.Exception("Snow moved at or below 12 cm above the tyre");
                        }
                        for(int n=0;n<16;n++)
                            snow.PushSnow(new Vector2(122.5f,121+n*.15f),Vector2.up,.85f,Vector2.zero,1.4f);
                        snow.SendMessage("FlushPloughedSnow");
                        var vertices=tile.sharedMesh.vertices;
                        if(!vertices.Any(v=>v.z<3 && v.y<-.2f) || !vertices.Any(v=>v.z>3 && v.y+snow.SnowHeight>snow.UndisturbedDepthAt(120+v.x,120+v.z)+.05f))
                            throw new System.Exception("Expected a deep cut and a raised leading bank");
                        Debug.Log("Plough check passed: deep cut and raised bank");
                    }
                    finally { snow.SetSnowHeight(initial); }
                }
                if(command=="track-check")
                {
                    var snow=DeformableSnow.Active;
                    var ground=snow.transform.Find("Snow 1,-4").GetComponent<MeshFilter>();
                    var original=ground.sharedMesh;
                    snow.Stamp(new Vector3(6,0,-19),new Vector3(6,0,-16),Vector3.right,Vector3.right);
                    snow.Flush();
                    var block=new MaterialPropertyBlock();
                    ground.GetComponent<Renderer>().GetPropertyBlock(block);
                    var mask=(Texture2D)block.GetTexture("_TrackMask");
                    if(!mask || original!=ground.sharedMesh || mask.GetPixel(12,24).r<.5f)
                        throw new System.Exception("Missing wheel impression or changed mesh");
                    var before=mask.GetPixel(12,24);
                    snow.Stamp(new Vector3(6,0,-19),new Vector3(6,0,-16),Vector3.right,Vector3.right,skid:1);
                    snow.Flush();
                    var after=mask.GetPixel(12,24);
                    if(before.g>.004f || after.g<.99f || Mathf.Abs(before.r-after.r)>.004f)
                        throw new System.Exception("A skid must darken an ordinary track without deepening it");
                    var driver=Object.FindFirstObjectByType<VehicleInput>();
                    var car=driver.vehicle ? driver.vehicle : driver.vehicles[0];
                    var effects=car.GetComponent<VehicleEffects>();
                    var smoke=effects.exhaust;
                    var savedVelocity=car.body.linearVelocity;
                    try
                    {
                        foreach(float speed in new[]{0f,2f,-2f})
                        {
                            car.body.linearVelocity=car.transform.forward*speed;
                            effects.UpdateEffects(0);
                            float expected=car.EngineRunning ? Mathf.Lerp(10,21,car.EngineLoad)*(speed==0 ? 1 : 3) : 0;
                            if(!Mathf.Approximately(smoke.emission.rateOverTime.constant,expected))
                                throw new System.Exception("Unexpected exhaust rate at "+speed+" m/s");
                        }
                    }
                    finally { car.body.linearVelocity=savedVelocity; effects.UpdateEffects(0); }
                    Debug.Log("TRACK CHECK: triangles="+original.GetIndexCount(0)/3+", mesh unchanged, mask="+mask.width+", car="+car.name+", exhaust="+smoke.transform.localPosition+", particles="+smoke.particleCount);
                }
                if(command=="wheel-paths" || command=="dusted-road" || command=="traffic-lanes" || command=="north-junction")
                {
                    var camera=new GameObject("Junction preview").AddComponent<Camera>();
                    try
                    {
                        camera.CopyFrom(Camera.main); camera.enabled=false; camera.orthographic=true;
                        camera.orthographicSize=11; camera.transform.SetPositionAndRotation(new Vector3(8,28,6),Quaternion.Euler(90,0,0));
                        if(command=="dusted-road")
                        {
                            camera.orthographic=false; camera.fieldOfView=54;
                            camera.transform.position=new Vector3(7,3.2f,-3);
                            camera.transform.LookAt(new Vector3(8,.1f,6));
                        }
                        if(command=="traffic-lanes")
                        {
                            camera.orthographicSize=8;
                            camera.transform.SetPositionAndRotation(new Vector3(91.95f,26,0),Quaternion.Euler(90,0,0));
                        }
                        if(command=="north-junction")
                        {
                            camera.orthographicSize=33;
                            camera.transform.SetPositionAndRotation(new Vector3(5.5f,82,69),Quaternion.Euler(90,0,0));
                        }
                        Capture(command=="wheel-paths" ? "junction-wheel-paths" : command,camera);
                    } finally { Object.DestroyImmediate(camera.gameObject); }
                }
                if(command=="road-network") CaptureRoadNetwork();
                if(command=="oblique") CaptureOblique();
                if(command=="benchmark" && EditorApplication.isPlaying) Object.FindFirstObjectByType<DeformableSnow>().gameObject.AddComponent<SnowStressValidation>();
                if(command=="validate" && EditorApplication.isPlaying) Object.FindFirstObjectByType<DeformableSnow>().gameObject.AddComponent<SnowPlayValidation>();
                File.WriteAllText(Folder+"last-command.txt",command+" OK");
            }
            catch(System.Exception e) { File.WriteAllText(Folder+"last-command.txt",e.ToString()); Debug.LogException(e); }
        }
        [MenuItem("Driving/Snow/Install visual prototype")]
        public static void Install()
        {
            if(EditorApplication.isPlaying) return;
            var snow=Object.FindFirstObjectByType<DeformableSnow>();
            if(!snow) snow=new GameObject("Deformable snow · 5 cm · visual only").AddComponent<DeformableSnow>();
            const string matPath="Assets/Driving/Materials/Deformable Snow.mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if(!mat) { mat=new Material(Shader.Find("Driving/Deformable Snow")); AssetDatabase.CreateAsset(mat,matPath); }
            snow.name="Deformable snow · 5 cm · visual only";
            snow.material=mat;
            snow.surfacePatches=System.Array.Empty<DeformableSnow.SurfacePatch>();
            foreach(var car in Object.FindObjectsByType<VehicleController>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(!car.GetComponent<SnowWheelTracks>()) car.gameObject.AddComponent<SnowWheelTracks>();
            foreach(var walker in Object.FindObjectsByType<WalkingPlayer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(!walker.GetComponent<SnowFootprints>()) walker.gameObject.AddComponent<SnowFootprints>();
            // Painted geometry stands 25–50 mm above the road in this scene. Under a 50 mm
            // snow layer it must be hidden, otherwise it pierces the ruts and flickers.
            foreach(var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if(renderer.GetComponentInParent<VehicleController>() || renderer.transform.IsChildOf(snow.transform)) continue;
                var b=renderer.bounds;
                string materialName=renderer.sharedMaterial?renderer.sharedMaterial.name:"";
                bool paint=materialName=="Ivory" || materialName=="Cyan" || materialName=="Street paint";
                if((paint && b.max.y<=0.08f) || renderer.GetComponent<TextMesh>() && b.max.y<=0.08f) renderer.enabled=false;
            }
            EditorUtility.SetDirty(snow); EditorSceneManager.MarkSceneDirty(snow.gameObject.scene);
            Debug.Log("SNOW_INSTALLED: 5 cm, original colliders and physics preserved");
        }
        static void CaptureRoadNetwork()
        {
            var go=new GameObject("Road network inspection camera");
            try
            {
                var camera=go.AddComponent<Camera>();
                camera.CopyFrom(Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>());
                camera.enabled=false; camera.orthographic=true; camera.orthographicSize=111;
                camera.farClipPlane=350; camera.aspect=1.6f;
                go.transform.SetPositionAndRotation(new Vector3(0,175,0),Quaternion.Euler(90,0,0));
                Capture("road-network",camera);
            }
            finally { Object.DestroyImmediate(go); }
        }
        public static void CaptureOblique()
        {
            var go=new GameObject("Temporary snow inspection camera"); var view=go.AddComponent<Camera>();
            view.CopyFrom(Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>());
            view.enabled=false; view.nearClipPlane=0.01f; view.orthographicSize=1.1f;
            go.transform.position=new Vector3(6,1.5f,-43); go.transform.LookAt(new Vector3(3.7f,0.025f,-38));
            try { Capture("oblique-detail",view); } finally { Object.DestroyImmediate(go); }
        }
        public static void Capture(string name,Camera camera=null)
        {
            if(!camera) camera=Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>();
            var rt=new RenderTexture(1440,900,24,RenderTextureFormat.ARGBHalf);
            var image=new Texture2D(1440,900,TextureFormat.RGB24,false);
            var previous=RenderTexture.active; var previousTarget=camera.targetTexture;
            try { camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,1440,900),0,0); image.Apply(); File.WriteAllBytes(Folder+name+".png",image.EncodeToPNG()); }
            finally { camera.targetTexture=previousTarget; RenderTexture.active=previous; Object.DestroyImmediate(image); Object.DestroyImmediate(rt); }
        }
    }
    // Opt-in validation only; never saved in the scene or included in a player build.
    public sealed class SnowPlayValidation : MonoBehaviour
    {
        VehicleController car; VehicleInput input; DeformableSnow snow;
        float elapsed; int phase=-1,frames; double sum,max;
        readonly System.Collections.Generic.List<float> frameTimes=new System.Collections.Generic.List<float>();
        readonly System.Text.StringBuilder log=new System.Text.StringBuilder();
        Vector3 origin; Quaternion rotation;
        bool engineWasRunning;
        void Start()
        {
            input=Object.FindFirstObjectByType<VehicleInput>(); car=input.vehicle ? input.vehicle : input.vehicles[0];
            engineWasRunning=car.EngineRunning; car.SetEngineRunning(true); input.enabled=false;
            snow=GetComponent<DeformableSnow>(); origin=car.transform.position; rotation=car.transform.rotation;
            log.AppendLine("Play Mode on "+SystemInfo.graphicsDeviceType+"; real Rigidbody + WheelCollider contacts, unchanged physics");
        }
        void Update()
        {
            elapsed+=Time.deltaTime; frames++; frameTimes.Add(Time.unscaledDeltaTime*1000); sum+=snow.LastUpdateMilliseconds; max=System.Math.Max(max,snow.LastUpdateMilliseconds);
            int next=elapsed<4?0:elapsed<7?1:elapsed<11?2:elapsed<15?3:elapsed<21?4:5;
            if(next!=phase)
            {
                if(phase>=0) { SnowPrototypeTools.Capture("phase-"+phase); log.AppendLine("phase "+phase+": samples="+car.GetComponent<SnowWheelTracks>().Samples+", deformed vertices="+snow.DeformedVertexCount+", position="+car.transform.position+", speed="+car.SpeedKph); }
                phase=next;
                if(phase==3) { car.ResetVehicle(); car.GetComponent<SnowWheelTracks>().BreakTrails(); }
            }
            // Straight forward, brake/reverse along the same path, forward repeat, reset,
            // then steering. Normal traffic continues concurrently throughout the run.
            if(phase==0) car.SetInput(0.65f,0,false);
            if(phase==1 || phase==2) car.SetInput(-0.65f,0,false);
            if(phase==3) car.SetInput(0.65f,0,false);
            if(phase==4) car.SetInput(0.5f,0.5f,false);
            if(phase==5)
            {
                car.SetInput(0,0,false); car.SetEngineRunning(engineWasRunning); input.enabled=true;
                foreach(var recorder in Object.FindObjectsByType<SnowWheelTracks>(FindObjectsSortMode.None)) log.AppendLine(recorder.name+": "+recorder.Samples+" wheel samples");
                frameTimes.Sort(); log.AppendLine("Frame ms median="+frameTimes[frameTimes.Count/2]+", p99="+frameTimes[(int)(frameTimes.Count*0.99f)]+", max="+frameTimes[frameTimes.Count-1]);
                log.AppendLine("Total snow CPU avg ms="+(sum/frames)+", max ms="+max+", detailed tiles="+snow.DetailedTileCount+", frames="+frames);
                File.WriteAllText("Artifacts/DeformableSnow/play-validation.txt",log.ToString());
                Destroy(this);
            }
        }
    }
    public sealed class SnowStressValidation : MonoBehaviour
    {
        VehicleInput input; VehicleController car; TrafficPopulation traffic; DeformableSnow snow;
        float elapsed; bool launched; int originalCount; double sum,max; float peakSpeed;
        readonly System.Collections.Generic.List<float> times=new System.Collections.Generic.List<float>();
        bool engineWasRunning;
        void Start()
        {
            snow=GetComponent<DeformableSnow>(); input=Object.FindFirstObjectByType<VehicleInput>(); car=input.vehicle ? input.vehicle : input.vehicles[0];
            engineWasRunning=car.EngineRunning; car.SetEngineRunning(true);
            input.enabled=false; car.ResetVehicle(); car.body.position=new Vector3(4.5f,0.8f,-80); car.body.rotation=Quaternion.identity;
            car.GetComponent<SnowWheelTracks>().BreakTrails();
            traffic=Object.FindFirstObjectByType<TrafficPopulation>(); originalCount=traffic.desiredCount; traffic.SetCount(12);
        }
        void Update()
        {
            elapsed+=Time.unscaledDeltaTime;
            if(elapsed>1 && !launched) { car.body.linearVelocity=Vector3.forward*30; launched=true; }
            if(elapsed>1.1f)
            {
                times.Add(Time.unscaledDeltaTime*1000); sum+=snow.LastUpdateMilliseconds; max=System.Math.Max(max,snow.LastUpdateMilliseconds);
                peakSpeed=Mathf.Max(peakSpeed,car.SpeedKph);
            }
            car.SetInput(elapsed<4?0.3f:-0.4f,0,false);
            if(elapsed<9) return;
            times.Sort();
            var log=new System.Text.StringBuilder();
            log.AppendLine("Metal Play Mode: 12 traffic vehicles + player; peak player speed "+peakSpeed+" km/h");
            log.AppendLine("Measured after 1.1 s warmup, no screenshots or asset imports during sampling.");
            log.AppendLine("Frame ms median="+times[times.Count/2]+", p99="+times[(int)(times.Count*0.99f)]+", max="+times[times.Count-1]);
            log.AppendLine("Total snow CPU avg ms="+sum/times.Count+", max="+max+", frames="+times.Count);
            foreach(var recorder in Object.FindObjectsByType<SnowWheelTracks>(FindObjectsSortMode.None)) log.AppendLine(recorder.name+": "+recorder.Samples+" wheel samples");
            File.WriteAllText("Artifacts/DeformableSnow/stress-validation.txt",log.ToString());
            SnowPrototypeTools.Capture("high-speed-12-cars");
            car.SetInput(0,0,false); car.SetEngineRunning(engineWasRunning); input.enabled=true; traffic.SetCount(originalCount); Destroy(this);
        }
    }

}
