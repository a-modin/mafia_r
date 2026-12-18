using System.IO;
using UnityEngine;

namespace Driving
{
    // All lit street lamps cast shadows; Unity culls lights outside the view.
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public sealed class StreetLightShadows : MonoBehaviour
    {
        public bool shadowsEnabled=true;
        public int ActiveLights { get; private set; }
        public float FrameMilliseconds { get; private set; }
        public string Comparison { get; private set; }="Сравни на месте, не двигая камеру.";
        public bool Measuring => phase>0;
        WorldAtmosphere atmosphere;
        float nextSelection, frameSeconds;
        Vector3 lastViewPosition;
        Quaternion lastViewRotation;
        int frameCount,phase, sampleFrames;
        double phaseStarted, sampleSeconds;
        float withoutMs;
        bool previousEnabled;
        void Awake() => atmosphere=GetComponent<WorldAtmosphere>();
        void OnEnable() => nextSelection=0;
        void LateUpdate()
        {
            frameSeconds+=Time.unscaledDeltaTime; frameCount++;
            if(frameSeconds>=.75f)
            { FrameMilliseconds=1000f*frameSeconds/frameCount; frameSeconds=0; frameCount=0; }
            var follow = atmosphere ? atmosphere.follow : null;
            bool viewMoved = follow && ((follow.transform.position - lastViewPosition).sqrMagnitude > 4f ||
                Quaternion.Angle(lastViewRotation, follow.transform.rotation) > 3f);
            if(Time.unscaledTime>=nextSelection || viewMoved)
            { Refresh(); nextSelection=Time.unscaledTime+.25f; }
            if(Measuring) MeasureStep();
        }
        public void SetEnabled(bool value) { shadowsEnabled=value; Refresh(); }
        public void Refresh()
        {
            if(!atmosphere) atmosphere=GetComponent<WorldAtmosphere>();
            if(!atmosphere || atmosphere.streetLights==null) return;
            if (atmosphere.follow)
            {
                lastViewPosition = atmosphere.follow.transform.position;
                lastViewRotation = atmosphere.follow.transform.rotation;
            }
            ActiveLights=0;
            foreach(var light in atmosphere.streetLights)
            {
                if(!light) continue;
                bool active=shadowsEnabled && light.isActiveAndEnabled && light.intensity>.01f;
                light.shadows=active?LightShadows.Soft:LightShadows.None;
                if(active)
                {
                    int resolution = atmosphere.follow && atmosphere.follow.LightReachesView(light)
                        ? (atmosphere.follow.ReduceShadowMaps ? 512 : 1024) : 256;
                    if(light.shadowCustomResolution!=resolution) light.shadowCustomResolution=resolution;
                    light.shadowBias=.03f; light.shadowNormalBias=.2f;
                    light.shadowNearPlane=.1f; light.shadowStrength=1f;
                    ActiveLights++;
                }
            }
        }
        public void BeginComparison()
        {
            if(Measuring) return;
            if(!atmosphere || !atmosphere.follow || !atmosphere.follow.target) return;
            previousEnabled=shadowsEnabled;
            SetEnabled(true);
            if(ActiveLights==0)
            { SetEnabled(previousEnabled); Comparison="Для замера включи вечер или ночь."; return; }
            phase=1; phaseStarted=Time.realtimeSinceStartupAsDouble;
            sampleFrames=0; sampleSeconds=0; SetEnabled(false);
            Comparison="Замер без теней… Не двигайся.";
        }
        void MeasureStep()
        {
            double age=Time.realtimeSinceStartupAsDouble-phaseStarted;
            // Two seconds for shadow allocation / warmup, then five seconds of frames.
            if(age<2) return;
            sampleSeconds+=Time.unscaledDeltaTime; sampleFrames++;
            if(age<7) return;
            float ms=(float)(sampleSeconds*1000/System.Math.Max(1,sampleFrames));
            if(phase==1)
            {
                withoutMs=ms; phase=2; sampleSeconds=0; sampleFrames=0;
                SetEnabled(true); phaseStarted=Time.realtimeSinceStartupAsDouble;
                Comparison="Замер с тенями… Не двигайся.";
            }
            else
            {
                Comparison=$"Без: {withoutMs:0.0} мс · с: {ms:0.0} мс\nРазница: {ms-withoutMs:+0.0;-0.0;0.0} мс · фонарей: {ActiveLights}";
                phase=0; SetEnabled(previousEnabled);
                string report=Comparison+"\nAverage frame interval, not GPU render time. VSync="+QualitySettings.vSyncCount+
                    "; target FPS="+Application.targetFrameRate+"; quality="+QualitySettings.names[QualitySettings.GetQualityLevel()]+
                    "; resolution="+Screen.width+"x"+Screen.height+"; editor="+Application.isEditor;
                Debug.Log("Street shadow comparison: "+report);
#if UNITY_EDITOR
                Directory.CreateDirectory("Artifacts/StreetLightShadows");
                File.WriteAllText("Artifacts/StreetLightShadows/comparison.txt",report);
#endif
            }
        }
        public void DrawSettings()
        {
            bool was=GUI.enabled; GUI.enabled=was && !Measuring;
            bool enabled=GUI.Toggle(new Rect(15,207,310,22),shadowsEnabled,$"Тени всех фонарей · {ActiveLights}");
            if(enabled!=shadowsEnabled) SetEnabled(enabled);
            if(GUI.Button(new Rect(15,232,185,24),Measuring?"Идёт замер…":"Сравнить ВЫКЛ / ВКЛ · 14 с")) BeginComparison();
            GUI.enabled=was;
            GUI.Label(new Rect(15,258,310,38),Comparison);
        }
        void OnDisable()
        {
            if(Measuring) { shadowsEnabled=previousEnabled; phase=0; Comparison="Замер прерван сменой сцены."; }
            if(atmosphere && atmosphere.streetLights!=null)
                foreach(var light in atmosphere.streetLights) if(light) light.shadows=LightShadows.None;
        }
    }
}
