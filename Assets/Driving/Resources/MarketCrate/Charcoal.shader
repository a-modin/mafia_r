Shader "Driving/Charcoal"
{
    Properties { _MainTex ("Grain", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        struct Input { float2 uv_MainTex; float4 color : COLOR; };
        void surf(Input i, inout SurfaceOutputStandardSpecular o)
        {
            float2 uv = i.uv_MainTex;
            float grain = tex2D(_MainTex, uv).g;
            float fine = tex2D(_MainTex, uv * float2(2, 4)).g;
            float stain = tex2D(_MainTex, uv * .42 + .36).g;
            float ash = smoothstep(.38, .72, grain * .5 + fine * .25 + stain * .25);
            // Short transverse fissures, interrupted by longer cracks along the fibres.
            float2 cells = uv * float2(23, 80);
            cells.y += sin(uv.x*33 + 7*stain)*.27 + grain*.4;
            cells.x += floor(cells.y)*.413 + .43*sin(uv.x*94 + .71) + fine*.53;
            float2 edge = abs(frac(cells) - .5);
            float cracks = smoothstep(.398, .49, max(edge.x,edge.y)) * saturate(1.6 - 1.8*grain);
            float3 coal = lerp(float3(.007,.006,.005), float3(.073,.063,.056), saturate(grain*grain + fine*.22));
            o.Albedo = lerp(coal, float3(.16,.155,.15), ash * ash) * i.color.r * (1 - .84*cracks);
            o.Specular = (.049 + fine*.056) * (1 - .75*cracks);
            o.Smoothness = .1 + .15*fine;
        }
        ENDCG
    }
}
