Shader "Driving/Spruce Glow"
{
    Properties { [Toggle(WINDOW_BLINK)] _WindowBlink ("Blink window lights", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma shader_feature_local _ WINDOW_BLINK
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _GarlandNight;
            struct Glow { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Glow vert(appdata_full v)
            {
                Glow o;
                float3 view = UnityObjectToViewPos(v.vertex);
                float radius = length(unity_ObjectToWorld._m01_m11_m21) * v.texcoord.z;
                #if defined(WINDOW_BLINK)
                    float cycle = _Time.y / max(.1, v.texcoord1.x) + v.texcoord1.y;
                    float pulse = step(.5, frac(cycle * .5));
                    radius *= 1 + .68 * _GarlandNight;
                    o.color = half4(v.color.rgb * pulse * (1.25 + 2.75 * _GarlandNight), 1);
                #else
                    o.color = half4(v.color.rgb, 0);
                #endif
                view.xy += v.texcoord.xy * radius;
                view.z += radius * .2;
                o.pos = mul(UNITY_MATRIX_P, float4(view,1));
                o.uv = v.texcoord.xy;
                return o;
            }
            half4 frag(Glow i) : SV_Target
            {
                float d = dot(i.uv,i.uv);
                half halo = saturate(1-d) * (.42 / (1 + 16*d));
                half core = i.color.a * .85 * exp2(-125*d);
                return half4(i.color.rgb * (halo + core), 0);
            }
            ENDCG
        }
    }
}
