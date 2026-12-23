Shader "Driving/CrateWood"
{
    Properties
    {
        _MainTex ("Pine", 2D) = "white" {}
        _AgedTex ("Weathered pine", 2D) = "white" {}
        _Char ("Charring", Range(0,1)) = 0
        _Wear ("Wear", Range(0,1)) = 0
        [PerRendererData] _Center ("Piece center", Vector) = (0,0,0,0)
        [PerRendererData] _Rail ("Half length, strip, direction, split", Vector) = (0,0,0,0)
        [PerRendererData] _Combined ("Combined boards", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "DisableBatching"="True" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        sampler2D _MainTex, _AgedTex;
        float _Wear, _Combined, _Char;
        float4 _Center, _Rail;
        struct Input { float2 uv_MainTex; float4 piece; float4 center; float4 rail; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            if (_Combined > .5)
            {
                // The distant mesh stores the original board parameters per vertex.
                o.center = v.texcoord1;
                o.rail = v.texcoord2;
                float3 d = v.vertex.xyz - o.center.xyz;
                o.piece.xyz = float3(d.x, -d.z, d.y);
                float3 normal = abs(v.normal);
                o.piece.w = (o.rail.x == 0 && o.center.y > .1) ? normal.y :
                            (o.rail.x > 0 && o.rail.x < .25) ? normal.z : normal.x;
                return;
            }
            o.center = _Center;
            o.rail = _Rail;
            // FBX coordinates in metres, relative to each piece's centre.
            o.piece.xyz = v.vertex.xyz * float3(100, 100, _Center.w);
            // End faces have zero width in the original lengthwise UV projection.
            // Use the two axes perpendicular to the grain, including on broken ends.
            float3 n = abs(v.normal);
            o.piece.w = (_Rail.x == 0 && _Center.y > .1) ? n.z :
                        (_Rail.x > 0 && _Rail.x < .25) ? n.y : n.x;
            if (_Rail.x > 0 && _Wear > .35)
            {
                // Displace matching loops on the front and back together to keep solid edges.
                float x = _Rail.x > .25 ? o.piece.x : o.piece.y;
                float y = o.piece.z;
                float loss = smoothstep(.35,1,_Wear);
                float tip = smoothstep(_Rail.x-.023,_Rail.x-.003,abs(x));
                float fibres = tex2Dlod(_AgedTex, float4(.5 + x, y * 4 + _Rail.y, 0, 1)).g;
                float fray = frac(_Rail.y * 8.7 + .31 * sign(x));
                float cut = tip * loss * (.0003 + (.003 + .012 * fray * fray) * saturate((.54-fibres)*3.2));
                if (_Rail.x > .25) v.vertex.x -= sign(x)*cut*.01;
                else v.vertex.y -= sign(x)*cut*.01;
                float nick = frac(52.982 * frac(dot(float2(round(x*200), _Rail.y+sign(y)),float2(.06711, .897))));
                v.vertex.z -= sign(y) * smoothstep(.018,.025,abs(y)) * loss * (.0002 + .0028*pow(nick,6))*.01;
                o.piece.z = v.vertex.z * 100;
            }
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            float3 pine = tex2D(_MainTex, uv + float2(0, IN.rail.y * .32)).rgb;
            float3 p = IN.piece.xyz;
            float h = IN.center.y + p.z;
            float2 agedUV = uv;
            float endShade = 0, rust = 0, exposed = 0;
            float rot = smoothstep(.40, 1, _Wear);

            if (IN.rail.x > 0)
            {
                bool longFace = IN.rail.x > .25;
                float x = longFace ? p.x : -p.y;
                float depth = longFace ? p.y : p.x;
                float y = p.z;
                float end = IN.rail.x - abs(x);
                float edge = .0285 - abs(y);
                float2 along = float2(x * IN.rail.z, y);
                agedUV = float2(.5, IN.rail.y) + along * 1.6;
                // Unfold the narrow edges so the grain continues over the bevel.
                agedUV.y += depth * 1.6 * (1 - smoothstep(0,.003,edge));
                agedUV.x += depth * 1.6 * (1 - smoothstep(0,.003,end));

                // Project through the slat so splinters line up on the inside and outside.
                float2 grainUV = float2(.5,IN.rail.y) + along * float2(2, 4);
                float grain = tex2D(_AgedTex,grainUV).g;
                float fibres = tex2D(_AgedTex,grainUV * float2(1.7,2.1)).g;
                float ragged = saturate(1.05 - grain - .65 * fibres);
                float loss = rot * rot;
                // The second front board has a larger split just inside the right post.
                float2 split = (float2(x,y) - float2(.216*sign(IN.rail.w),.006)) / float2(.022,.010);
                float hole = length(split) - loss * abs(IN.rail.w) * (.36 + 2.0 * ragged);
                clip(hole + .001);
                exposed = (1 - smoothstep(0,.002,min(edge,end))) * loss;
                exposed += (1 - smoothstep(0,.24,hole)) * abs(IN.rail.w) * loss;
                endShade = (1 - smoothstep(0,.046,end)) * (.65 + ragged);
                endShade += (1 - smoothstep(0,.4,hole)) * abs(IN.rail.w) * loss;
                if (depth * (longFace ? IN.center.z : -IN.center.x) > 0)
                    endShade += .44;
                if (longFace && depth * IN.center.z < 0)
                {
                    float dx = abs(x) - .275;
                    float head = 1 - smoothstep(.003,.008,length(float2(dx,y)));
                    float streak = (1 - smoothstep(0,.004,abs(dx + .002*(grain-.4)))) * saturate(1 + y/.029) * step(y,0);
                    rust = saturate(head + streak * .72) * rot;
                }
            }

            float3 aged = tex2D(_AgedTex,agedUV).rgb;
            float cap = smoothstep(.44,.94,IN.piece.w);
            float2 crossUV = (IN.rail.x == 0 && IN.center.y > .1) ? p.xy :
                             (IN.rail.x > 0 && IN.rail.x < .25) ? p.xz : p.yz;
            float2 offset = float2(.51,.43) + IN.center.xz + IN.center.y * float2(.35,-.67);
            float2 detailUV = offset + crossUV * 3.2;
            float3 endPine = tex2D(_MainTex,detailUV).rgb;
            float3 endAged = tex2D(_AgedTex,detailUV).rgb;
            float radius = length(crossUV + .036 * offset);
            float phase = radius * 1850 + endAged.g * 6;
            float rings = .95 - .18 * smoothstep(.45,1,cos(phase)) / (1 + fwidth(phase));
            pine = lerp(pine, endPine * rings, cap);
            aged = lerp(aged, endAged * rings, cap);
            float grainValue = aged.g;
            float damp = 1 - smoothstep(.042,.126,h + (grainValue-.4)*.09);
            float wet = saturate(damp + .72 * endShade);
            float fade = smoothstep(0,1,_Wear + _Wear*(1-_Wear)*(.45 - grainValue + .6*wet));
            float3 col = lerp(pine, max(.02,aged * 1.09 - .133), fade);
            col *= 1 - wet * rot * .65;
            if (IN.rail.x == 0) col *= 1 - .34 * fade;
            float moss = smoothstep(.41,.60,tex2D(_AgedTex,lerp(agedUV,detailUV,cap) * float2(1.5,2.7)).g);
            col = lerp(col, float3(.21,.195,.078), moss * damp * rot * .55);
            col = lerp(col, float3(.24,.105,.043), rust * .8);
            col *= lerp(1, float3(1.42,1.23,1.05), exposed);
            o.Albedo = col * lerp(float3(1,1,1), float3(.085,.065,.055), saturate(_Char * (1.3 - .5 * grainValue)));
            o.Occlusion = 1 - rot * (.35 + wet * .5);
            o.Smoothness = lerp(.13,.035,fade);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
