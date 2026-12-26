Shader "Driving/Ground Ash"
{
    Properties
    {
        _Density ("Coverage", Range(0,1)) = 0
        _Vehicle ("Vehicle ash", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" }
        Pass
        {
            ZWrite Off
            ColorMask RGB
            Offset -1, -1
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4x4 unity_Projector;
            float _Density, _Vehicle;
            float4 _Plane;
            struct v2f { float4 pos : SV_POSITION; float4 proj : TEXCOORD0; float3 world : TEXCOORD1; float up : TEXCOORD2; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.proj = mul(unity_Projector, v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.up = UnityObjectToWorldNormal(v.normal).y;
                return o;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                            lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float height = dot(_Plane, float4(i.world,1));
                clip(.35 - abs(height));
                float2 p = i.world.xz;
                float radius = length(2*i.proj.xy/i.proj.w-1);
                float irregular = .32*(noise(p*1.2)-.5) + .12*(noise(p*4)-.5);
                // Keep a dense core under the wreck and fade out before the projector bounds.
                irregular *= 1 - _Vehicle * smoothstep(.72, 1, radius);
                float distance = radius * (1 + irregular);
                float edge = 1-smoothstep(.08 + .15*_Vehicle, .93 + .07*_Vehicle, distance);
                float grain = lerp(.96 + .04*_Vehicle, .65+.33*noise(p*9), saturate(distance*(1.6 - .6*_Vehicle)));
                float soot = edge * _Density * (1 + .08*_Vehicle) * grain * smoothstep(.48,.8,i.up);
                return fixed4(1-soot*float3(.98,.985,1),1);
            }
            ENDCG
        }
    }
}
