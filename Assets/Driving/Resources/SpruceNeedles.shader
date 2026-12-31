Shader "Driving/Spruce Needles"
{
    Properties
    {
        _MainTex ("Spray", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.4
        _Solid ("Clay", Float) = 0
        _Snow ("Snow cover", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert alphatest:_Cutoff addshadow
        #include "../Shaders/WorkshopWeather.cginc"
        sampler2D _MainTex;
        half _Solid, _Snow;
        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
            float3 worldPos;
        };
        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 spray = tex2D(_MainTex, IN.uv_MainTex);
            o.Alpha = spray.a;
            half3 green = spray.rgb * IN.color.rgb;
            green = lerp(green, dot(green, half3(.3,.58,.12)), .21);
            UNITY_BRANCH if (_Snow > 0)
            {
                // Packed snow bridges narrow gaps between needles, never the whole card.
                float2 offset = float2(.028, .016) * _Snow;
                half adjacent = min(tex2D(_MainTex, IN.uv_MainTex + offset).a,
                                    tex2D(_MainTex, IN.uv_MainTex - offset).a);
                #if defined(UNITY_PASS_SHADOWCASTER)
                    // cover is in [0,1]. When even full cover cannot raise alpha,
                    // the original texel already gives the exact shadow mask.
                    UNITY_BRANCH if (adjacent * _Snow <= spray.a) return;
                #endif
                // Neighbouring sprays share drifts, but the steep, hanging tips shed snow.
                float2 p = IN.worldPos.xz + IN.worldPos.y * float2(.51, .84);
                half drift = .68 * weatherNoise(p * 2.7) + .32 * weatherNoise(p * 13);
                half grain = weatherNoise(p * 85);
                half support = .56 * IN.color.a + .34 * drift + .1 * grain;
                half threshold = 1 - .32 * sqrt(_Snow);
                half cover = smoothstep(threshold, threshold + .11, support);
                half3 snow = lerp(half3(.25,.30,.36), half3(.46,.51,.55),
                                  .48 * IN.color.a + .32 * drift + .20 * grain);
                o.Alpha = max(spray.a, adjacent * cover * _Snow);
                green = lerp(green, snow, cover);
            }
            o.Albedo = lerp(green, half3(.5,.5,.5), _Solid);
        }
        ENDCG
    }
}
