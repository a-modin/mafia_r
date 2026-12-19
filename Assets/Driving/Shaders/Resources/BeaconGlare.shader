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
        Pass
        {
            Name "Lens reflections"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../BeaconOptics.cginc"
            float3 _RotorAxis, _Tint;
            float _FlareVisibility;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 ghost : TEXCOORD1;
                float energy : TEXCOORD2;
            };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                float3 centre = unity_ObjectToWorld._m03_m13_m23;
                float3 eye = BeaconView(centre);
                float3 dir = UnityObjectToWorldDir(_RotorAxis);
                float facing = BeaconFacing(eye, dir);
                float flash = BeaconFlash(facing);
                float3 p = UnityWorldToViewPos(centre + BeaconOffset(eye, facing) * dir);
                p.z += .115;
                float4 clip = mul(UNITY_MATRIX_P, float4(p,1));
                // Measure the effect in fractions of the frame height, including orthographic views.
                float scale = abs(UNITY_MATRIX_P._m11) / max(.001, clip.w);
                float size = clamp(1.35 * scale + .14, .20, .58);
                float2 radial = -p.xy * scale;
                o.ghost = radial * (.37 / max(.45, length(radial)));
                o.energy = _FlareVisibility * flash * flash * smoothstep(.009, .055, scale);
                o.uv = v.vertex.xy * float2(2, 1);
                clip.xy += o.uv * size * clip.w * float2(_ScreenParams.y / _ScreenParams.x, 1);
                o.pos = o.energy > .001 ? clip : float4(0,0,0,1);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 d = abs(i.uv);
                float width = max(.005, fwidth(i.uv.y) * .68);
                float streak = exp2(-3.85*d.x) * (.77*exp2(-d.y/width) + .21*exp2(-34*d.y));
                streak *= 1 - smoothstep(.74, 1, d.x);
                float r = length(i.uv - i.ghost);
                float ring = .115 * exp2(-85 * abs(r - .087)) + .065 * (1-smoothstep(.04,.09,r));
                float echo = .17 * (1-smoothstep(.008,.04,length(i.uv + .63*i.ghost)));
                float ghosts = (ring + echo) * smoothstep(.07,.24,length(i.ghost));
                return half4(i.energy * ((_Tint + .16) * streak + (_Tint + .05) * ghosts), 0);
            }
            ENDCG
        }
    }
}
