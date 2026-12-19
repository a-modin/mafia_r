Shader "Driving/Beacon Lens"
{
    Properties
    {
        _Color ("Lens", Color) = (0.05, 0.28, 0.85, 1)
        [PerRendererData] _Pulse ("Reflector", Range(0, 1)) = 0
        [PerRendererData] _RotorAxis ("Rotor axis", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0
        #include "BeaconOptics.cginc"
        half3 _Color;
        half _Pulse;
        float3 _RotorAxis;

        struct Input { float3 lensPos; float3 worldPos; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.lensPos = v.vertex.xyz;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 centre = float3(.415, .002, 0);
            float3 p = IN.lensPos - centre;
            float3 eye = BeaconView(mul(unity_ObjectToWorld, float4(centre,1)).xyz);
            float facing = BeaconFacing(eye, UnityObjectToWorldDir(_RotorAxis));
            float flash = BeaconFlash(facing);
            float3 view = normalize(mul((float3x3)unity_WorldToObject, BeaconView(IN.worldPos)));
            float3 core = _Color.r > _Color.b ? float3(1,.83,.12) : float3(.64,.98,1);
            float3 tint = _Color * _Color;
            float3 offset = p - view * dot(p, view);
            float3 axis = _RotorAxis - view * dot(view, _RotorAxis);
            float ribs = .91 + .09 * cos(540 * p.x) * cos(540 * p.z);
            float aa = clamp(length(fwidth(offset)), .001, .025);

            // Look through the top at the backs of two flared reflector cups
            // and their common shaft. The round openings face out horizontally.
            float top = smoothstep(.22, .72, abs(view.y));
            float2 rotor = p.xz - view.xz * p.y * sign(view.y) / max(.2, abs(view.y));
            float along = abs(dot(rotor, _RotorAxis.xz));
            float across = abs(dot(rotor, float2(-_RotorAxis.z, _RotorAxis.x)));
            float bevel = .011 + aa;
            float bowl = along - 18 * across * across;
            float cupBack = smoothstep(.023-bevel,.023+bevel,bowl) * (1-smoothstep(.063,.092,along));
            float shaft = (1-smoothstep(.007,.021,across)) * (1-smoothstep(.025,.05,along));
            float lip = exp2(-95 * abs(along-.08)) * (1-smoothstep(.032,.064,across));
            float metal = top * (.24 * shaft + .39 * cupBack + .5 * lip);
            float diffuse = exp2(-53 * dot(rotor,rotor) - 100 * across * across);
            float3 light = top * tint * (.06 * shaft + .11 * cupBack + .27 * lip + .31 * diffuse);
            [unroll]
            for (int i = -1; i <= 1; i += 2)
            {
                float d = length(offset - i * .075 * axis);
                float cup = 1 - smoothstep(.033 - aa, .052 + aa, d);
                float rim = exp2(-abs(d - .043) * 250);
                metal += (1-top) * (.28 * cup + rim * .38);
                light += (1-top) * tint * (.53 * cup + .24 * exp2(-115*d*d) + .18 * rim);
            }
            float r = length(offset - BeaconOffset(eye, facing) * axis);
            float disc = 1 - smoothstep(.029 - aa, .039 + aa, r);
            light += flash * (tint * 1.12 * exp2(-84*r*r) + core * lerp(disc, exp2(-410*r*r), top));
            o.Albedo = _Color * ribs * (.22 + .32 * metal);
            o.Smoothness = .79;
            o.Metallic = .12;
            o.Emission = _Color * (.045 + .15 * metal) + _Pulse * light * (.6 + .4 * ribs);
        }
        ENDCG
    }
    FallBack "Standard"
}
