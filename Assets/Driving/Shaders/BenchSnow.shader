Shader "Driving/Bench Snow"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows
        #include "BenchFinish.cginc"
        struct Input { float3 worldPos; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = IN.worldPos;
            float lumps = benchNoise(p * 24);
            float grains = benchNoise(p * 235);
            o.Albedo = lerp(half3(.45,.51,.57),half3(.68,.73,.78), .52*lumps + .48*grains);
            o.Smoothness = lerp(.13,.32,grains);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
