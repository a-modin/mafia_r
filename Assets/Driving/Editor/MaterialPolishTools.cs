using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class MaterialPolishTools
    {
        const string Folder="Artifacts/MaterialPolish/";
        static MaterialPolishTools() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Folder+"command.txt")) return;
            var command=File.ReadAllText(Folder+"command.txt").Trim(); File.Delete(Folder+"command.txt");
            try { if(command=="apply") Apply(); else if(command=="snow") ApplySnow(); else if(command=="night"||command=="day") Preview(command); else throw new Exception("Unknown command"); File.WriteAllText(Folder+"result.txt",command+" PASS"); }
            catch(Exception e) { File.WriteAllText(Folder+"result.txt",e.ToString()); Debug.LogException(e); }
        }
        static double captureAt;
        static string previewName;
        static float previousHour;
        static bool previousClock;
        static void Preview(string name)
        {
            if(!EditorApplication.isPlaying) throw new Exception("Preview requires Play Mode");
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>();
            previousHour=world.hour; previousClock=world.runClock; world.runClock=false;
            world.hour=name=="night"?0:12; world.ApplyLighting();
            previewName=name; captureAt=EditorApplication.timeSinceStartup+5;
            EditorApplication.update-=CapturePreview; EditorApplication.update+=CapturePreview;
        }
        static void CapturePreview()
        {
            if(EditorApplication.timeSinceStartup<captureAt) return;
            EditorApplication.update-=CapturePreview;
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>();
            var car=UnityEngine.Object.FindFirstObjectByType<VehicleInteractions>();
            var go=new GameObject("Snow reference preview"); var view=go.AddComponent<Camera>();
            try {
                view.CopyFrom(world.follow.GetComponent<Camera>()); view.enabled=false; view.orthographic=false; view.fieldOfView=52;
                view.nearClipPlane=.1f;
                go.transform.position=car.transform.position+new Vector3(-5,3,-6);
                go.transform.LookAt(car.transform.position+Vector3.up*.8f);
                SnowPrototypeTools.Capture("snow-reference-"+previewName,view);
                File.WriteAllText("Artifacts/SnowReference/"+previewName+".txt","Rendered successfully; particles="+world.snow.particleCount);
            } finally { UnityEngine.Object.DestroyImmediate(go); world.hour=previousHour; world.runClock=previousClock; world.ApplyLighting(); }
        }
        static void ApplySnow()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first");
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>(); ConfigureSnow(world.snow); world.SetSnowfallRate(WorldAtmosphere.DefaultSnowfallRate); EditorUtility.SetDirty(world);
            var snowMat=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Deformable Snow.mat");
            snowMat.SetColor("_Color",new Color(.90f,.92f,.94f)); snowMat.SetColor("_TrackColor",new Color(.64f,.69f,.73f)); EditorUtility.SetDirty(snowMat);
            foreach(var shader in new[]{snowMat.shader,Shader.Find("Driving/Soft Snowflake")})
                if(!shader||ShaderUtil.ShaderHasError(shader)) throw new Exception("Shader compile failed: "+shader);
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene); EditorSceneManager.SaveScene(world.gameObject.scene); AssetDatabase.SaveAssets();
        }
        public static void ConfigureGlass(Material material)
        {
            material.shader=Shader.Find("Standard");
            material.color=new Color(.27f,.39f,.43f,.42f);
            material.SetFloat("_Metallic",0); material.SetFloat("_Glossiness",.94f);
            material.SetFloat("_Mode",3); material.SetInt("_SrcBlend",(int)BlendMode.One);
            material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha); material.SetInt("_ZWrite",0);
            material.SetOverrideTag("RenderType","Transparent"); material.renderQueue=3000;
            material.DisableKeyword("_ALPHATEST_ON"); material.DisableKeyword("_ALPHABLEND_ON"); material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            EditorUtility.SetDirty(material);
        }
        public static void ConfigureSnow(ParticleSystem snow)
        {
            snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if(!snow.GetComponent<SnowfallLighting>()) snow.gameObject.AddComponent<SnowfallLighting>();
            var shape=snow.shape; shape.scale=new Vector3(46,46,1);
            var main=snow.main; main.startSize=new ParticleSystem.MinMaxCurve(.025f,.075f);
            main.startColor=new Color(.97f,.98f,1,.9f); main.startRotation3D=false;
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            var spin=snow.rotationOverLifetime; spin.separateAxes=false; spin.z=new ParticleSystem.MinMaxCurve(-.35f,.35f);
            var fade=snow.colorOverLifetime; fade.enabled=true;
            var gradient=new Gradient(); gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.08f),new GradientAlphaKey(1,.85f),new GradientAlphaKey(0,1)}); fade.color=gradient;
            var renderer=snow.GetComponent<ParticleSystemRenderer>(); renderer.renderMode=ParticleSystemRenderMode.Stretch; renderer.lengthScale=1.15f; renderer.velocityScale=.008f; renderer.cameraVelocityScale=0;
            renderer.alignment=ParticleSystemRenderSpace.View; renderer.maxParticleSize=.012f;
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
            renderer.sharedMaterial.shader=Shader.Find("Driving/Soft Snowflake");
            EditorUtility.SetDirty(renderer.sharedMaterial); EditorUtility.SetDirty(snow); EditorUtility.SetDirty(renderer);
        }
        [MenuItem("Driving/Visuals/Polish car and snow materials")]
        public static void Apply()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first.");
            const string car="Assets/Driving/Materials/Vehicles/";
            var paint=AssetDatabase.LoadAssetAtPath<Material>(car+"Factory White.mat");
            paint.color=new Color(.87f,.88f,.83f); paint.SetFloat("_Metallic",.05f); paint.SetFloat("_Glossiness",.78f); EditorUtility.SetDirty(paint);
            ConfigureGlass(AssetDatabase.LoadAssetAtPath<Material>(car+"Tinted Glass.mat"));
            var snowMat=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Deformable Snow.mat");
            snowMat.SetColor("_Color",new Color(.89f,.92f,.95f)); snowMat.SetColor("_TrackColor",new Color(.58f,.65f,.72f)); EditorUtility.SetDirty(snowMat);
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>(); ConfigureSnow(world.snow); world.SetSnowfallRate(WorldAtmosphere.DefaultSnowfallRate); EditorUtility.SetDirty(world);
            world.reflections.resolution=256; EditorUtility.SetDirty(world.reflections);
            foreach(var shader in new[]{paint.shader,Shader.Find("Driving/Soft Snowflake"),snowMat.shader})
                if(!shader||ShaderUtil.ShaderHasError(shader)) throw new Exception("Shader compile failed: "+shader);
            if(world.snow.GetComponent<ParticleSystemRenderer>().renderMode!=ParticleSystemRenderMode.Stretch) throw new Exception("Snow billboard setup failed");
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene); EditorSceneManager.SaveScene(world.gameObject.scene); AssetDatabase.SaveAssets();
        }
    }
}
