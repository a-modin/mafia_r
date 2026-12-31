// Optional validation helper for a disposable editor project, in Assets/Driving/Tests/Editor.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using Object=UnityEngine.Object;

namespace Driving.Tests
{
    public sealed class UazPreview
    {
        const string PathToCar="Assets/Driving/Models/UAZ31512/UAZ31512Parked.prefab";
        [Test]
        public void Preview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PathToCar);
            var car=Object.Instantiate(prefab);
            var audio=car.GetComponent<VehicleAudio>();
            var mix=audio.engineBank.CreateMixer();
            var start=audio.ignitionClip;
            var starter=new float[start.samples];
            Assert.AreEqual(48000,start.frequency);
            Assert.AreEqual(1,start.channels);
            Assert.IsTrue(start.GetData(starter,0));
            using(var output=new BinaryWriter(File.Create("UMZ4178.f32")))
            {
                foreach(float sample in starter)output.Write(sample);
                var buf=new float[480];
                for(int i=0;i<850;i++)
                {
                    float rpm=i<130?700:i<347?Mathf.Lerp(700,3710,(i-130)/217f):i<371?Mathf.Lerp(3710,2370,(i-347)/24f)
                        :i<560?Mathf.Lerp(2370,3900,(i-371)/189f):Mathf.Lerp(3900,700,(i-560)/228f);
                    float load=i<130 || (i>=347&&i<371) || i>560 ? 0f:.93f;
                    mix.SetControls(rpm,load);
                    mix.Render(buf);
                    foreach(float sample in buf)output.Write(sample*Mathf.Clamp01(i/6f)*Mathf.Clamp01((850-i)/12f));
                }
            }
            AssetDatabase.ImportAsset("Assets/Driving/Shaders/VehicleEnamel.shader", ImportAssetOptions.ForceUpdate);
            var shader=Shader.Find("Driving/Vehicle enamel");
            foreach(var msg in ShaderUtil.GetShaderMessages(shader))Debug.Log("UMSHADER "+msg.severity+" "+msg.line+" "+msg.message);
            Debug.Log("UMKEYS "+string.Join(",",shader.keywordSpace.keywordNames));
            foreach(var m in car.GetComponent<VehiclePaint>().palette)
                Debug.Log($"UAZ PAINT {m.name} shader={m.shader.name} active={m.IsKeywordEnabled("_SIDE_LIVERY")} texture={m.GetTexture("_SideMask")} variant={m.shader.keywordSpace.FindKeyword("_SIDE_LIVERY").isValid}");
            var asyncWas=ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation=false;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.69f,.72f,.8f);
            var sun=new GameObject("Key").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.LookRotation(new Vector3(3,-5,-4));
            sun.intensity=1.05f;
            var cam=new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.27f,.32f,.39f);
            cam.nearClipPlane=.02f;
            var rt=RenderTexture.GetTemporary(1440,920,24);
            var original=RenderTexture.active;
            var img=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=rt;
                void Shot(string name,Vector3 from,Vector3 at,float angle=23f)
                {
                    cam.transform.position=from;
                    cam.transform.LookAt(at);
                    cam.fieldOfView=angle;
                    cam.Render();
                    RenderTexture.active=rt;
                    img.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    img.Apply();
                    File.WriteAllBytes("Uaz"+name+".png",img.EncodeToPNG());
                }
                Shot("Front",new Vector3(-5.91f,3.04f,5.7f),Vector3.up);
                car.GetComponent<VehiclePaint>().Apply(1);
                Shot("Rear",new Vector3(6,2.77f,-5.7f),Vector3.up);
                var dirt=car.GetComponent<VehicleGrime>();
                var cover=car.GetComponent<VehicleSnowCover>();
                var panel=car.GetComponent<VehicleInteractions>();
                var paint=car.GetComponent<VehiclePaint>();
                var from=new Vector3(-4.3f,3.15f,5.2f);
                var at=new Vector3(0,1.04f,.24f);
                for(int i=0;i<2;i++){
                    paint.Apply(i);
                    cover.SetInitialPercent(0);
                    foreach(int amount in new[]{0,50,100}){
                        dirt.Percent=amount;
                        Shot("Dust"+i+"_"+amount,from,at,28);
                    }
                    dirt.Percent=50;
                    cover.SetInitialPercent(100);
                    Shot("Snow"+i,from,at,28);
                }
                Shot("SnowBack",new Vector3(4.4f,3.05f,-5.7f),Vector3.up,28);
                car.GetComponent<VehicleController>().SetEngineRunning(true);
                panel.SetWipersEnabled(true);
                for(int i=0;i<90;i++)panel.Advance(.1f);
                Shot("Wipe",new Vector3(.1f,2.1f,3.59f),new Vector3(0,1.47f,.52f),25);
                panel.RestoreParkedPanels(49);
                Shot("SnowOpen",from,at,29);
                cover.SetInitialPercent(0);
                dirt.Percent=0;
                car.GetComponent<VehicleInteractions>().RestoreParkedPanels(16);
                Shot("Engine",new Vector3(-.31f,2.26f,2.53f),new Vector3(0,.94f,1.20f),38f);
                Shot("Under",new Vector3(.35f,1.64f,3.54f),new Vector3(0,1.36f,1.25f),38f);
                Shot("Patrol",new Vector3(-4.3f,3.15f,5.2f),new Vector3(0,1.04f,.24f),28f);
                car.GetComponent<VehicleInteractions>().RestoreParkedPanels(63);
                Shot("Open",new Vector3(-6.3f,4.27f,6.8f),Vector3.up,25);
                Assert.IsTrue(car.GetComponentsInChildren<MeshRenderer>().All(r=>r.sharedMaterials.All(m=>m&&m.shader.isSupported)));
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation=asyncWas;
                RenderTexture.active=original;cam.targetTexture=null;
                RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(img);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
