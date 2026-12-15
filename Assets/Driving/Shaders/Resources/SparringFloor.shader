Shader "Driving/Sparring Floor"
{
    Properties
    {
        _Color ("Graphite", Color) = (.038,.045,.06,1)
        _WhiteFloor ("White floor", Range(0,1)) = 0
        _Relief ("Relief", Range(0,2)) = 1
        _Gloss ("Polish", Range(0,1)) = .82
        [HideInInspector] _Reflection ("Arena", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows
        #pragma target 3.0
        sampler2D _Reflection;
        float4 _Reflection_TexelSize;
        half4 _Color;
        half _Relief, _Gloss, _WhiteFloor;
        struct Input { float4 screenPos; float3 worldPos; float3 worldNormal; INTERNAL_DATA };

        float hash(float2 p)
        {
            float3 q = frac(p.xyx * float3(.1031,.103,.0973));
            q += dot(q, q.yzx + 33.33);
            return frac((q.x + q.y) * q.z);
        }

        float noise(float2 p)
        {
            float2 c = floor(p), w = frac(p);
            w = w*w*(3-2*w);
            return lerp(lerp(hash(c), hash(c+float2(1,0)), w.x),
                        lerp(hash(c+float2(0,1)), hash(c+1), w.x), w.y);
        }

        // Stagger short, slightly curved scoring marks, fading subpixel widths with distance.
        float scores(float2 p)
        {
            float2 grid = p * float2(1.4, 9);
            float seed = hash(floor(grid));
            float2 uv = frac(grid) - .5;
            float d = abs(uv.y + (seed-.5)*(.48 + uv.x*.6) + .28*uv.x*uv.x);
            float aa = max(.015, fwidth(grid.y)*.6);
            return saturate(1-d/aa) * (.015/aa) * saturate(1-abs(uv.x)*2.4) * step(.56,seed);
        }

        // Integrate narrow lines over the pixel footprint at the far end of the arena.
        float gridLine(float2 distance, float2 footprint, float width)
        {
            float2 coverage = saturate((width*.5 - distance)/footprint + .5)
                            - saturate((-width*.5 - distance)/footprint + .5);
            return max(coverage.x, coverage.y);
        }

        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            float2 p = IN.worldPos.xz;
            float2 q = float2(.8*p.x+.6*p.y, .8*p.y-.6*p.x);
            float2 pixel = max(fwidth(p),.0001);
            float2 edge = abs(frac(p/3 + .5) - .5)*3;
            float major = gridLine(edge,pixel,.048);
            float seam = gridLine(edge,pixel,.092);
            float fine = gridLine(abs(frac(p*2+.5)-.5)*.5,pixel,.009);
            float panel = hash(floor(p/3));
            float cloud = noise(p*.75);
            float grain = noise(q*22);
            float wear = smoothstep(.55,.78,noise(q*1.25)*.78 + grain*.22);
            float cuts = wear * (scores(q) + scores(p.yx*1.4) + scores(float2(q.y,-q.x)*.74));
            float height = .002*cloud + .00016*grain - .003*cuts - .00055*seam;
            // Convert screen derivatives to a world-space slope for the horizontal slab.
            float2 dx = ddx(p), dy = ddy(p);
            float det = dx.x*dy.y - dx.y*dy.x;
            float2 slope = (ddx(height)*float2(dy.y,-dy.x) + ddy(height)*float2(-dx.y,dx.x))
                         * sign(det)/max(abs(det),1e-8);
            float3 n = normalize(float3(-slope.x*_Relief,1,-slope.y*_Relief));
            o.Normal = float3(dot(n,WorldNormalVector(IN,float3(1,0,0))),
                              dot(n,WorldNormalVector(IN,float3(0,1,0))),
                              dot(n,WorldNormalVector(IN,float3(0,0,1))));
            // Invert the painted grid on light panels to keep both line weights visible.
            // Fade the fine grid as projected cells shrink to reduce shimmer during camera motion.
            half detail = 1 - smoothstep(.018, .05, max(pixel.x, pixel.y));
            half paint = max(.32 * major, .095 * fine * detail);
            half3 metal = _Color.rgb * (.72 + .3*panel + .2*cloud) + .38*cuts;
            half3 pearl = half3(.62,.62,.62) * (.91 + .085*panel + .095*cloud) - .3*cuts;
            half3 surfaceColor = lerp(metal, pearl, _WhiteFloor);
            half lineColor = lerp(.78, .12, _WhiteFloor);
            o.Albedo = lerp(surfaceColor, lineColor.xxx, paint);
            o.Smoothness = lerp(saturate(_Gloss + .05*panel - .09*wear - .45*cuts - .35*seam), .28, paint);
            o.Specular = half3(.065,.076,.091) * (1-.75*seam);

            float2 uv = IN.screenPos.xy / IN.screenPos.w;
            uv.x = 1-uv.x;
            // Filter just the mirror image, with a consistent radius across resolutions.
            uv += n.xz * .018;
            float lod = max(0, log2(_Reflection_TexelSize.w * .018));
            float2 r = abs(_Reflection_TexelSize.xy) * exp2(lod) * .45;
            half4 reflected = .25 * (
                tex2Dlod(_Reflection, float4(uv + r, 0, lod)) +
                tex2Dlod(_Reflection, float4(uv - r, 0, lod)) +
                tex2Dlod(_Reflection, float4(uv + float2(r.x,-r.y), 0, lod)) +
                tex2Dlod(_Reflection, float4(uv - float2(r.x,-r.y), 0, lod)));
            reflected.a *= saturate(1.2 - 1.2*length(uv-.5));
            half reflectionWeight = reflected.a * .55 * (1-seam) * (1-paint);
            o.Albedo *= 1 - _WhiteFloor * reflectionWeight;
            o.Emission = reflected.rgb * reflectionWeight;
        }
        ENDCG
    }
    FallBack "Standard"
}
