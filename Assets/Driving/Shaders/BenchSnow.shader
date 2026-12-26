Shader "Driving/Bench Snow"
{
    Properties { _SnowBrightness ("Snow brightness", Range(0,2)) = 1
        [HideInInspector] _FractureMask ("Fractures and holes", 2D) = "black" {}
        [HideInInspector] _FractureState ("Damage", Vector) = (0,0,0,0)
        [HideInInspector] _FractureU ("Damage U", Vector) = (0,0,0,0)
        [HideInInspector] _FractureV ("Damage V", Vector) = (0,0,0,0)
        [HideInInspector] _PanelSpace ("Panel space", Float) = 0
        [HideInInspector] _RearSnowSeed ("Rear pane drift seed", Float) = 0
        [HideInInspector] _SnowLost ("Snow loss", Range(0,1)) = 0
        [HideInInspector] _SideSnowRemaining ("Side window coverage", Range(0,1)) = 1
        [HideInInspector] _WiperContactMap ("Wiper first contact", 2D) = "white" {}
        [HideInInspector] _WipeProgress ("Wiper passes", Vector) = (0,0,0,0)
        [Toggle(_WINDOW_SNOW)] _WindowSnow ("Snow along glass edges", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma shader_feature_local _WINDOW_SNOW
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #include "BenchFinish.cginc"
        #include "ShrubBend.cginc"
        half _SnowBrightness, _PanelSpace, _SnowLost, _SideSnowRemaining;
        float3 _GlassMaskOffset;
        float3 _BodySnowOffset;
        float _RearSnowSeed;
        sampler2D _WiperContactMap;
        float4 _WiperU, _WiperV;
        float4 _WipeProgress;
        float4 _FractureU, _FractureV, _FractureState;
        sampler2D _FractureMask;
        struct Input { float3 worldPos; float3 snowPosition; float3 paneMask; float2 fracture; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            BendShrub(v);
            o.fracture = float2(dot(_FractureU,v.vertex),dot(_FractureV,v.vertex));
            o.paneMask = float3(dot(_WiperU, v.vertex), dot(_WiperV, v.vertex), v.texcoord1.x);
            o.snowPosition = v.texcoord.xyz;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            UNITY_BRANCH if (_FractureState.x > 0)
            {
                // A crazed pane sheds the cap. A puncture clears only the torn film.
                clip(.5 - _FractureState.y);
                clip(.2 - tex2D(_FractureMask, IN.fracture).g);
            }
            if (_WipeProgress.x > 0)
            {
                float contact = tex2D(_WiperContactMap, IN.paneMask.xy).r;
                float3 swept = 1 - step(_WipeProgress.xyz, contact.xxx);
                float patch = benchNoise(IN.snowPosition * 19);
                // Along the second sweep only narrow, broken streaks survive.
                float stripe = sin(contact * 155 + patch * 2) + .65 * patch;
                float keep = lerp(1 - _WipeProgress.w, step(.45,patch), swept.x);
                keep = lerp(keep, step(1.12,stripe), swept.y);
                clip(keep * (1 - swept.z) - .5);
            }
            float3 p = IN.worldPos;
            if (_PanelSpace > .5) p = IN.snowPosition;
            float3 maskPos = p + _GlassMaskOffset;
            if (_RearSnowSeed > 0)
            {
                // Both layers share the same wind-scoured patches as the cap settles.
                float3 q = p + benchOffset(_RearSnowSeed);
                float drift = .64 * benchNoise(q * 3.2) + .26 * benchNoise(q * 8.7)
                            + .10 * benchNoise(q * 26);
                clip(drift + .08 * p.x - .40);
            }
            float lumps = benchNoise(p * 24);
            if (_SnowLost > 0)
            {
                float crust;
                if (_BodySnowOffset.x > 0)
                {
                    // Fixed in car space. Smaller broken patches thin across the whole panel.
                    float3 q = p + _BodySnowOffset;
                    float field = .50 * benchNoise(q * 7.3) + .32 * benchNoise(q * 17)
                                + .18 * benchNoise(q * 39);
                    // The noise clusters near 0.5. Spread it over the full wear interval.
                    crust = .98 * smoothstep(.24, .76, field) + .02 * field;
                }
                else
                    crust = .65 * benchNoise(maskPos * 3.7) + .25 * benchNoise(maskPos * 10) + .10 * benchNoise(maskPos * 24);
                clip(crust - _SnowLost);
            }
            #if defined(_WINDOW_SNOW)
            float flecks = benchNoise(maskPos * 18) * .7 + benchNoise(maskPos * 24) * .3;
            float lower = .075 + .54 * smoothstep(.26, .75, flecks);
            float upper = .048 + .204 * smoothstep(.40, .78, flecks);
            // The first door slam shakes off the extra buildup along both edges.
            float edgeCoverage = _SideSnowRemaining + .3 * max(_SideSnowRemaining - .5, 0);
            clip(max(lower * edgeCoverage - IN.paneMask.z, IN.paneMask.z - (1 - upper * edgeCoverage)));
            #endif
            float grains = benchNoise(p * 235);
            o.Albedo = lerp(half3(.45,.51,.57),half3(.68,.73,.78), .52*lumps + .48*grains) * _SnowBrightness;
            if (_PanelSpace > .5) o.Albedo = lerp(o.Albedo, half3(.75,.79,.83) * _SnowBrightness, .55);
            o.Smoothness = lerp(.13,.32,grains);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
