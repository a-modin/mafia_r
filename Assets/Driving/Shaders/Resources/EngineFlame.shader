Shader "Driving/Engine flame"
{
    Properties { _MainTex ("Flame atlas", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend One OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _DrivingFireReduction;
            struct Vertex { float4 vertex : POSITION; fixed4 color : COLOR; float3 uv : TEXCOORD0; };
            struct Fragment { float4 pos : SV_POSITION; fixed4 color : COLOR; float3 uv : TEXCOORD0; UNITY_FOG_COORDS(1) };
            Fragment vert(Vertex v)
            {
                Fragment o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            float3 flame(float2 uv, float frame)
            {
                float2 tile = float2(fmod(frame, 4), 3 - floor(frame / 4));
                return tex2D(_MainTex, (tile + clamp(uv,.005,.995)) * .25).rgb;
            }
            half4 frag(Fragment i) : SV_Target
            {
                float t = frac((_Time.y * 18 + i.uv.z * 16) / 16) * 16;
                float frame = floor(t);
                float3 rgb = flame(i.uv.xy,frame);
                if (_DrivingFireReduction < 1.5)
                    rgb = lerp(rgb, flame(i.uv.xy,fmod(frame+1,16)), frac(t));
                float peak = max(rgb.r,max(rgb.g,rgb.b));
                float edge = smoothstep(0,.13,i.uv.y) * smoothstep(0,.065,1-i.uv.y);
                float opacity = saturate(peak * 2.8) * edge * i.color.a;
                rgb += float3(.22,.34,.24) * smoothstep(.68,1,peak);
                half4 col = half4(rgb * (1.35 + .45 * peak) * i.color.rgb * edge * i.color.a, opacity);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,col,half4(unity_FogColor.rgb * opacity,opacity));
                return col;
            }
            ENDCG
        }
    }
}
