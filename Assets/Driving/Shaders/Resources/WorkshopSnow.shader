Shader "Driving/Accumulated snow"
{
    Properties
    {
        _Amount ("Accumulation", Range(0,1)) = .45
        _WeatherOffset ("Snow pattern", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard vertex:snowVertex addshadow fullforwardshadows
        #include "../WorkshopWeather.cginc"
        float _Amount;
        float4 _WeatherOffset;
        struct Input { float2 snowUV; };

        float drift(float2 p)
        {
            float warp = weatherNoise(p * .39);
            return .53 * weatherNoise(p * float2(.45,.73) + warp)
                 + .34 * weatherNoise(p * float2(1.1,2.2) + warp)
                 + .13 * weatherNoise(p * 5.7);
        }

        void snowVertex(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            data.snowUV = v.texcoord.xy + _WeatherOffset.xy + v.vertex.y * .13;
            float field = drift(data.snowUV);
            v.vertex.y += v.texcoord1.x * (.13 + .87 * _Amount)
                          * smoothstep(.49 - .82 * _Amount, .88 - .35 * _Amount, field);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.snowUV;
            float grain = weatherNoise(p * 57);
            float field = drift(p);
            float coverage = field - (.45 - .54 * _Amount) + .05 * (grain - .5);
            clip(coverage);
            float packed = smoothstep(0, .15, coverage);
            o.Albedo = lerp(half3(.55,.62,.66), half3(.89,.93,.95), packed)
                       * (.94 + .06 * grain);
            float ripple = weatherNoise(p * float2(2,5));
            o.Normal = normalize(float3((ripple - .5) * .12, (grain - .5) * .045, 1));
            o.Smoothness = .21 + grain * .10;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
