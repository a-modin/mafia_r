Shader "Driving/Weathered silicate brick"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Clean smoothness", Range(0,1)) = .15
        _MainTex ("Aged brick", 2D) = "white" {}
        _BumpMap ("Eroded mortar", 2D) = "bump" {}
        _Wear ("Facade wear", Range(0,1)) = .6
        [HideInInspector] _WeatherOffset ("Weather offset", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "WorkshopWeather.cginc"
        sampler2D _MainTex, _BumpMap;
        float4 _WeatherOffset;
        half _Wear, _Glossiness;
        half4 _Color;
        struct Input { float2 uv_MainTex; float4 opening; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.opening = v.texcoord2;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            float2 metres = uv * 4;
            float2 courses = uv * float2(16,48);
            courses.x += .5 * fmod(abs(floor(courses.y)), 2);
            float2 joint = .5 - abs(frac(courses) - .5);
            float2 aa = max(fwidth(uv) * float2(16,48), .002);
            float2 face = smoothstep(float2(.018,.055) - aa, float2(.018,.055) + aa, joint);
            float variation = hashCell(floor(courses)) - .5;
            half3 newBrick = lerp(half3(.67,.65,.60), half3(.86,.84,.77) + variation * .055, face.x * face.y);
            #ifndef UNITY_COLORSPACE_GAMMA
            newBrick = GammaToLinearSpace(newBrick);
            #endif
            half3 brick = lerp(newBrick, tex2D(_MainTex, uv).rgb, smoothstep(0,.65,_Wear));
            float2 p = metres + _WeatherOffset.xy;
            float damp = weatherNoise(p * float2(.32,.53));
            float streak = weatherNoise(p * float2(3.3,.48) + damp * .8);
            float grit = weatherNoise(p * 12);
            float splash = 1 - smoothstep(.9, 3.5, metres.y);
            float eaves = smoothstep(12.4,14.7,metres.y);
            float exposure = .42*damp + .34*streak + .16*grit + .14*splash + .10*eaves;
            float runoff = sillRunoff(IN.opening,p,streak);
            float stain = smoothstep(.80 - .40*_Wear, 1.16 - .40*_Wear, exposure + .17*runoff) * _Wear;
            brick *= 1 - _Wear * (.18 * runoff + .07 * grit);
            float crust = smoothstep(.17,.72,exposure);
            half3 soot = lerp(half3(.28,.265,.215), half3(.061,.064,.056), crust);
            #ifndef UNITY_COLORSPACE_GAMMA
            soot = GammaToLinearSpace(soot);
            #endif
            o.Albedo = lerp(brick, brick * soot, stain * .51) * _Color.rgb;
            half3 relief = UnpackNormal(tex2D(_BumpMap, uv));
            o.Normal = normalize(half3(relief.xy * lerp(0,1.65,_Wear), max(.2h, relief.z)));
            o.Smoothness = lerp(_Glossiness,.055,_Wear);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
