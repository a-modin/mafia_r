Shader "Driving/Adjustable zinc roof"
{
    Properties
    {
        _MainTex ("Galvanized steel and oxide grain", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _BumpMap ("Sheet normals", 2D) = "bump" {}
        _MetallicGlossMap ("Metal, corrosion, scratches, smoothness", 2D) = "white" {}
        [HideInInspector] _WeatherOffset ("Weather offset", Vector) = (0,0,0,0)
        _RoofLength ("Building length", Float) = 42
        _Wear ("Roof wear", Range(0,1)) = .3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        half4 _Color;
        float _RoofLength;
        half _Wear;
        float4 _WeatherOffset;
        struct Input { float2 uv_MainTex; };

        #include "WorkshopWeather.cginc"

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            if (_RoofLength > 42)
            {
                float x = (uv.x - .5) * 42.74 + (_RoofLength - 42) * .5;
                if (x > 14)
                    x = x > _RoofLength - 28 ? x - (_RoofLength - 42) : 1 + frac((x - 14) / 13) * 13;
                uv.x = .5 + x / 42.74;
            }
            half4 zinc = tex2D(_MainTex, uv);
            half4 field = tex2D(_MetallicGlossMap, uv);
            half heavy = saturate((_Wear - .3h) / .7h);
            float2 metres = (IN.uv_MainTex - .5) * float2(42.74, 11.68);
            metres += _WeatherOffset.xy;
            float2 warp = float2(weatherNoise(metres * .63), weatherNoise(metres * .51 + 27));
            float region = weatherNoise(metres * float2(.17,.25) + .65 * warp + 8);
            float streak = weatherNoise(metres * float2(1.9,.67) + warp);
            float chips = weatherNoise(metres * 6.3 + warp);
            // Damp regions expand across sheets. Sheltered regions accumulate isolated chips.
            float exposure = smoothstep(.18, .82, region);
            float susceptibility = .50 * field.g * 1.8 + .32 * streak + .18 * chips;
            float damage = susceptibility + .24 * exposure + _Wear * (.13 + .59 * exposure);
            half rust = smoothstep(.84, 1.01, damage) * saturate(_Wear / .18);
            half flecks = smoothstep(.76, .89, chips * .76 + zinc.a * .24);
            rust = max(rust, flecks * _Wear * .88);
            half scratch = saturate((field.b - lerp(.21h, .015h, heavy)) * lerp(1.3h, 5.h, heavy)) * saturate(_Wear / .3h);
            half3 oxide = lerp(half3(.28,.205,.16), half3(.58,.36,.22), zinc.a);
            half3 steel = lerp(zinc.rgb, half3(.69,.69,.66), scratch * .68h);
            #ifndef UNITY_COLORSPACE_GAMMA
            oxide = GammaToLinearSpace(oxide);
            steel = lerp(zinc.rgb, GammaToLinearSpace(half3(.69,.69,.66)), scratch * .68h);
            #endif
            o.Albedo = lerp(steel, oxide, rust * .95h) * _Color.rgb;
            o.Normal = UnpackNormal(tex2D(_BumpMap, uv));
            half pit = (zinc.a-.5h) * rust * .25h;
            o.Normal = normalize(o.Normal + half3(pit,-pit,0));
            o.Metallic = lerp(field.r, .07h, rust);
            o.Smoothness = lerp(field.a - scratch*.18h, .24h + zinc.a*.1h, rust);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
