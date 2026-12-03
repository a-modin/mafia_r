using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class WorldAtmosphere
    {
        [System.NonSerialized] internal bool previewAgedStreetLights;
        bool configuredPreview;
        static readonly Color MercuryLight = new Color(.80f, .97f, 1f);
        static readonly Color SodiumLight = new Color(1f, .57f, .19f);
        enum StreetLampFault { None, Broken, Dim, Cycling, Flicker }
        sealed class StreetLampState
        {
            public Light light;
            public bool courtyard;
            public readonly List<Renderer> bulbs=new();
            public StreetLampFault fault;
            public float phase,period,dimAmount,offSeconds,warmupSeconds;
        }
        Light[] configuredStreetLights;
        Renderer[] configuredStreetBulbs;
        readonly List<StreetLampState> lampStates=new();

        void ConfigureStreetLampFaults()
        {
            configuredPreview=previewAgedStreetLights;
            configuredStreetLights=streetLights;
            configuredStreetBulbs=streetBulbs;
            lampStates.Clear();
            if(streetLights==null) return;
            foreach(var light in streetLights)
            {
                if(!light) continue;
                var state=new StreetLampState { light=light };
                var post=light.transform.parent ? light.transform.parent : light.transform;
                // The original courtyard is enclosed by four avenues with posts at ±79 m.
                // The practice lot is the second open area, inside the outer ring road.
                var position=transform.InverseTransformPoint(post.position);
                bool inCourtyard=Mathf.Abs(position.x)<79f && Mathf.Abs(position.z)<79f;
                bool atPracticeLot=post.parent && post.parent.name=="Practice lot perimeter lights";
                state.courtyard=inCourtyard && !atPracticeLot;
                light.color=inCourtyard || atPracticeLot ? MercuryLight : SodiumLight;
                if(streetBulbs!=null) foreach(var bulb in streetBulbs)
                    if(bulb && bulb.transform.IsChildOf(post)) state.bulbs.Add(bulb);
                lampStates.Add(state);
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
        }

        void UpdateStreetLights(float time)
        {
            if(configuredPreview!=previewAgedStreetLights || configuredStreetLights!=streetLights || configuredStreetBulbs!=streetBulbs)
                ConfigureStreetLampFaults();
            emission ??=new MaterialPropertyBlock();
            foreach(var state in lampStates)
            {
                if(!state.light) continue;
                float output=NightAmount;
                switch(state.fault)
                {
                    case StreetLampFault.Broken: output=0; break;
                    case StreetLampFault.Dim: output*=state.dimAmount; break;
                    case StreetLampFault.Flicker:
                        float elapsed=time+state.phase;
                        int pulses=3-(Mathf.FloorToInt(elapsed/state.period)%2);
                        float burst=Mathf.Repeat(elapsed,state.period);
                        if(burst<pulses*.22f && Mathf.Repeat(burst,.22f)<.10f)
                            output*=.24f;
                        break;
                    case StreetLampFault.Cycling:
                        float cycle=Mathf.Repeat(time+state.phase,state.period);
                        float offAt=state.period-state.offSeconds-state.warmupSeconds;
                        if(cycle>=offAt)
                        {
                            float warming=cycle-offAt-state.offSeconds;
                            // A worn discharge lamp goes out, cools, then slowly warms back up.
                            // Staggered 3–6 minute cycles replace the previous rapid flicker.
                            output*=warming<0 ? 0 : Mathf.Lerp(.03f,1f,
                                Mathf.SmoothStep(0,1,warming/state.warmupSeconds));
                        }
                        break;
                }
                state.light.intensity=3.1f*output;
                state.light.enabled=output>.001f;
                var colour=state.light.color*(4.1f*output);
                foreach(var bulb in state.bulbs) SetGlow(bulb,colour);
            }
        }
    }
}
