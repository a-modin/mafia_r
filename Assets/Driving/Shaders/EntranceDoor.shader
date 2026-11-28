Shader "Driving/Worn entrance enamel"
{
    Properties {
        _MainTex ("Paint grain", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Paint smoothness", Range(0,1)) = .3
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #include "WorkshopWeather.cginc"
        sampler2D _MainTex;
        half4 _Color;
        half _Glossiness;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float id = floor(IN.uv_MainTex.x / 8);
            float2 p = float2(IN.uv_MainTex.x - 8*id, IN.uv_MainTex.y);
            float2 q = p + float2(fmod(id,29),floor(id/29));
            float style = fmod(id + floor(id/5), 5);
            half3 enamel = style < 1 ? half3(.34,.22,.19) : style < 2 ? half3(.27,.34,.29) :
                           style < 3 ? half3(.25,.32,.36) : style < 4 ? half3(.34,.33,.30) : half3(.42,.28,.20);
            bool sidePanel = p.x >= 2;
            float localX = p.x - (sidePanel ? 2 : 0);
            float edge = min(min(localX,(sidePanel ? .32 : 1.06)-localX),min(p.y,2.12-p.y));
            float weather = weatherNoise(q*8);
            float grain = weatherNoise(q*85);
            float nearHandle = sidePanel ? 0 : saturate(1-length((p-float2(.10,1.03))*float2(7,5)));
            float wear = .56*exp(-max(edge,0)*23) + .46*exp(-p.y*5) + .45*nearHandle
                       + .33*weather + .29*grain;
            float chips = smoothstep(.78,.94,wear);
            half3 oxide = lerp(half3(.23,.15,.10),half3(.49,.39,.29),grain);
            half3 color = lerp(enamel*(.87+.19*weather+.11*tex2D(_MainTex,q*1.4).r),oxide,chips);
            #ifndef UNITY_COLORSPACE_GAMMA
            color = GammaToLinearSpace(color);
            #endif
            o.Albedo = color * _Color.rgb;
            o.Metallic = .12 + .28*chips;
            o.Smoothness = lerp(_Glossiness,.14,chips);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
