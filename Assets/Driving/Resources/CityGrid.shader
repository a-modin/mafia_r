Shader "Driving/CityGrid"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Output { float4 pos : SV_POSITION; float2 world : TEXCOORD0; };
            Output vert(float4 vertex : POSITION)
            {
                Output o;
                o.pos = mul(UNITY_MATRIX_VP, vertex);
                o.world = vertex.xz;
                return o;
            }

            float lines(float2 cell)
            {
                float2 pixel = max(fwidth(cell), 0.00001);
                float2 d = abs(frac(cell + .5) - .5) / pixel;
                float2 coverage = (1 - smoothstep(.1, 1.1, d)) * (1 - smoothstep(.08, .35, pixel));
                return max(coverage.x, coverage.y);
            }

            float _Step;
            half4 frag(Output i) : SV_Target
            {
                float2 cell = i.world / _Step;
                float fine = lines(cell);
                float major = lines(cell / 10);
                float2 axes = 1 - smoothstep(.4, 1.6, abs(cell) / max(fwidth(cell), .00001));
                half3 color = lerp(half3(.20,.29,.39), half3(.06,.30,.56), major);
                color = lerp(color, half3(.91,.18,.12), axes.y);
                color = lerp(color, half3(.08,.47,1), axes.x);
                float opacity = max(max(fine * .42, major * .74), max(axes.x, axes.y));
                return half4(color, opacity);
            }
            ENDCG
        }
    }
}
