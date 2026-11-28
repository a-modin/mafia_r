using System.IO;
using UnityEditor;
using UnityEngine;
namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class SnowSlidersValidation
    {
        static SnowSlidersValidation() { EditorApplication.update+=Poll; }
        static void Poll()
        {
            const string request="Artifacts/SnowSliders/validate.request";
            if(!File.Exists(request)||!EditorApplication.isPlaying||EditorApplication.isCompiling) return;
            File.Delete(request); Object.FindFirstObjectByType<DeformableSnow>().gameObject.AddComponent<SnowSliderLoadCheck>();
        }
    }
    public sealed class SnowSliderLoadCheck : MonoBehaviour
    {
        DeformableSnow surface; WorldAtmosphere world; float elapsed,originalHeight,originalRate; bool wasEnabled;
        readonly System.Collections.Generic.List<float> frameTimes=new System.Collections.Generic.List<float>();
        int peakParticles;
        void Start()
        {
            surface=GetComponent<DeformableSnow>(); world=Object.FindFirstObjectByType<WorldAtmosphere>();
            originalHeight=surface.SnowHeight; originalRate=world.SnowfallRate; wasEnabled=world.snowEnabled;
            world.SetSnowEnabled(true); world.SetSnowfallRate(WorldAtmosphere.MaxSnowfallRate);
            surface.SetSnowHeight(DeformableSnow.MaxSnowHeight);
        }
        void Update()
        {
            elapsed+=Time.unscaledDeltaTime;
            peakParticles=Mathf.Max(peakParticles,world.snow.particleCount);
            if(elapsed>=12) frameTimes.Add(Time.unscaledDeltaTime*1000);
            if(elapsed<17) return;
            frameTimes.Sort();
            string report="Metal Play Mode maximum settings: "+surface.SnowHeight+" m; "+world.SnowfallRate+" flakes/s\n"+
                "Peak live particles="+peakParticles+"; capacity="+world.snow.main.maxParticles+"\n"+
                "After 12 s warmup, frame ms median="+frameTimes[frameTimes.Count/2]+", p99="+frameTimes[(int)(frameTimes.Count*0.99f)]+", maximum="+frameTimes[frameTimes.Count-1]+"\n";
            world.SetSnowfallRate(0);
            report+="Zero rate clears particles="+(world.snow.particleCount==0)+"\n";
            surface.SetSnowHeight(originalHeight); world.SetSnowfallRate(originalRate); world.SetSnowEnabled(wasEnabled);
            File.WriteAllText("Artifacts/SnowSliders/play-validation.txt",report);
            Destroy(this);
        }
    }
}
