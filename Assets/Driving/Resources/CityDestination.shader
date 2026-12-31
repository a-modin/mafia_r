Shader "Driving/City Destination"
{
    SubShader
    {
        Tags { "Queue"="Transparent+30" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float wall : TEXCOORD1;
                float3 view : TEXCOORD2;
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                o.wall = v.texcoord.x;
                o.view = lerp(UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,v.vertex).xyz),
                              UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float pulse = .93 + .07*sin(_Time.y*2.6);
                float light, alpha;
                if (i.wall > .5)
                {
                    float h = saturate(i.local.y);
                    float fade = 1-smoothstep(.15,1,h);
                    float foot = exp2(-12*h);
                    float band = 1-smoothstep(.008,.04,abs(h-frac(_Time.y*.38)));
                    float rim = 1 - saturate(abs(dot(i.local.xz,normalize(i.view).xz)));
                    rim = rim*rim*rim;
                    light = (.18 + .58*foot + .24*band*h + .28*rim)*fade;
                    alpha = (.16 + .46*foot + .18*rim)*fade;
                }
                else
                {
                    float r = length(i.local.xz);
                    float glow = exp2(-13*abs(r-1));
                    float ring = 1-smoothstep(.018,.048,abs(r-1));
                    float fill = 1-smoothstep(.72,1,r);
                    light = .17*fill + .44*glow + .82*ring;
                    alpha = .16*fill + .4*glow + .52*ring;
                }
                return half4(half3(1,.76,.035)*light*pulse,saturate(alpha));
            }
            ENDCG
        }
    }
}
