Shader "Driving/Amber indicator"
{
    Properties
    {
        [HideInInspector] _LensXY ("XY lens plane", Float) = 0
        _Color ("Amber", Color) = (1,.45,.018,1)
        _Glossiness ("Smoothness", Range(0,1)) = .85
        [HDR] _EmissionColor ("Signal", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
            float _LensXY;
        #pragma target 3.0
        #pragma surface surf Standard vertex:vert
        #include "UnityCG.cginc"

        half4 _Color, _EmissionColor;
        half _Glossiness;

        struct Input { float2 prism; };
        void vert(inout appdata_full v, out Input o)
        {
            o.prism = lerp(v.vertex.xz, v.vertex.xy, _LensXY) / float2(.008, .005);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 keep = 1 - smoothstep(.18,.55,fwidth(i.prism));
            float2 facets = cos(2 * UNITY_PI * i.prism) * keep;
            half relief = .095 * facets.x + .125 * facets.y + .055 * facets.x * facets.y;
            half3 amber = _Color.rgb * (1 + relief);
            o.Albedo = amber * .84;
            o.Smoothness = _Glossiness - .07 * facets.y;
            // Keep the backing reflector amber in shade and retain the ribs on flash.
            o.Emission = .24 * amber + _EmissionColor.rgb * (.30 + .55 * relief);
        }
        ENDCG
    }
}
