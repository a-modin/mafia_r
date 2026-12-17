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
        float4 _Reflection_TexelSize, _ReflectionFeet;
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

        // Broad changes in polish, with irregular edges and finer streaks within them.
        // Work in metres independently of the painted grid and the scratch mask.
        float polishWear(float2 p, float grain)
        {
            float2 warp = float2(noise(p*.48 + 13.7), noise(p*.57 - 6.2)) - .5;
            float2 u = p + warp * .92;
            float2 v = float2(.6*u.x - .8*u.y, .8*u.x + .6*u.y);
            float broad = noise(u * float2(.23, .34) + 5.37);
            float patches = noise(v * .81 - 2.7);
            float edges = noise(u * 2.18 + 9.23);
            float streaks = noise(v * float2(3.6, 9.2));
            float field = .49*broad + .24*patches + .14*edges + .08*streaks + .05*grain;
            return smoothstep(.49, .655, field) * (.68 + .21*streaks + .11*grain);
        }

        // Each patch contains a single tapered stroke. Keep the ends inside
        // the patch so neither position nor direction repeats at the grid lines.
        float scratch(float2 p, float size, float width)
        {
            float2 cell = floor(p / size);
            float seed = hash(cell + 7.19);
            float2 center = float2(hash(cell + 13.4), hash(cell - 9.7)) - .5;
            float2 delta = (frac(p / size) - .5 - center * .24) * size;
            float angle = seed * 3.141593;
            float2 axis = float2(cos(angle), sin(angle));
            float2 normal = float2(-axis.y, axis.x);
            float along = dot(delta, axis) / (size * lerp(.19, .36, hash(cell + 3.6)));
            float bend = (hash(cell - 5.2) - .5) * size * .025;
            float distance = abs(dot(delta, normal) + bend * along * along);
            float aa = max(width, .65 * (abs(dot(ddx(p), normal)) + abs(dot(ddy(p), normal))));
            float taper = 1 - smoothstep(.45, 1, abs(along));
            return saturate(1 - distance / aa) * (width / aa) * taper * lerp(.3, 1, hash(cell + 23.8));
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
            float major = gridLine(edge,pixel,.024);
            float fine = gridLine(abs(frac(p*2+.5)-.5)*.5,pixel,.009);
            float grain = noise(q*22);
            float scratchMask = smoothstep(.55,.78,noise(q*1.25)*.78 + grain*.22);
            float shortCuts = scratch(q + 1.37, .83, .002) + scratch(p - 2.74, .56, .0016);
            float longCuts = scratch(p + float2(6.1, 3.4), 8.5, .003)
                           + scratch(q + float2(2.2, 6.7), 9.4, .0025);
            float cuts = shortCuts * (.1 + .9 * scratchMask) + longCuts * (.36 + .36 * grain);
            float height = .00016*grain - .003*cuts;
            // Convert screen derivatives to a world-space slope for the horizontal slab.
            float2 dx = ddx(p), dy = ddy(p);
            float det = dx.x*dy.y - dx.y*dy.x;
            float2 slope = (ddx(height)*float2(dy.y,-dy.x) + ddy(height)*float2(-dx.y,dx.x))
                         * sign(det)/max(abs(det),1e-8);
            float3 n = normalize(float3(-slope.x*_Relief,1,-slope.y*_Relief));
            o.Normal = float3(dot(n,WorldNormalVector(IN,float3(1,0,0))),
                              dot(n,WorldNormalVector(IN,float3(0,1,0))),
                              dot(n,WorldNormalVector(IN,float3(0,0,1))));
            // Grid lines are pigment only. They share the floor normal, gloss and reflection.
            // Fade the fine grid as projected cells shrink to reduce shimmer during camera motion.
            half detail = 1 - smoothstep(.018, .05, max(pixel.x, pixel.y));
            half paint = max(.26 * major, .095 * fine * detail);
            half3 metal = _Color.rgb + .38*cuts;
            half3 pearl = half3(.62,.62,.62) - .3*cuts;
            half3 surfaceColor = lerp(metal, pearl, _WhiteFloor);
            half lineColor = lerp(.78, .12, _WhiteFloor);
            o.Albedo = lerp(surfaceColor, lineColor.xxx, paint);
            o.Smoothness = saturate(_Gloss - .09*polishWear(q, grain) - .45*cuts);
            o.Specular = half3(.065,.076,.091);

            float2 uv = IN.screenPos.xy / IN.screenPos.w;
            uv.x = 1-uv.x;
            // The mirror clears to transparent black, so filtered RGB already includes coverage.
            // A polished floor blurs the image more as it extends away from the boots.
            float gap = min(distance(p, _ReflectionFeet.xy), distance(p, _ReflectionFeet.zw));
            float blurMetres = lerp(.012, .056, smoothstep(.08, .95, gap));
            float2 texel = abs(_Reflection_TexelSize.xy);
            float worldPerTexel = max(.0001, length(ddx(p)) * _ScreenParams.x * texel.x);
            float lod = max(0, log2(blurMetres / worldPerTexel));
            float2 r = texel * exp2(lod) * .4;
            half4 reflected = .25 * (
                tex2Dlod(_Reflection, float4(uv + r, 0, lod)) +
                tex2Dlod(_Reflection, float4(uv - r, 0, lod)) +
                tex2Dlod(_Reflection, float4(uv + float2(r.x,-r.y), 0, lod)) +
                tex2Dlod(_Reflection, float4(uv - float2(r.x,-r.y), 0, lod)));
            half strength = lerp(.48, .62, _WhiteFloor) * saturate(1.2 - 1.2*length(uv-.5));
            o.Albedo *= 1 - strength * reflected.a;
            o.Emission = reflected.rgb * strength;
        }
        ENDCG
    }
    FallBack "Standard"
}
