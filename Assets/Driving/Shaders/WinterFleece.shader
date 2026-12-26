Shader "Driving/Winter fleece"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        struct Input
        {
            float4 color : COLOR;
            float3 local;
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.local = v.vertex.xyz;
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            // Fine fibres follow the hat through every pose. Fade the grain at a distance.
            float3 p = i.local * 550;
            float3 cell = frac(floor(p) * float3(.1031,.103,.0973));
            cell += dot(cell, cell.yzx + 33.33);
            float fuzz = frac((cell.x + cell.y) * cell.z) - .5;
            float detail = saturate(1 - length(fwidth(p)) * .24);
            o.Albedo = i.color.rgb * (1 + fuzz * detail * (.18 + .24 * i.color.g));
            o.Smoothness = .08;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
