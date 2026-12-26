Shader "Driving/Vehicle Blood Mark"
{
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Offset -1, -1
            ColorMask RGB
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #pragma target 3.0
            int _StrokeCount;
            float4 _Along[16], _Across[16], _Depth[16];
            struct Varyings { float4 position : SV_POSITION; float4 panel : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.panel = v.vertex;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float opacity = 0;
                for (int j = 0; j < _StrokeCount; j++)
                {
                    float x = dot(_Along[j], i.panel);
                    float y = dot(_Across[j], i.panel);
                    if (abs(x) > 1 || abs(y) > 1 || abs(dot(_Depth[j], i.panel)) > .38) continue;
                    float width = sqrt(saturate(1-x*x)) * (.76 - .14*x);
                    float stripe = y + .08*sin(x*4.5);
                    float grain = sin(stripe*40 + .8*sin(x*6));
                    float edge = width - abs(stripe) + .07*grain;
                    opacity = max(opacity, saturate(edge*16) * (.66 + .24*grain));
                }
                clip(opacity - .03);
                return fixed4(lerp(1.0.xxx, float3(.72, .055, .09), opacity), 1);
            }
            ENDCG
        }
    }
}
