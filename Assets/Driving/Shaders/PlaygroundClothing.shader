Shader "Driving/Playground Clothing"
{
    Properties
    {
        _MainTex ("Hero albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = .75
        _MetallicGlossMap ("Metallic and smoothness", 2D) = "black" {}
        _ClothMask ("Jacket (R), trousers (G)", 2D) = "black" {}
        _Jacket ("Jacket", Color) = (.6,.3,.2,1)
        _Trousers ("Trousers", Color) = (.22,.25,.3,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow dithercrossfade
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _ClothMask;
        half4 _Jacket, _Trousers;
        half _BumpScale;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            half3 baseColor = tex2D(_MainTex, uv).rgb;
            half2 cloth = tex2D(_ClothMask, uv).rg;
            // Exclude exposed skin at the cuffs and neckline inside the garment silhouettes.
            cloth *= 1 - smoothstep(.035, .09, baseColor.r - baseColor.g);
            half shade = saturate(dot(baseColor, half3(.30,.59,.11)) * 3.9);
            o.Albedo = baseColor * (1 - saturate(cloth.r + cloth.g))
                     + shade * (_Jacket.rgb * cloth.r + _Trousers.rgb * cloth.g);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
            half4 finish = tex2D(_MetallicGlossMap, uv);
            o.Metallic = finish.r;
            o.Smoothness = finish.a;
        }
        ENDCG
    }
    FallBack "Standard"
}
