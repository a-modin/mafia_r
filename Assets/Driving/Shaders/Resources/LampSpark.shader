Shader "Driving/Lamp spark"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend One One
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vertex { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Fragment { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            half4 frag(Fragment input) : SV_Target
            {
                float2 offset = input.uv * 2 - 1;
                float glow = saturate(1 - dot(offset, offset));
                return half4(input.color.rgb * input.color.a * glow * glow * 3, 0);
            }
            ENDCG
        }
    }
}
