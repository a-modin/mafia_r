using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class WorldAtmosphere
    {
        [System.NonSerialized] internal bool previewAgedStreetLights;
        bool configuredPreview;
        const float MaxLampTint = 10f;
        [SerializeField, Range(0, MaxLampTint)] float mercuryTint = 1.3f, sodiumTint = 1.5f;
        // Multiply channel attenuation so each extra step deepens the tint without clipping.
        Color MercuryLight => new Color(.98f * Mathf.Pow(.78f / .98f, mercuryTint), .98f,
            .98f * Mathf.Pow(.77f / .98f, mercuryTint));
        Color SodiumLight => new Color(1f, .28f + .29f * Mathf.Pow(.19f / .29f, sodiumTint),
            .19f * Mathf.Pow(.12f / .19f, sodiumTint));
        enum StreetLampFault { None, Broken, Dim, Cycling, Flicker }
        sealed class StreetLampState
        {
            public Light light;
            public StreetLampImpact impact;
            public StreetLampOverrides profile;
            public bool courtyard;
            public bool mercury;
            public readonly List<Renderer> bulbs=new();
            public Color? lastGlow;
            public StreetLampFault fault;
            public float phase,period,dimAmount,offSeconds,warmupSeconds;
        }
        [SerializeField] internal Light practiceImpactLight;
        Light[] configuredStreetLights;
        Renderer[] configuredStreetBulbs;
        readonly List<StreetLampState> lampStates=new();
        bool streetLightsAlreadyOff;
        List<StreetLampState> localLampStates;
        Light[] localLamps;
        internal Light[] LocalLamps => localLamps ?? streetLights;

        internal void RefreshLocalLights()
        {
            if (gameObject.scene.path != SceneModeSwitch.CourtyardPath || streetLights == null) return;
            localLampStates ??= new();
            localLampStates.Clear();
            foreach (var state in lampStates)
                if (state.light && state.light.gameObject.activeInHierarchy) localLampStates.Add(state);
            localLamps = System.Array.FindAll(streetLights, light => light && light.gameObject.activeInHierarchy);
            if (streetHalos) streetHalos.Initialize(localLamps);
            streetLightsAlreadyOff = false;
            if (streetShadows) streetShadows.Refresh();
        }


        void ConfigureStreetLampFaults()
        {
            // Loading a block must not reshuffle the broken and flickering lamps
            // in a block that the player is still looking at.
            var previous = new Dictionary<Light, StreetLampState>();
            if (configuredPreview == previewAgedStreetLights && gameObject.scene.path == SceneModeSwitch.CourtyardPath)
                foreach (var old in lampStates)
                    if (old.light) previous[old.light] = old;
            configuredPreview=previewAgedStreetLights;
            configuredStreetLights=streetLights;
            configuredStreetBulbs=streetBulbs;
            lampStates.Clear();
            streetLightsAlreadyOff=false;
            if(streetLights==null) return;
            var maintainedLamps = new List<StreetLampState>();
            foreach(var light in streetLights)
            {
                if(!light) continue;
                var state=new StreetLampState { light=light };
                var post=light.transform.parent ? light.transform.parent : light.transform;
                state.impact = post.GetComponent<StreetLampImpact>();
                state.profile = post.GetComponent<StreetLampOverrides>();
                // The original courtyard is enclosed by four avenues with posts at ±79 m.
                // The practice lot is the second open area, inside the outer ring road.
                var position=transform.InverseTransformPoint(post.position);
                bool inCourtyard=Mathf.Abs(position.x)<79f && Mathf.Abs(position.z)<79f;
                bool atPracticeLot=post.parent && post.parent.name=="Practice lot perimeter lights";
                state.courtyard=inCourtyard && !atPracticeLot;
                state.mercury=inCourtyard || atPracticeLot;
                if (lampOptics && lampOptics.TryGetBulbs(light, streetBulbs, out var local))
                    state.bulbs.AddRange(local);
                else if (streetBulbs != null)
                    foreach (var bulb in streetBulbs)
                        if (bulb && bulb.transform.IsChildOf(post)) state.bulbs.Add(bulb);
                if (post.TryGetComponent<KioskStreetLamp>(out _))
                {
                    state.mercury = true;
                    maintainedLamps.Add(state);
                }
                else lampStates.Add(state);
            }
            // A fixed shuffle spreads faults around the district and preserves them across restarts.
            var random=new System.Random(72391);
            for(int i=lampStates.Count-1;i>0;i--)
            {
                int j=random.Next(i+1);
                (lampStates[i],lampStates[j])=(lampStates[j],lampStates[i]);
            }
            // Reserve the same two courtyard posts used in preview before assigning outages.
            if(!previewAgedStreetLights)
            {
                var reserved=new List<StreetLampState>(2);
                foreach(var state in lampStates)
                {
                    if(state.courtyard) reserved.Add(state);
                    if(reserved.Count==2) break;
                }
                foreach(var state in reserved) lampStates.Remove(state);
                lampStates.AddRange(reserved);
                foreach(var state in reserved) state.fault=StreetLampFault.Flicker;
            }
            int broken=previewAgedStreetLights ? 0 : Mathf.RoundToInt(lampStates.Count*.4f);
            int aged=previewAgedStreetLights ? lampStates.Count : Mathf.RoundToInt((lampStates.Count-broken)*.1f);
            for(int i=0;i<lampStates.Count;i++)
            {
                var state=lampStates[i];
                if(state.fault!=StreetLampFault.Flicker)
                    state.fault=i<broken ? StreetLampFault.Broken
                    : i<broken+aged ? ((i-broken)%2==0 ? StreetLampFault.Dim : StreetLampFault.Cycling)
                    : StreetLampFault.None;
                state.dimAmount=.25f+(float)random.NextDouble()*.2f;
                state.period=180f+(float)random.NextDouble()*180f;
                state.phase=(float)random.NextDouble()*state.period;
                state.offSeconds=20f+(float)random.NextDouble()*20f;
                state.warmupSeconds=15f+(float)random.NextDouble()*15f;
                if(previewAgedStreetLights && state.fault==StreetLampFault.Cycling)
                {
                    // Keep the actual warm-up curve visible throughout the preview.
                    state.period=state.warmupSeconds+8f;
                    state.offSeconds=4f;
                    state.phase=state.period-state.warmupSeconds+
                        (i/2+.5f)/Mathf.Max(1,lampStates.Count/2)*state.warmupSeconds;
                }
            }
            int flickering=0;
            foreach(var state in lampStates)
            {
                if(!state.courtyard || (!previewAgedStreetLights && state.fault!=StreetLampFault.Flicker)) continue;
                state.fault=StreetLampFault.Flicker;
                state.period=16f+8f*(float)random.NextDouble();
                state.phase=state.period-(flickering==0 ? 2f : 7f);
                if(++flickering==2) break;
            }
            // The practice target follows the night schedule and starts in working order.
            foreach (var state in lampStates)
                if (state.light == practiceImpactLight) state.fault = StreetLampFault.None;
            foreach (var state in lampStates)
            {
                if (!previous.TryGetValue(state.light, out var old)) continue;
                state.fault = old.fault;
                state.phase = old.phase;
                state.period = old.period;
                state.dimAmount = old.dimAmount;
                state.offSeconds = old.offSeconds;
                state.warmupSeconds = old.warmupSeconds;
            }
            lampStates.AddRange(maintainedLamps);
            RefreshLocalLights();
        }

        void UpdateStreetLights(float time)
        {
            if(configuredPreview!=previewAgedStreetLights || configuredStreetLights!=streetLights || configuredStreetBulbs!=streetBulbs)
                ConfigureStreetLampFaults();
            bool streetLightsOff = lampsOff || NightAmount <= 0f;
            if(streetLightsOff && streetLightsAlreadyOff) return;
            streetLightsAlreadyOff = streetLightsOff;
            emission ??=new MaterialPropertyBlock();
            Color mercuryColour = MercuryLight, sodiumColour = SodiumLight;
            foreach(var state in localLampStates ?? lampStates)
            {
                if(!state.light) continue;
                var settings = state.profile ? state.profile.settings : null;
                bool mercury = settings?.colour switch
                {
                    StreetLampSettings.Colour.White => true,
                    StreetLampSettings.Colour.Orange => false,
                    _ => state.mercury
                };
                var tint = mercury ? mercuryColour : sodiumColour;
                if (state.light.color != tint) state.light.color = tint;
                float output=streetLightsOff ? 0f : NightAmount;
                var fault = settings != null && settings.condition != StreetLampSettings.Condition.Automatic
                    ? (StreetLampFault)((int)settings.condition - 1) : state.fault;
                switch(fault)
                {
                    case StreetLampFault.Broken: output=0; break;
                    case StreetLampFault.Dim:
                        output *= settings?.condition == StreetLampSettings.Condition.Dim ? .35f : state.dimAmount;
                        break;
                    case StreetLampFault.Flicker:
                        float flickerPeriod = settings?.condition == StreetLampSettings.Condition.Flicker ? 20f : state.period;
                        float elapsed=time+state.phase;
                        int pulses=3-(Mathf.FloorToInt(elapsed/flickerPeriod)%2);
                        float burst=Mathf.Repeat(elapsed,flickerPeriod);
                        if(burst<pulses*.22f && Mathf.Repeat(burst,.22f)<.10f)
                            output*=.24f;
                        break;
                    case StreetLampFault.Cycling:
                        bool customCycle = settings?.condition == StreetLampSettings.Condition.Cycling;
                        float period = customCycle ? 240f : state.period;
                        float offSeconds = customCycle ? 30f : state.offSeconds;
                        float warmupSeconds = customCycle ? 20f : state.warmupSeconds;
                        float cycle=Mathf.Repeat(time+state.phase,period);
                        float offAt=period-offSeconds-warmupSeconds;
                        if(cycle>=offAt)
                        {
                            float warming=cycle-offAt-offSeconds;
                            // A worn discharge lamp goes out, cools, then slowly warms back up.
                            // Staggered 3–6 minute cycles replace the previous rapid flicker.
                            output*=warming<0 ? 0 : Mathf.Lerp(.03f,1f,
                                Mathf.SmoothStep(0,1,warming/warmupSeconds));
                        }
                        break;
                }
                if (mercury && fault != StreetLampFault.Dim)
                    output *= .85f;
                if (state.impact && output > 0f)
                    output *= state.impact.ElectricalOutput(time);
                float intensity = 3.1f * output;
                if (state.light.intensity != intensity) state.light.intensity = intensity;
                if (state.light.enabled != (output > .001f)) state.light.enabled = output > .001f;
                var colour=state.light.color*(4.1f*output);
                if (state.lastGlow.HasValue && state.lastGlow.Value.Equals(colour)) continue;
                state.lastGlow = colour;
                foreach(var bulb in state.bulbs) SetGlow(bulb,colour);
            }
        }

        internal StreetLampSettings CaptureStreetLampSettings(GameObject post) =>
            post.TryGetComponent<StreetLampOverrides>(out var profile) && profile.settings != null
                ? profile.settings.Copy() : new StreetLampSettings();

        internal void ApplyStreetLampSettings(GameObject post, StreetLampSettings settings)
        {
            if (!post.TryGetComponent<StreetLampOverrides>(out var profile))
                profile = post.AddComponent<StreetLampOverrides>();
            profile.settings = settings?.Copy() ?? new StreetLampSettings();
            // RegisterCopiedLamp batches the optics and full lighting pass in Update.
            if (copiedLampsPending && Application.isPlaying && gameObject.scene.path == SceneModeSwitch.CourtyardPath) return;
            var light = post.GetComponentInChildren<Light>(true);
            foreach (var state in lampStates)
                if (state.light == light) state.profile = profile;
            // Re-evaluate even during the daytime fast path, keeping glass/halos in sync.
            streetLightsAlreadyOff = false;
            UpdateStreetLights(Time.time);
        }
    }
}
