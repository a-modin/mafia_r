Shader "Driving/Winter tyre"
{
    Properties
    {
        _Color ("Rubber", Color) = (.14,.15,.16,1)
        _Tread ("Tread relief (RG slopes, B height)", 2D) = "gray" {}
        [HideInInspector] _TreadSnow ("Packed snow", Range(0,1)) = 0
        [HideInInspector] _TreadRadius ("Rolling radius", Float) = .31
        _TwinSpacing ("Dual tyre spacing", Float) = 0
        _Glossiness ("Rubber smoothness", Range(0,1)) = .24
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard vertex:vert
        sampler2D _Tread;
        fixed4 _Color;
        half _Glossiness, _TreadSnow;
        float _TreadRadius, _TwinSpacing;
        struct Input { float3 wheel; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.wheel = v.vertex.xyz;
            float3 n = normalize(v.normal);
            // Align tangent space with the axle across the tread and the roll direction around it.
            float3 axis = abs(n.x) < .98 ? float3(1,0,0) : float3(0,1,0);
            v.tangent = float4(normalize(axis - n * dot(axis,n)), -1);
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 radial = IN.wheel.yz;
            float radius = max(length(radial), .001);
            // Both driven tyres on the bus share a mesh and a wheel collider.
            float x = IN.wheel.x;
            if (_TwinSpacing > 0) x -= round(x / _TwinSpacing) * _TwinSpacing;
            float across = x / radius;
            float2 uv = float2(.5 + across * 1.4, atan2(radial.y,radial.x) * (36.0 / 6.2831853));
            // Differentiate the continuous circular coordinate across its wrap seam.
            float2 angularGradient = float2(-radial.y,radial.x) * (36.0 / 6.2831853) / (radius*radius);
            half3 tread = tex2Dgrad(_Tread, uv, float2(ddx(uv.x),dot(ddx(radial),angularGradient)),
                float2(ddy(uv.x),dot(ddy(radial),angularGradient))).rgb;
            half shoulder = (1-smoothstep(.26,.36,abs(across))) * smoothstep(.25,.28,radius);
            o.Albedo = _Color.rgb * lerp(.74,lerp(.34,1.1,tread.b),shoulder);
            o.Normal = normalize(half3((tread.rg*2-1)*shoulder,1));
            o.Smoothness = _Glossiness * lerp(1,.62+.38*tread.b,shoulder);
            o.Occlusion = lerp(1,.55+.45*tread.b,shoulder);
            // Packed grooves hold snow longer than the raised rubber blocks.
            float flecks = .5 + .25*sin(dot(IN.wheel,float3(157,93,61)))
                              + .25*sin(dot(IN.wheel,float3(81,-121,179)));
            float patch = .5 + .25*sin(dot(IN.wheel,float3(37,23,-31)) + 1.7*flecks)
                             + .25*sin(dot(IN.wheel,float3(-53,42,18)));
            float band = radius / _TreadRadius;
            half crown = smoothstep(.87,.98,band);
            half side = smoothstep(.67,.91,band + .17*(patch-.5) + .08*(flecks-.5));
            half threshold = lerp(.55-.28*patch, .04+.41*tread.b, crown) + .30*flecks;
            half snow = lerp(side*(.60+.38*patch),1,crown) *
                smoothstep(threshold,threshold+.22,_TreadSnow);
            o.Albedo = lerp(o.Albedo,half3(.82,.86,.9)*(.72+.16*flecks+.12*patch),snow);
            o.Normal = normalize(lerp(o.Normal,half3(0,0,1),snow*.52));
            o.Smoothness = lerp(o.Smoothness,.18,snow);
            o.Occlusion = lerp(o.Occlusion,1,snow*.8);
        }
        ENDCG
    }
}
