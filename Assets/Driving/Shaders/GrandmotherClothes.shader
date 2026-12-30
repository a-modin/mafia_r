Shader "Driving/GrandmotherClothes"
{
    Properties
    {
        _MainTex ("Original", 2D) = "white" {}
        _Coat ("Coat", Color) = (.32,.25,.21,1)
        _Scarf ("Scarf", Color) = (.46,.22,.21,1)
        _Weave ("Weave", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow dithercrossfade
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Coat, _Scarf;
        float _Weave;
        struct Input { float2 uv_MainTex; float3 rest; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.rest = v.texcoord2.xyz;
        }

        // Fade fine threads when the pattern is smaller than a screen pixel.
        float stripe(float x, float width)
        {
            float aa = max(fwidth(x), .001);
            return (1-smoothstep(width-aa*.5, width+aa*.5, abs(frac(x+.5)-.5))) * saturate(1-aa);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            half3 c = tex2D(_MainTex, i.uv_MainTex).rgb;
            float3 p = i.rest;
            float arm = smoothstep(.11,.18,abs(p.x));
            float2 cloth = float2(p.x + p.z*.65, p.y + p.z*.35);
            float2 grid = cloth * 22;
            float check = stripe(grid.x,.12)+stripe(grid.y,.12);
            float fine = stripe(grid.x+.28,.027)+stripe(grid.y+.28,.027);
            float twill = stripe((cloth.y + abs(frac(cloth.x*44)-.5)*.021)*93,.23);
            float weave = _Weave < 1.5 ? 1 :
                _Weave < 2.5 ? 1.02 - .095*check + .08*fine :
                _Weave < 3.5 ? .98 + .105*twill :
                1.01 - .10*stripe((cloth.x + cloth.y*.36)*88,.16);
            float light = dot(c,half3(.3,.55,.15));
            // The original wool is ochre, the scarf is burgundy and the skirt is plum.
            float wool = smoothstep(.006,.034,c.g-c.b);
            float body = smoothstep(.213,.231,p.y) * (1-smoothstep(.762,.813,p.y));
            float sleeve = 1-smoothstep(.348,.365,abs(p.x));
            float coat = body*sleeve*wool;
            float mitten = body*(1-sleeve);
            float scarf = smoothstep(.67,.75,p.y) * (1-arm) * smoothstep(.012,.085,c.r-c.g)
                * (1-smoothstep(.002,.032,c.g-c.b));
            float skirt = smoothstep(.16,.19,p.y)*(1-smoothstep(.217,.23,p.y))*(1-wool);
            half3 dyed = lerp(c, _Coat.rgb * (light/.267) * weave, coat);
            dyed = lerp(dyed, lerp(half3(.33,.27,.22), _Coat.rgb, .32) * light*3.1, mitten);
            float floral = smoothstep(.405,.58,light);
            half3 print = lerp(_Scarf.rgb * (light/.29), half3(.69,.53,.36), floral);
            dyed = lerp(dyed, print, scarf);
            dyed = lerp(dyed, lerp(c, light * half3(.88,.81,.82), .48), skirt);
            o.Albedo = _Weave > 0 ? dyed : c;
            o.Smoothness = .1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
