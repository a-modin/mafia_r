Shader "Driving/Winter Sky"
{
    Properties
    {
        _HorizonColor ("Horizon", Color) = (.39,.37,.37,1)
        _ZenithColor ("Zenith", Color) = (.21,.23,.27,1)
        _SunDirection ("Direction to sun", Vector) = (0,1,0,0)
        _SunColor ("Sun", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct SkyVertex
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            SkyVertex vert(float4 vertex : POSITION)
            {
                SkyVertex output;
                output.position = UnityObjectToClipPos(vertex);
                output.direction = vertex.xyz;
                return output;
            }

            float3 _HorizonColor, _ZenithColor, _SunDirection, _SunColor;

            float4 frag(SkyVertex input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                // City light on low cloud falls off quickly just above the skyline.
                float horizonGlow = exp2(-5.0 * max(direction.y, 0.0));
                float3 sky = lerp(_ZenithColor, _HorizonColor, horizonGlow);
                float sunDisk = smoothstep(.99975, .9999, dot(direction, _SunDirection));
                return float4(sky + _SunColor * sunDisk, 1);
            }
            ENDCG
        }
    }
}
