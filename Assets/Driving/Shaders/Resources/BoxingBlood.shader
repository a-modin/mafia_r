Shader "Driving/Boxing Blood"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest+10" "RenderType"="TransparentCutout" }
        Pass
        {
            Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 uv : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xyz;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv.xy;
                float seed = i.uv.z;
                float radius = length(p);
                if (seed < .5)
                {
                    clip(.86 - radius - .12*p.x);
                    return fixed4(.48 - radius*.23, .006, .012, 1);
                }
                float angle = atan2(p.y,p.x);
                float edge = .72 + .08*sin(angle*5+seed) + .06*sin(angle*11-seed)
                            + .055*sin(angle*19+seed) + .035*sin(angle*37);
                clip(edge-radius);
                return fixed4(.16 + .085*saturate(radius), .004, .009, 1);
            }
            ENDCG
        }
    }
}
