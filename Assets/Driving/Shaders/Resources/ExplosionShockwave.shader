Shader "Driving/Explosion shockwave"
{
    Properties { _Color ("Color", Color) = (1, .75, .4, .65) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct Fragment { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Fragment vert(appdata_base input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                return output;
            }
            fixed4 frag(Fragment input) : SV_Target
            {
                float edge = smoothstep(0, .3, input.uv.y) * (1 - smoothstep(.55, 1, input.uv.y));
                return fixed4(_Color.rgb, _Color.a * edge);
            }
            ENDCG
        }
    }
}
