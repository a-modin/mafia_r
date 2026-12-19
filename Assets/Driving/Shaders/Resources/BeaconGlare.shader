Shader "Driving/Beacon Glare"
{
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        Cull Off ZWrite Off ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../BeaconOptics.cginc"
            float3 _RotorAxis, _Tint;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float flash : TEXCOORD1; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                float3 centre = unity_ObjectToWorld._m03_m13_m23;
                float3 eye = BeaconView(centre);
                float3 dir = UnityObjectToWorldDir(_RotorAxis);
                float facing = BeaconFacing(eye, dir);
                float3 source = centre + BeaconOffset(eye, facing) * dir;
                float3 p = UnityWorldToViewPos(source);
                p.z += .115;
                p.xy += 1.6 * v.vertex.xy;
                o.pos = mul(UNITY_MATRIX_P, float4(p,1));
                o.uv = v.vertex.xy * 2;
                o.flash = BeaconFlash(facing);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float r2 = dot(i.uv,i.uv);
                float2 d = abs(i.uv);
                float rays = exp2(-65 * abs(d.y - .56 * d.x)) + exp2(-95 * d.y);
                float peak = i.flash * i.flash;
                float scatter = 1.25 * exp2(-29*r2) + .49 * exp2(-5*r2);
                float3 bloom = _Tint * (i.flash * scatter + peak * .56 * rays * exp2(-5*r2));
                float3 core = (1 + _Tint) * peak * (1.8 * exp2(-163*r2) + .24 * exp2(-28*r2));
                return half4((bloom + core) * (1-smoothstep(.68,1,r2)),0);
            }
            ENDCG
        }
    }
}
