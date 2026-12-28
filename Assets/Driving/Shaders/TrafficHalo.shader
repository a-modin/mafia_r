Shader "Driving/Traffic halo"
{
    Properties { [PerRendererData] _Tint ("Signal", Color) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        Cull Off ZWrite Off ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Tint;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 light : TEXCOORD1; };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                float3 centre = unity_ObjectToWorld._m03_m13_m23;
                float3 eye = unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz : normalize(_WorldSpaceCameraPos - centre);
                float3 front = UnityObjectToWorldDir(float3(0,0,-1));
                float overhead = smoothstep(.42,.85,dot(eye,UnityObjectToWorldDir(float3(0,1,0))));
                // At a steep viewing angle show scattered light just beyond the visor lip.
                float3 view = UnityWorldToViewPos(centre);
                float distanceScale = unity_OrthoParams.w > .5 ? unity_OrthoParams.y : -view.z;
                float farView = smoothstep(2.5,12,distanceScale);
                o.light = half3(smoothstep(.06,.68,dot(front,eye)), overhead, farView);
                view += mul((float3x3)UNITY_MATRIX_V,front) * (.045 * overhead * farView);
                view.z += .06;
                view.xy += vertex.xy * lerp(.78,lerp(.46,1.14,farView),overhead);
                o.pos = mul(UNITY_MATRIX_P, float4(view,1));
                o.uv = 2 * vertex.xy;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = dot(i.uv,i.uv);
                float scatter = .26 * exp2(-10*d) + .21 * exp2(-3.9*d);
                float spill = lerp(.35,1.65,i.light.z) * exp2(-65*d) + lerp(.2,.56,i.light.z) * exp2(-8*d);
                float glow = lerp(i.light.x * scatter, spill, i.light.y) / 3.0;
                return half4(_Tint.rgb * (glow * (1-smoothstep(.62,1,d))),0);
            }
            ENDCG
        }
    }
}
