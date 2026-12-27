Shader "Driving/Bullet Mark"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Source blend", Float) = 5
        [HideInInspector] _FractureMask ("Torn film", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend [_SrcBlend] OneMinusSrcAlpha, SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Offset -1, -1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float _Kind, _Seed, _Grazing, _Stretch, _ProjectPanel, _WebScale;
            float4x4 _ToMark;
            float4 _FractureU, _FractureV;
            sampler2D _FractureMask;
            struct Varyings { float4 pos : SV_POSITION; float3 uv : TEXCOORD0; float depth : TEXCOORD1; float2 pane : TEXCOORD2; };

            Varyings vert(float4 vertex : POSITION, float4 uv : TEXCOORD0)
            {
                Varyings o;
                if (_ProjectPanel > .5)
                {
                    vertex = mul(_ToMark, vertex);
                    uv.xy = vertex.xy + .5;
                }
                o.pane = float2(dot(_FractureU, vertex), dot(_FractureV, vertex));
                o.pos = UnityObjectToClipPos(vertex);
                o.uv = uv.xyw;
                o.depth = _Kind == 4 ? uv.z : vertex.z;
                return o;
            }

            float hash(float n) { return frac(sin(n + _Seed) * 4375.13); }
            float noise(float2 p)
            {
                float2 f = frac(p);
                float n = dot(floor(p), float2(1, 73));
                f = f*f*(3-2*f);
                return lerp(lerp(hash(n),hash(n+1),f.x),lerp(hash(n+73),hash(n+74),f.x),f.y);
            }

            #include "../GlassShards.cginc"

            half4 glassImpact(float2 p)
            {
                // Only the outer fracture network uses the expanded footprint.
                // Keep the puncture, chipped lip and grain in their original units.
                float webRadius = length(p);
                p *= _WebScale;
                float pixel = max(length(ddx(p)),length(ddy(p)));
                float r = length(p);
                float fade = 1-smoothstep(.43,.92,webRadius);
                float fine = noise(p*89);
                float grit = noise(p*43+7);
                float clumps = noise(p*9);
                float2 cell = shards(p*26, _Seed);
                float seam = 1-smoothstep(.02,.115,cell.x);
                float jagged = .048*(noise(p*16)-.5) + .035*(cell.y-.5) + .025*(fine-.5);
                float opening = .082+.052*hash(23);
                float lip = length(p*float2(.94,1.08)) - opening + jagged;
                float aa = max(.004,pixel*.48);
                float core = 1-smoothstep(-aa,aa,lip);

                // Uneven lobes of crushed glass around a dark puncture.
                float angle = atan2(p.y,p.x+.00001)*.15915494+.5;
                float spoke = angle*17;
                float sector = floor(spoke);
                float reach = hash(sector+51);
                float fissure = frac(spoke) - .22 - .56*hash(sector+17)
                    + .24*(noise(float2(webRadius*19,sector))-.5);
                float ridge = saturate(1-abs(fissure)*3.3)*reach;
                float halo = lip * (.91+.36*hash(42)) - .18*(clumps-.5) - .24*ridge + .12*(grit-.5);
                float powder = 1-smoothstep(.015,.25,halo);
                float fringe = 1-smoothstep(.08,.51,halo - (r-webRadius));
                float chips = smoothstep(.44+.26*webRadius,.83,.5*cell.y+.3*fine+.2*grit);
                float frost = powder*(.28+.47*grit+.29*seam) + fringe*(chips+.36*seam);
                float flecks = smoothstep(.72,.93,fine)*smoothstep(.42,.78,grit)
                    * (1-smoothstep(.12,.67,halo));
                float rim = 1-smoothstep(.0,.053,abs(lip));
                float cracks = (1-smoothstep(.001,.006+aa,abs(fissure)*r))
                    * (1-smoothstep(.19+.45*reach,.36+.56*reach,webRadius)) * (.25+.6*grit);
                // Blend unresolved specks together so they don't flicker during zoom.
                float distant = smoothstep(.018,.075,pixel);
                float alpha = lerp(saturate(frost+flecks+cracks+rim), saturate(powder*.88+rim), distant);
                float3 glass = lerp(float3(.65,.73,.81),float3(1,.995,.98),saturate(.25+fine*.55+seam*.5+rim));
                float3 inside = float3(.048,.051,.069) + .055*grit*rim;
                return half4(lerp(glass,inside,core),max(core,alpha*fade));
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Kind == 4 && i.uv.z < -.5)
                {
                    half alpha = .94 * (1 - smoothstep(.45, 1, abs(i.uv.x)));
                    return half4(half3(.94, .055, .09) * alpha, alpha);
                }
                float2 p = i.uv.xy * 2 - 1;
                if (_ProjectPanel > .5) clip(float3(1-abs(p), .16-abs(i.depth)));
                if (_Kind == 1)
                {
                    clip(.75 - tex2D(_FractureMask, i.pane).g);
                    return glassImpact(p);
                }
                float r = length(p);
                float grain = noise(p*31);
                float rough = noise(p*7) - .5 + .32*(grain-.5);
                float d = r + .12*rough;
                float hole = 1-smoothstep(.22,.37,d);
                if (_Kind == 4)
                {
                    clip(.16 - abs(i.depth));
                    float stain = 1-smoothstep(.42,.71,r+.38*rough);
                    float speck = smoothstep(.77,.94,grain)*(1-smoothstep(.65,.94,r));
                    // DstColor * (filter * coverage) + DstColor * (1 - coverage).
                    // Never add light, even when several stains overlap.
                    half coverage = max(stain,speck) * .96;
                    half3 transmission = half3(.88 + .10*rough, .065, .105);
                    return half4(transmission * coverage, coverage);
                }
                float light = saturate(.5 + dot(p,float2(.48,.72)));
                if (_Kind == 2)
                {
                    // A shallow hit leaves a short oval with a slightly worn forward lip.
                    float g = _Grazing;
                    float x = p.x * (p.x < 0 ? lerp(1, _Stretch, .42) : 1);
                    float trail = smoothstep(0, .84, p.x) * g;
                    float y = p.y * (1 + .035*g + .20*trail) + rough*.055*g;
                    float radius = length(float2(x, y)) + rough*(.15 + .09*g) - .045*trail;
                    float rim = 1-smoothstep(.018,.15,abs(radius-.62));
                    float3 steel = float3(.39,.45,.5);
                    float shade = saturate(.5 + .48*x + .72*y);
                    float3 dent = steel*(.045 + shade*radius*.67 + grain*.045);
                    float scoring = noise(float2(p.x*4, p.y*64));
                    float scrape = saturate(.12*g + .36*trail + g*p.x*.25);
                    dent = lerp(dent, steel*(.23 + scoring*1.14), scrape);
                    float3 edge = steel*(1.9 - 1.7*shade + g*(scoring-.5));
                    float alpha = 1-smoothstep(.64,.89,radius);
                    return half4(lerp(dent, edge, rim), alpha*(1-smoothstep(.87,.99,p.x)));
                }
                return half4(lerp(.13.xxx,.01.xxx,hole),1-smoothstep(.35,.8,d+rough*.22));
            }
            ENDCG
        }
    }
}
