Shader "Driving/Workshop Glass"
{
    Properties
    {
        _Color ("Reflection tint and strength", Color) = (0.76, 0.86, 0.94, 0.3)
        _Wear ("Facade wear", Range(0,1)) = 0
        [HideInInspector] _WeatherOffset ("Seed", Vector) = (0,0,0,0)
        _Daylight ("Daylight", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma target 3.0
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _Daylight, _Wear;
            float4 _WeatherOffset;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 worldPosition : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 pane : TEXCOORD2;
                float2 local : TEXCOORD3;
            };

            Varyings vert(appdata_base vertex)
            {
                Varyings result;
                result.position = UnityObjectToClipPos(vertex.vertex);
                result.worldPosition = mul(unity_ObjectToWorld, vertex.vertex).xyz;
                result.normal = UnityObjectToWorldNormal(vertex.normal);
                result.pane = vertex.texcoord.xy;
                result.local = float2(vertex.vertex.x + .73*vertex.vertex.z,vertex.vertex.y);
                return result;
            }

            float hash2(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            float dirtNoise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash2(cell), hash2(cell + float2(1, 0)), f.x),
                    lerp(hash2(cell + float2(0, 1)), hash2(cell + 1), f.x), f.y);
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normal);
                float3 view = normalize(_WorldSpaceCameraPos.xyz - input.worldPosition);
                float3 reflected = reflect(-view, normal);
                float horizon = smoothstep(-0.32, 0.56, reflected.y);
                float cloud = 0.5 + 0.5 * sin(dot(reflected, float3(13.7, 16.5, 8.7))
                    + 1.2 * sin(dot(reflected, float3(-19, 6, 11))));
                float3 sky = lerp(float3(.22, .27, .30), float3(.57, .70, .84), horizon);
                sky = lerp(sky, float3(.84, .87, .89), cloud * horizon * .28);
                float3 probe = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflected, .6), unity_SpecCube0_HDR);
                float3 day = lerp(sky, saturate(probe), .65);
                float fresnel = pow(1.0 - saturate(dot(normal, view)), 3.0);
                float2 pane = input.pane;
                float2 glassPoint = input.local + frac(_WeatherOffset.xy);
                float dust = dirtNoise(glassPoint * float2(12,14));
                float drip = dirtNoise(glassPoint * float2(41,2.1));
                float2 edge = min(pane,1-pane);
                float rim = 1-smoothstep(.0,.11,min(edge.x,edge.y*1.6)+.042*(dust-.5));
                float deposit = 1-smoothstep(0,.18,pane.y+.065*(drip-.5));
                float haze = saturate(.08 + _Wear * (.59*rim+.53*deposit+.73*smoothstep(.39,.83,dust*.43+drip*.57)));
                float alpha = saturate((_Color.a * .88 + fresnel * .40 + haze * .32) * lerp(.38, 1.0, _Daylight));
                day = lerp(day, float3(.54, .52, .46), haze * .66);
                float3 night = lerp(float3(.15, .20, .29), saturate(probe), .65);
                float3 color = lerp(night, day, _Daylight) * _Color.rgb;
                return fixed4(color, alpha);
            }
            ENDCG
        }
    }
}
