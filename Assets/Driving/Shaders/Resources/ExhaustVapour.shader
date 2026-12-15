Shader "Driving/Exhaust Vapour"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            Tags { "LightMode"="Vertex" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct Vertex { float4 vertex : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Fragment { float4 pos : SV_POSITION; half4 color : COLOR; float3 uvHeight : TEXCOORD0; UNITY_FOG_COORDS(1) };
            float _DrivingSmokeReduction;

            Fragment vert(Vertex v)
            {
                Fragment o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uvHeight = float3(v.uv * 2 - 1, mul(unity_ObjectToWorld, v.vertex).y);
                // Evaluate the nearby lamps once per vertex, including their spot cones.
                float3 light = ShadeVertexLightsFull(v.vertex, float3(0,1,0), 4, true);
                // Vapour scatters sky and lamp light. Remove the ambient term
                // already included by ShadeVertexLightsFull before adding the sky.
                float3 direct = max(0, light - UNITY_LIGHTMODEL_AMBIENT.rgb);
                o.color.rgb = v.color.rgb * saturate(1.25 * unity_AmbientSky.rgb + .32 * direct);
                o.color.a = v.color.a * smoothstep(.12, .65, length(UnityObjectToViewPos(v.vertex)));
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            float hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031,.1030,.0973));
                a += dot(a, a.yzx + 33.33);
                return frac((a.x + a.y) * a.z);
            }

            float noise2(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                            lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }

            half4 frag(Fragment i) : SV_Target
            {
                // The billboards rotate independently, so the two scales drift across each other.
                float2 p = i.uvHeight.xy;
                float2 flow = float2(.135, -.26) * _Time.y;
                float cloud = noise2(p * 2.15 + flow) - .5;
                if (_DrivingSmokeReduction < 1.5) cloud += .52 * (noise2(p * 4.7 - flow) - .5);
                if (_DrivingSmokeReduction < .5) cloud += .24 * (noise2(p * 10.1 + flow.yx) - .5);
                float r = length(p);
                float density = (1 - smoothstep(.04, .94, r - .4 * cloud)) * (1 - smoothstep(.7,1,r));
                half4 col = i.color;
                col.rgb *= .96 + .18 * cloud;
                // Feather the lower edge at road level without a camera depth pass.
                col.a *= 1.2 * density * saturate(.8 + cloud) * smoothstep(0, .27, i.uvHeight.z);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
}
