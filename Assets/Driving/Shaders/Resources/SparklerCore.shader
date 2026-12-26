Shader "Driving/Sparkler Core"
{
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Heat;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                float3 center = UnityObjectToViewPos(float3(0,0,0));
                o.uv = 2 * vertex.xy;
                center.z += .012;
                center.xy += o.uv * .26 * _Heat;
                o.pos = mul(UNITY_MATRIX_P, float4(center, 1));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = dot(i.uv, i.uv);
                float halo = .22 * exp2(-6*d) + .53 * exp2(-65*d);
                float core = 2 * exp2(-650*d);
                float3 light = float3(1,.54,.14) * halo + float3(1,.95,.77) * core;
                return half4(light * _Heat * saturate(1-d), 0);
            }
            ENDCG
        }
    }
}
