Shader "Driving/Traffic lens"
{
    Properties
    {
        _Color ("Filter", Color) = (1,.08,.025,1)
        _Core ("Filament", Color) = (1,.68,.22,1)
        [PerRendererData] _Lit ("Lamp", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0
        half3 _Color, _Core;
        half _Lit;
        struct Input { float2 lens; float3 worldPos; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.lens = v.texcoord.xy;
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 p = i.lens.xy * 2 - 1;
            float r2 = dot(p,p);
            float2 cell = p * float2(12,9) * (1 + .095*r2);
            float2 fade = 1 - smoothstep(.19,.62,fwidth(cell));
            float2 rib = pow(abs(cos(cell * UNITY_PI)), 12) * fade;
            float glass = (1-.46*rib.x) * (1-.38*rib.y);
            float2 slope = sin(cell * 2*UNITY_PI) * fade;
            float gleam = .5 + .5 * slope.x * slope.y;
            float3 eye = normalize(mul((float3x3)unity_WorldToObject, UnityWorldSpaceViewDir(i.worldPos)));
            float2 offset = p + .29 * eye.xy;
            float spot = dot(offset,offset);
            float sky = exp2(-35 * pow(abs(p.y-.34+.2*eye.y+.15*r2),2));
            float shade = 1-smoothstep(.35,1,p.y)*.65;
            float rim = 1-.64*smoothstep(.77,1.04,r2);
            o.Albedo = (.026 + _Color * .11) * glass * shade;
            o.Smoothness = .76;
            o.Metallic = .21;
            float3 reflected = float3(.10,.14,.19) * sky * (.35 + .65*gleam);
            float3 bulb = _Color * (.68 + .78*exp2(-4*spot)) + _Core * 1.05*exp2(-20*spot);
            o.Emission = rim * glass * (reflected + _Lit * bulb * (1.16+.42*gleam));
        }
        ENDCG
    }
    FallBack "Standard"
}
