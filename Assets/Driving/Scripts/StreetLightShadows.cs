using System.IO;
using UnityEngine;

namespace Driving
{
    // The city keeps a fixed number of shadow maps even when many lamps overlap.
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public sealed class StreetLightShadows : MonoBehaviour
    {
        public bool shadowsEnabled=true;
        public bool cacheStaticShadows = true;
        public int ActiveLights { get; private set; }
        public float FrameMilliseconds { get; private set; }
        public string Comparison { get; private set; }="Сравни на месте, не двигая камеру.";
        public bool Measuring => phase>0;
        WorldAtmosphere atmosphere;
        CourtyardObjectEditor city;
        LampShadowCache cache;
        bool refreshCasters;
        internal int CachedLights => cache?.Active ?? 0;
        float nextSelection, frameSeconds;
        Vector3 lastViewPosition;
        Quaternion lastViewRotation;
        int frameCount,phase, sampleFrames;
        double phaseStarted, sampleSeconds;
        float withoutMs;
        bool previousEnabled;
        internal const int CityBudget = 3;
        readonly Light[] nearest = new Light[CityBudget];
        readonly Light[] casting = new Light[CityBudget];
        const float FadeSeconds = .15f;
        bool cityShadows;
        readonly float[] distances = new float[CityBudget];

        internal void SelectShadows(Light[] lamps, TopDownCamera camera, Vector3 focus)
        {
            System.Array.Clear(nearest, 0, nearest.Length);
            System.Array.Fill(distances, float.PositiveInfinity);
            foreach (var light in lamps)
            {
                if (!light || !light.isActiveAndEnabled || light.intensity <= .01f || !camera.LightReachesView(light)) continue;
                float score = (light.transform.position - focus).sqrMagnitude;
                // Give existing casters a small advantage at the boundary.
                if (light.shadows != LightShadows.None) score *= .85f;
                int slot = CityBudget;
                while (slot > 0 && score < distances[slot - 1]) slot--;
                if (slot == CityBudget) continue;
                for (int i = CityBudget - 1; i > slot; i--)
                {
                    nearest[i] = nearest[i - 1];
                    distances[i] = distances[i - 1];
                }
                nearest[slot] = light;
                distances[slot] = score;
            }
        }

        internal bool Selected(Light lamp) => System.Array.IndexOf(nearest, lamp) >= 0;

        // Fade out before reusing a slot. The cache and realtime pass must agree
        // about which three lights are casting during a handover.
        internal void AdvanceShadows(float seconds)
        {
            float step = Mathf.Min(.5f, seconds / FadeSeconds);
            for (int i = 0; i < casting.Length; i++)
            {
                var lamp = casting[i];
                if (!lamp) continue;
                bool lit = lamp.isActiveAndEnabled && lamp.intensity > .01f;
                float strength = Mathf.MoveTowards(lamp.shadowStrength, Selected(lamp) ? 1f : 0f, step);
                if (lit && strength > 0f)
                {
                    if (strength != lamp.shadowStrength) lamp.shadowStrength = strength;
                    continue;
                }
                lamp.shadows = LightShadows.None;
                casting[i] = null;
                refreshCasters = true;
            }
            foreach (var lamp in nearest)
            {
                if (!lamp || !lamp.isActiveAndEnabled || lamp.intensity <= .01f ||
                    System.Array.IndexOf(casting, lamp) >= 0) continue;
                int slot = System.Array.FindIndex(casting, item => !item);
                if (slot < 0) break;
                casting[slot] = lamp;
                Configure(lamp, atmosphere ? atmosphere.follow : null);
                lamp.shadowStrength = .001f;
                refreshCasters = true;
            }
            ActiveLights = 0;
            foreach (var lamp in casting) if (lamp) ActiveLights++;
        }

        static void Configure(Light light, TopDownCamera camera)
        {
            light.shadows = LightShadows.Soft;
            int resolution = camera && camera.LightReachesView(light)
                ? (camera.ReduceShadowMaps ? 512 : 1024) : 256;
            if (light.shadowCustomResolution != resolution) light.shadowCustomResolution = resolution;
            light.shadowBias = .03f;
            light.shadowNormalBias = .2f;
            light.shadowNearPlane = .1f;
        }
        void Awake() => atmosphere=GetComponent<WorldAtmosphere>();
        void OnEnable() => nextSelection=0;
        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureStreetLights = DriveMarkers.Measure(DrivePart.StreetLights);
#endif
            frameSeconds+=Time.unscaledDeltaTime; frameCount++;
            if(frameSeconds>=.75f)
            { FrameMilliseconds=1000f*frameSeconds/frameCount; frameSeconds=0; frameCount=0; }
            var follow = atmosphere ? atmosphere.follow : null;
            bool viewMoved = follow && ((follow.transform.position - lastViewPosition).sqrMagnitude > 4f ||
                Quaternion.Angle(lastViewRotation, follow.transform.rotation) > 3f);
            if(Time.unscaledTime>=nextSelection || viewMoved)
            { Refresh(); nextSelection=Time.unscaledTime+.25f; }
            if (cityShadows) AdvanceShadows(Time.unscaledDeltaTime);
            if(Measuring) MeasureStep();
            if (cacheStaticShadows && shadowsEnabled && ActiveLights > 0 && atmosphere && atmosphere.follow && gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                if (!city && refreshCasters) city = FindFirstObjectByType<CourtyardObjectEditor>();
                if (city)
                {
                    cache ??= new LampShadowCache();
                    cache.Tick(city, casting, refreshCasters);
                }
                else cache?.Clear();
            }
            else cache?.Clear();
            refreshCasters = false;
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
            refreshCasters = true;
            if (!shadowsEnabled) cache?.Clear();
            ActiveLights=0;
            var camera = atmosphere.follow;
            bool limited = camera && gameObject.scene.path == SceneModeSwitch.CourtyardPath;
            cityShadows = limited && shadowsEnabled;
            if (cityShadows)
            {
                var t = camera.transform;
                var focus = t.position + t.forward * Mathf.Clamp(t.position.y / Mathf.Max(.1f, -t.forward.y), 5, 40);
                SelectShadows(atmosphere.LocalLamps, camera, focus);
                foreach (var light in atmosphere.LocalLamps)
                {
                    if (!light) continue;
                    if (System.Array.IndexOf(casting, light) >= 0) Configure(light, camera);
                    else light.shadows = LightShadows.None;
                }
                AdvanceShadows(0f);
                return;
            }
            System.Array.Clear(casting, 0, casting.Length);
            foreach(var light in atmosphere.LocalLamps)
            {
                if(!light) continue;
                bool active=shadowsEnabled && light.isActiveAndEnabled && light.intensity>.01f;
                if(!active) light.shadows=LightShadows.None;
                if(active)
                {
                    Configure(light, camera);
                    light.shadowStrength=1f;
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
            bool enabled=GUI.Toggle(new Rect(15,207,163,22),shadowsEnabled,$"Тени фонарей · {ActiveLights}");
            if (gameObject.scene.path == SceneModeSwitch.CourtyardPath)
                cacheStaticShadows = GUI.Toggle(new Rect(180,207,145,22), cacheStaticShadows, $"Кэш теней · {CachedLights}");
            if(enabled!=shadowsEnabled) SetEnabled(enabled);
            if(GUI.Button(new Rect(15,232,185,24),Measuring?"Идёт замер…":"Сравнить ВЫКЛ / ВКЛ · 14 с")) BeginComparison();
            GUI.enabled=was;
            GUI.Label(new Rect(15,258,310,38),Comparison);
        }
        void OnDisable()
        {
            cityShadows = false;
            System.Array.Clear(casting, 0, casting.Length);
            cache?.Dispose();
            cache = null;
            if(Measuring) { shadowsEnabled=previousEnabled; phase=0; Comparison="Замер прерван сменой сцены."; }
            if(atmosphere && atmosphere.streetLights!=null)
                foreach(var light in atmosphere.streetLights) if(light) light.shadows=LightShadows.None;
        }
    }
}
