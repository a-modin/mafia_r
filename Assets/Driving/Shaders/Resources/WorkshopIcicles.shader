Shader "Driving/Roof icicles"
{
    Properties { _Amount ("Icicle coverage", Range(0,1)) = .35 }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" }
        CGPROGRAM
        #pragma surface surf Standard alpha:premul vertex:vert
        #pragma target 3.0
        float _Amount;
        struct Input { float growth; float3 viewDir; };
        void vert(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            float growth = saturate((_Amount - v.texcoord1.x) / (1 - v.texcoord1.x));
            v.vertex.y += v.texcoord1.y * (1 - growth);
            data.growth = growth;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            clip(IN.growth - .001);
            half rim = pow(1 - saturate(normalize(IN.viewDir).z), 2);
            o.Albedo = lerp(half3(.45,.65,.74), half3(.83,.91,.95), rim);
            o.Smoothness = .92;
            o.Alpha = (.52 + .42 * rim) * saturate(IN.growth * 18);
        }
        ENDCG
    }
}
