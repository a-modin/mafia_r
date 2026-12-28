Shader "Driving/Courtyard tyre"
{
    Properties
    {
        _Tread ("Winter tread", 2D) = "gray" {}
        _Condition ("Wear, dirt, damage, snow", Vector) = (.65,.48,.55,.7)
        _Seed ("Variation", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard vertex:vert addshadow
        sampler2D _Tread;
        float4 _Condition;
        float _Seed;
        struct Input
        {
            float3 localPos;
            float3 surface; // tread mask, exposure, world-space slope
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.localPos = v.vertex.xyz;
            o.surface = float3(v.color.rg, UnityObjectToWorldNormal(v.normal).y);
            float3 axis = abs(v.normal.x)<.98 ? float3(1,0,0) : float3(0,1,0);
            v.tangent = float4(normalize(axis - v.normal * dot(axis,v.normal)), -1);
        }

        float hash(float3 p)
        {
            p = frac(p * .1031);
            p += dot(p,p.yzx+33.33);
            return frac((p.x+p.y)*p.z);
        }

        float noise3(float3 p)
        {
            float3 a = floor(p), t = frac(p);
            t = t*t*(3-2*t);
            float3 x = float3(1,0,0), y = x.zxy, z = x.yzx;
            return lerp(lerp(lerp(hash(a),hash(a+x),t.x),lerp(hash(a+y),hash(a+x+y),t.x),t.y),
                        lerp(lerp(hash(a+z),hash(a+x+z),t.x),lerp(hash(a+y+z),hash(a+x+y+z),t.x),t.y),t.z);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float4 state = saturate(_Condition);
            float3 p = IN.localPos;
            float2 uv = float2(.5+1.4*p.x/length(p.yz), atan2(p.z,p.y)*(36/6.2831853));
            // Keep the mip level continuous where atan2 wraps underneath a full tyre.
            float2 angular = float2(-p.z,p.y)*(36/6.2831853)/dot(p.yz,p.yz);
            half3 relief = tex2Dgrad(_Tread,uv,float2(ddx(uv.x),dot(ddx(p.yz),angular)),
                float2(ddy(uv.x),dot(ddy(p.yz),angular))).rgb;
            float3 q = p + _Seed*.73;
            half patch = noise3(q*12);
            half grain = noise3(q*156);
            half mottling = .58*patch + .26*noise3(q*43) + .16*grain;
            half tread = IN.surface.x*(1-.93*state.x);
            half3 rubber = half3(.021,.023,.025)*(.74+.62*grain+.5*state.x);
            rubber *= 1-tread*(1-relief.b)*.71;
            half mud = smoothstep(.83,.99,mottling+.65*state.y)*state.y;
            rubber = lerp(rubber,half3(.145,.097,.058)*(.5+grain),mud);
            float3 scratches = float3(q.x+q.z*.38,q.y-q.z*.37,q.z);
            half cut = abs(noise3(scratches*float3(75,115,13))-.5);
            half scar = (1-smoothstep(.018,.085,cut))*smoothstep(.65,.83,1-mottling+.39*state.z)*state.z;
            rubber = lerp(rubber,half3(.006,.005,.004),scar);
            rubber += scar*(1-scar)*.24*grain;
            // Snow stays on the upper faces after rotation, with less settling inside the casing.
            half slope = IN.surface.z + .54*(mottling-.5) + .18*(grain-.5);
            half limit = 1.21-1.08*state.w;
            half snow = smoothstep(limit,limit+.19,slope)*smoothstep(0,.22,state.w)*IN.surface.y;
            o.Albedo = lerp(rubber,half3(.79,.84,.9)*(.78+.18*grain+.09*patch),snow);
            o.Normal = normalize(half3(((relief.rg*2-1)*tread+half2(scar,-scar)*.6)*(1-.94*snow),1));
            o.Smoothness = lerp(.28-.14*mud,.15,snow);
            o.Occlusion = lerp(.5,1,IN.surface.y);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
