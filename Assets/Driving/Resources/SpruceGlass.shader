Shader "Driving/Spruce Glass"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard addshadow
        #pragma target 3.0
        struct Input { float4 color : COLOR; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half glow = i.color.a;
            o.Albedo = i.color.rgb;
            o.Metallic = .42;
            o.Smoothness = .88;
            // Only the bulbs use a white core. The star keeps its red gradient.
            o.Emission = glow * (i.color.rgb * 3 + .24 * step(.99, glow));
        }
        ENDCG
    }
    FallBack "Diffuse"
}
