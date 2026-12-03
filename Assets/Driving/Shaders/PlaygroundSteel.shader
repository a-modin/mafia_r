Shader "Driving/Playground Steel"
{
    Properties
    {
        _GridSpacing ("Grid spacing (m)", Float) = 8
        _LineWidth ("Paint width (m)", Float) = .04
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.5
        #include "BenchFinish.cginc"

        float _GridSpacing, _LineWidth;
        struct Input { float3 worldPos; };

        float scratches(float2 p, float seed)
        {
            float2 cell = floor(p);
            float2 uv = frac(p) - .5;
            float pick = benchHash(float3(cell, seed));
            float edge = abs(uv.y + (pick - .5) * uv.x * .38);
            float aa = max(.007, fwidth(p.y));
            float width = .014;
            float stroke = saturate((width + aa * .5 - edge) / aa) * saturate(2 * width / aa);
            return stroke * (1 - smoothstep(.14, .47, abs(uv.x))) * smoothstep(.72, .96, pick);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz;
            float grain = benchNoise(float3(p * float2(5, 46), 3));
            grain = lerp(grain, .5, saturate(fwidth(p.y) * 40));
            float2 diagonal = float2(dot(p,float2(.87,.50)), dot(p,float2(-.50,.87)));
            float scuff = max(scratches(diagonal * float2(1.9, 8), 19),
                              scratches(float2(p.y, p.x + .27*p.y) * float2(3, 12), 4));

            float3 steel = float3(.115,.122,.128) * lerp(.98, 1.02, grain);
            steel = lerp(steel, float3(.15,.16,.166), scuff);

            // Pixel footprint keeps centimetre-wide paint legible from a moving camera.
            float2 dist = abs(frac(p / _GridSpacing + .5) - .5) * _GridSpacing;
            float2 pixel = max(fwidth(p), .001);
            float2 coverage = saturate(min(.5 * (_LineWidth + pixel) - dist, _LineWidth) / pixel);
            float paint = max(coverage.x, coverage.y);
            o.Albedo = lerp(steel, float3(.199,.204,.209), paint);
            o.Metallic = lerp(.22 + .08*scuff, .22, paint);
            o.Smoothness = lerp(.28 + .04*grain + .06*scuff, .27, paint);
        }
        ENDCG
    }
    Fallback "Standard"
}
