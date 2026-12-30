Shader "Driving/Linden Bark"
{
    Properties
    {
        [HideInInspector] _Rowan ("Rowan", Float) = 0
        _Color ("Bark tint", Color) = (1,1,1,1)
        _MainTex ("Bark", 2D) = "white" {}
        _BumpMap ("Bark normal", 2D) = "bump" {}
        _BumpScale ("Bark relief", Float) = .85
        _DetailNormalMap ("Fine normal", 2D) = "bump" {}
        _DetailNormalMapScale ("Fine relief", Float) = .24
        _MetallicGlossMap ("Metallic and smoothness", 2D) = "black" {}
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        [PerRendererData] _SnowDepth ("Snow depth in metres", Range(0,.1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #include "UnityStandardUtils.cginc"
        #include "BenchFinish.cginc"
        sampler2D _MainTex, _BumpMap, _DetailNormalMap, _MetallicGlossMap, _OcclusionMap;
        half4 _Color;
        half _Rowan, _BumpScale, _DetailNormalMapScale, _SnowDepth;
        struct Input
        {
            float2 uv_MainTex;
            float2 uv_DetailNormalMap;
            float3 wood;
            half upward;
            float2 fruit;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.fruit = v.texcoord1.xy * _Rowan;
            o.wood = v.vertex.xyz;
            o.upward = UnityObjectToWorldNormal(v.normal).y;
            // Keep the undersides anchored. Displace in world metres even on scaled trees.
            float support = smoothstep(.16, .95, o.upward);
            // V is half the distance along a limb. Short shoots carry a thinner layer.
            support *= lerp(.28, 1, smoothstep(0, .65, v.texcoord.y));
            if (o.fruit.x < 0)
            {
                // Expand a shared snow cap from the centre of the bunch.
                v.vertex.y += o.fruit.y * (.032 + _SnowDepth*.73);
                return;
            }
            if (_Rowan > .5) support *= .48;
            if (o.fruit.x > 0) support *= .32;
            float drift = .46 + .25 * sin(dot(o.wood, float3(4.7, 2.9, 3.1)));
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, float3(0, support * drift * _SnowDepth, 0));
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            half4 finish = tex2D(_MetallicGlossMap, uv);
            o.Albedo = tex2D(_MainTex, uv).rgb * _Color.rgb;
            o.Normal = BlendNormals(UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale),
                UnpackScaleNormal(tex2D(_DetailNormalMap, IN.uv_DetailNormalMap), _DetailNormalMapScale));
            o.Metallic = finish.r;
            o.Smoothness = finish.a;
            o.Occlusion = tex2D(_OcclusionMap, uv).g;

            UNITY_BRANCH if (IN.fruit.x < 0)
            {
                clip(_SnowDepth - .006);
                o.Albedo = lerp(half3(.39,.43,.48), half3(.53,.57,.60), benchNoise(IN.wood * 120));
                o.Smoothness = .14;
                o.Normal = half3(0,0,1);
                o.Occlusion = 1;
                o.Metallic = 0;
                return;
            }
            UNITY_BRANCH if (IN.fruit.x > 0)
            {
                o.Albedo = half3(.58, .016, .004) * IN.fruit.x;
                o.Smoothness = .38;
                o.Normal = half3(0,0,1);
                o.Occlusion = .92;
                o.Metallic = 0;
            }
            else if (_Rowan > .5)
            {
                // Short horizontal lenticels on smooth grey bark.
                half mark = smoothstep(.75, .91, benchNoise(IN.wood * float3(23, 220, 23)));
                o.Albedo = lerp(o.Albedo, half3(.41,.37,.31), mark * .65);
            }

            UNITY_BRANCH if (_SnowDepth > 0 && IN.upward > .04)
            {
                half amount = saturate(_SnowDepth * 10);
                half lumps = benchNoise(IN.wood * 12);
                half grain = benchNoise(IN.wood * 180);
                half slope = IN.upward + .23 * (lumps - .5) + .09 * (grain - .5);
                half edge = lerp(.88, .18, sqrt(amount));
                if (IN.fruit.x > 0) edge += .85 * (1 - IN.fruit.y);
                half snow = smoothstep(edge - .08, edge + .08, slope) * saturate(12 * amount);
                half3 frost = lerp(half3(.45,.51,.57), half3(.68,.73,.78), .52*lumps + .48*grain);
                o.Albedo = lerp(o.Albedo, frost * .78, snow);
                o.Normal = normalize(lerp(o.Normal, half3(0,0,1), snow * .93));
                o.Smoothness = lerp(o.Smoothness, lerp(.13,.32,grain), snow);
                o.Metallic *= 1 - snow;
                o.Occlusion = lerp(o.Occlusion, 1, snow);
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
