Shader "Driving/PO2 Concrete"
{
    Properties
    {
        _MainTex ("Weather masks (clouds, rain, grain)", 2D) = "gray" {}
        _BumpMap ("Concrete", 2D) = "bump" {}
        _Wear ("Wear", Range(0,1)) = .65
        _Glossiness ("Smoothness", Range(0,1)) = .09
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "WorkshopWeather.cginc"
        sampler2D _MainTex, _BumpMap;
        half _Glossiness, _Wear;

        struct Input
        {
            float4 panel;
            float2 sampleUV;
            float4 variation;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            // Hash the placement once per vertex. No per-frame state or material copies.
            float3 origin = unity_ObjectToWorld._m03_m13_m23;
            float2 key = floor(origin.xz*100+.5) + floor(origin.y*100+.5)*float2(.37,.73);
            float2 offset = float2(hashCell(key+7),hashCell(key+51));
            o.variation = float4(offset,hashCell(key+13),hashCell(key+81));
            float back = step(.5,v.texcoord.x);
            // The city sky and snow bounce have nearly equal brightness. Account
            // for the sky blocked by adjacent facets even outside direct sun.
            float slope = clamp(v.normal.y * 3.9, -1, 1);
            float recess = saturate((.025 - v.vertex.z) / .04);
            float relief = (1-back) * step(.95, v.normal.z) * step(.349, v.vertex.y) * step(v.vertex.z, .026);
            float cavity = (.13 - .13*slope + .12*recess) * relief;
            o.panel = float4(-v.vertex.x,v.vertex.y,back,1-cavity);
            o.sampleUV = float2(v.texcoord.x*2-back,v.texcoord.y)+offset+back*.37;
        }

        float rust(float2 p, float seed, float cloud, float grit, float rain)
        {
            float2 source = float2(2.15*frac(seed*7.31)-1.075, .58+1.54*frac(seed*3.93));
            float d = (source.y-p.y)/(.11+.33*frac(seed*17.4));
            float dx = abs((p.x-source.x)/(.009+.019*frac(seed*11.3))+.23*cloud+.12*rain);
            float head = saturate(1.4-dx*.78-abs(d)*5+.24*grit+.18*cloud);
            float streak = saturate(.95-dx*1.35+.32*rain+.21*grit)*saturate(d*20)*saturate(1.25-d*1.3);
            streak = max(head,streak);
            return streak+.21*exp2(-dx*dx*.24-abs(d)*5);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.panel.xy;
            float back = IN.panel.z;
            float4 v = IN.variation;
            float3 mask = (tex2D(_MainTex,IN.sampleUV).rgb-.5)*4.9;
            float cloud = mask.r, rain = mask.g, grit = mask.b;
            float edge = 1.25-abs(p.x);
            float seam = min(edge,2.25-p.y);
            float joint = min(abs(edge-.125),min(abs(p.y-.35),abs(p.y-.26)));
            float wear = exp2(-max(0,lerp(min(seam,min(joint,abs(p.y-2.15))),seam,back))*60);
            float dirt = saturate((.16+.24*v.z-p.y)*3+.24*cloud+.12*rain);
            float drip = saturate(.47+.48*rain+.15*cloud);
            float runoff = drip*(exp2(-abs(2.15-p.y)*9)+(1-back)*exp2(-abs(.26-p.y)*8));
            float age = _Wear/.65;
            float chips = saturate((.46*cloud+.26*grit+.78*wear+.7*dirt+.67*runoff-.87-.32*v.w+.52*(_Wear-.65))*7)*saturate(age);
            float tone = 6*cloud+11*grit-age*(5*rain+17*wear+52*runoff+56*dirt);
            float3 paint = float3(183,207,172)+tone+chips*float3(-26,-55,-58);
            paint += age*(dirt+runoff)*float3(10,1,-7);
            float3 colour = lerp(paint,95+.58*tone,back);
            float oxide = rust(p,v.x,cloud,grit,rain)*smoothstep(.06,.38,v.z)
                        + rust(p,v.y,cloud,grit,rain)*smoothstep(.48,.95,v.w);
            colour = lerp(colour,float3(126,61,32),saturate(oxide*age)*(1-.55*back));
            colour = saturate(colour/255);
            #ifndef UNITY_COLORSPACE_GAMMA
            colour = GammaToLinearSpace(colour);
            #endif
            o.Albedo = colour;
            o.Occlusion = IN.panel.w;
            o.Normal = UnpackNormal(tex2D(_BumpMap,IN.sampleUV));
            o.Smoothness = _Glossiness;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
