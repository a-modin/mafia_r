Shader "Driving/Pistol Flash"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float _Seed, _Phase;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 axis : TEXCOORD1; };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                // Face each camera independently, including the floor reflection.
                float3 center = UnityObjectToViewPos(float3(0,0,0));
                float size = length(mul((float3x3)unity_ObjectToWorld, float3(0,0,1)));
                o.pos = mul(UNITY_MATRIX_P, float4(center + float3(vertex.xy * size, 0), 1));
                o.uv = vertex.xy * 2;
                o.axis = normalize(mul((float3x3)UNITY_MATRIX_MV, float3(0,0,1))).xy;
                return o;
            }

            float hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.103,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float noise(float2 p)
            {
                float2 a = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),
                            lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv - i.axis * (.14 + .14 * _Phase);
                float2 flow = p * 8 + _Seed - i.axis * _Phase * 2;
                float turbulence = noise(flow) + .42 * noise(flow * 2.7);
                float radius = length(p + i.axis * dot(p, i.axis) * .2) / (.29 + .09 * _Phase);
                float fire = saturate(1.02 - radius + .97 * (turbulence - .62));
                // Short bright jet from the bore into the expanding flame.
                float2 jet = i.uv + i.axis * .2;
                jet -= i.axis * clamp(dot(jet, i.axis) / max(.001, dot(i.axis,i.axis)), 0, .35);
                float core = exp2(-dot(jet, jet)*360);
                float halo = exp2(-dot(p,p)*12);
                float3 rgb = float3(1,.26,.035) * (fire * 1.35 + halo * .33)
                    + float3(1,.85,.58) * (smoothstep(.39,.92,fire) * 1.65 + core * 1.35);
                float energy = 1 - smoothstep(0,1,_Phase);
                return half4(rgb * energy * (1-smoothstep(.78,1,length(i.uv))), 0);
            }
            ENDCG
        }
    }
}
