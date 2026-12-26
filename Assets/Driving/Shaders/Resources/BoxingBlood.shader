Shader "Driving/Boxing Blood"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Cull Off
        ColorMask RGB

        // Stains are an absorption layer over the shaded floor or snow.
        Pass
        {
            ZWrite Off
            Offset -1, -1
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #pragma target 3.0
            #pragma multi_compile_local __ SURFACE_BLOOD
            #ifdef SURFACE_BLOOD
            int _Blots;
            float2 _BlotScale;
            float3 _BlotMin, _BlotMax;
            float4 _BlotX[16], _BlotY[16], _BlotDepth[16], _BlotData[16];
            #endif
            struct v2f { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                #ifdef SURFACE_BLOOD
                o.uv = v.vertex;
                #else
                float travel = v.texcoord1.x;
                float remaining = saturate(1 - (_Time.y - v.texcoord1.y) / .065);
                o.uv = float4(v.texcoord.xyz, travel * (1 - remaining * remaining));
                o.uv.x += saturate(o.uv.x) * travel;
                if (o.uv.z < .5) o.pos = float4(2,2,2,1);
                #endif
                return o;
            }
            float3 stain(float2 p, float seed, float reach)
            {
                float radius = length(p);
                float angle = atan2(p.y,p.x);
                float edge = seed > 100
                    ? .77 + .085*sin(angle*2+seed) + .060*sin(angle*3-seed)
                        + .030*sin(angle*8+seed) + .016*sin(angle*15-seed)
                    : .72 + .049*sin(angle*5+seed) + .037*sin(angle*11-seed)
                        + .018*sin(angle*19+seed);
                float grain = frac(sin(dot(floor(p*41), float2(12.9898,78.233)) + seed)*4375.13);
                float softness = seed > 100 ? .13 : .20;
                float coverage = 1 - smoothstep(edge-.05-softness, edge-.05+softness, radius + .08*(grain-.5));
                // A narrowing film along the direction of travel. Keep the
                // leading tip rounded and let small gaps show near its end.
                float t = saturate(p.x / max(reach, .001));
                float halfWidth = lerp(.62, .13, sqrt(t)) * (1 + .09*sin(13*p.x + seed));
                float distanceToStroke = length(float2(p.x - clamp(p.x, 0, reach), p.y));
                float film = 1 - smoothstep(halfWidth - .12, halfWidth + .10, distanceToStroke + .11*(grain-.5));
                film *= saturate(reach * 2) * (1 - .34*t);
                coverage = max(coverage, film);
                radius = saturate(radius);
                float3 transmission = float3(.42 + .12*radius + .035*sin(seed) + .05*(grain-.5), .04, .07);
                return lerp(1.0.xxx, transmission, coverage);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                #ifdef SURFACE_BLOOD
                UNITY_BRANCH if (any(i.uv.xyz < _BlotMin) || any(i.uv.xyz > _BlotMax)) discard;
                float3 colour = 1;
                for (int j = 0; j < _Blots; j++)
                {
                    float4 data = _BlotData[j];
                    float radius = data.x * (data.z > 100 ? _BlotScale.x : 1);
                    float2 p = float2(dot(_BlotX[j], i.uv), dot(_BlotY[j], i.uv)) / radius;
                    float reach = min(.14 / radius, data.y / data.x) * (data.z > 100 ? _BlotScale.y : 1);
                    if (abs(p.y) > 1 || p.x < -1 || p.x > reach + 1 ||
                        abs(dot(_BlotDepth[j], i.uv)) > min(.009, radius * .32)) continue;
                    float remaining = saturate(1 - (_Time.y - data.w) / .065);
                    // Overlapping drops merge into one wet patch.
                    colour = min(colour, stain(p, data.z, reach * (1 - remaining * remaining)));
                }
                return fixed4(colour, 1);
                #else
                return fixed4(stain(i.uv.xy, i.uv.z, i.uv.w), 1);
                #endif
            }
            ENDCG
        }

        // Airborne drops have no underlying surface. Light the small rounded
        // samples with the main light and the scene's ambient probe.
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ SURFACE_BLOOD
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                SHADOW_COORDS(2)
            };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xyz;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o)
                #ifdef SURFACE_BLOOD
                o.pos = float4(2,2,2,1);
                #endif
                if (o.uv.z > .5) o.pos = float4(2,2,2,1);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv.xy;
                float radius = length(p);
                clip(.87 - radius - .1*p.x);
                half3 n = mul((half3x3)UNITY_MATRIX_I_V, half3(p,sqrt(saturate(1-dot(p,p)))));
                half3 l = normalize(UnityWorldSpaceLightDir(i.world));
                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                half3 direct = _LightColor0.rgb * atten;
                half3 diffuse = max(0, ShadeSH9(half4(n,1))) + direct * (.25 + .75*saturate(dot(n,l)));
                half3 h = normalize(l + normalize(UnityWorldSpaceViewDir(i.world)));
                half gloss = pow(saturate(dot(n,h)), 24);
                return fixed4(half3(.36,.012,.022) * diffuse + .11 * gloss * direct, 1);
            }
            ENDCG
        }
    }
}
