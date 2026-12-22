Shader "Driving/GrandmotherEyes"
{
    Properties { _Iris ("Iris", Color) = (.28,.36,.37,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0
        fixed4 _Iris;
        struct Input { float2 eye; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.eye = v.texcoord.xy;
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 p = i.eye;
            float r = length(p);
            float aa = clamp(fwidth(r), .035, .6);
            float rim = 1 - smoothstep(.96-aa, .96+aa, r);
            float pupil = 1 - smoothstep(.45-aa, .45+aa, r);
            float iris = 1 - smoothstep(.72, .94, r);
            float glint = 1 - smoothstep(.055, .14+aa*.35, length(p-float2(.24,.26)));
            half3 white = half3(.53,.48,.42) * saturate(.95 - .09 * abs(p.x) - .4 * p.y);
            half3 colour = _Iris.rgb * (.24 + iris * (.64 - .38 * p.y));
            o.Albedo = lerp(lerp(white, colour, rim), half3(.009,.007,.006), pupil);
            o.Albedo *= 1 - .52 * smoothstep(.05, .72, p.y);
            o.Emission = glint * .46;
            o.Smoothness = .32;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
