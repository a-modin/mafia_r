Shader "Driving/Workshop Facade"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Surface", 2D) = "white" {}
        _BumpMap ("Relief", 2D) = "bump" {}
        _BumpScale ("Relief strength", Float) = .3
        _Glossiness ("Smoothness", Range(0,1)) = .2
        _Wear ("Facade wear", Range(0,1)) = .5
        [HideInInspector] _WeatherOffset ("Seed", Vector) = (0,0,0,0)
        [HideInInspector] _PanelCourse ("Base and storey height", Vector) = (.91,2.75,0,0)
        [HideInInspector] _Surface ("Panel / seal / frame", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "../WorkshopWeather.cginc"
        sampler2D _MainTex, _BumpMap;
        float4 _MainTex_ST, _WeatherOffset, _PanelCourse;
        half4 _Color;
        half _Surface, _Wear, _Glossiness, _BumpScale;
        struct Input { float2 metres; float4 opening; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.metres = v.texcoord.xy;
            o.opening = v.texcoord2;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.metres * _MainTex_ST.xy + _MainTex_ST.zw;
            float2 p = IN.metres + _WeatherOffset.xy;
            float age = _Wear;
            float pixel = max(length(ddx(p)),length(ddy(p)));
            float grain = lerp(weatherNoise(p * 107),.5,smoothstep(.004,.016,pixel));
            float grit = lerp(weatherNoise(p * 34),.5,smoothstep(.012,.05,pixel));
            float patch = weatherNoise(p * 6.7);
            float coarse = weatherNoise(p * .68);
            float flecks = .42 * grit + .24 * grain + .34 * patch;
            half3 baseTone = tex2D(_MainTex, uv).rgb * _Color.rgb;
            half3 bump = UnpackNormal(tex2D(_BumpMap, uv));
            float relief = 0;
            float roughness = .4;
            if (_Surface > 1.5)
            {
                // Islands of flaking paint over grey primer and exposed timber.
                float weather = saturate(age * (.7 + .62 * coarse));
                float grainLine = weatherNoise(p * float2(165, 9));
                float damage = flecks + .16 * (grainLine - .5);
                float cutoff = .918 - .30 * weather;
                float primer = smoothstep(cutoff - .055, cutoff, damage);
                float wood = smoothstep(cutoff, cutoff + .04, damage);
                half3 paint = baseTone * lerp(1, half3(.88,.82,.69), weather * (.4 + patch));
                half3 raw = lerp(half3(.24,.18,.13),half3(.54,.44,.32),grainLine);
                baseTone = lerp(paint, lerp(half3(.57,.53,.45),raw,wood),primer * saturate(age*3));
                relief = -.0025 * primer * age;
                roughness = .18 + age * .48;
            }
            else if (_Surface > .5)
            {
                float repair = smoothstep(.44,.62,coarse * .6 + patch * .26 + grit * .14);
                float pits = smoothstep(.61,.74,flecks);
                baseTone *= lerp(.69,.46,age) + .21 * repair + .21 * (grit - .5) - .28 * pits;
                relief = .009 * flecks - .004 * pits;
                roughness = .86;
            }
            else
            {
                // Break up the tiled concrete while retaining fine mineral grain.
                baseTone = lerp(baseTone,half3(.81,.8,.77),.74) +
                    (grain-.5)*.11 + (grit-.5)*.048 + (patch-.5)*.035;
                // 48 mm ceramic squares with a 2 mm mortar joint. Fade the grid at distance.
                float grout = 0;
                if (_Surface < -.5)
                {
                    float2 cell = IN.metres * 20;
                    float2 edgeUV = abs(frac(cell) - .5);
                    float footprint = max(pixel * 20, .002);
                    float visible = 1 - smoothstep(.20, .90, footprint);
                    grout = visible * smoothstep(.48 - .5 * footprint, .48 + .5 * footprint, max(edgeUV.x, edgeUV.y));
                    float tile = (hashCell(floor(cell)) - .5) * visible;
                    baseTone = half3(.61,.49,.34) * (1 + tile*.16 + (patch-.5)*.11 + (grain-.5)*.055);
                    baseTone *= 1 - grout * .56;
                }
                float4 win = IN.opening;
                float hasOpening = step(.001, win.z);
                float2 d = float2(abs(win.x)-win.z, abs(win.y-win.w*.5)-win.w*.5);
                float reveal = lerp(1, length(max(d,0)), hasOpening);
                float course = frac((IN.metres.y - _PanelCourse.x) / _PanelCourse.y);
                float seam = min(course,1-course)*_PanelCourse.y;
                float edge = 1-smoothstep(0,.19,min(seam,reveal));
                float rain = weatherNoise(p*float2(12,.87) + .12 * patch);
                float runoff = hasOpening * sillRunoff(win,p,rain);
                float damp = weatherNoise(p*float2(.35,.68));
                float splash = 1-smoothstep(.88,2.2,IN.metres.y);
                float dirt = .22*coarse + .33*damp + .21*rain + .13*patch + .11*grit;
                float stains = smoothstep(.84-.43*age,1.04-.43*age,dirt+.19*edge+.20*splash+.28*runoff);
                float attack = .24*flecks + .19*coarse + .25*damp + .32*weatherNoise(p*2.7 + .25*patch)
                    + .15*edge + .08*runoff;
                float cutoff = .926 - .246*age;
                float blur = min(.065,pixel*1.6);
                float flake = smoothstep(cutoff-.022-blur,cutoff+.004+blur,attack);
                float stone = smoothstep(cutoff-.002-blur,cutoff+.043+blur,attack);
                float exposure = saturate(age*2);
                float stain = age*(.09+.13*dirt+.29*stains+.29*runoff+.13*splash);
                baseTone *= 1 - stain * half3(.9,.94,1);
                half3 aggregate = half3(.33,.31,.28) * (.63+.75*grain);
                half3 undercoat = half3(.57,.54,.49) * (.78+.34*grit);
                baseTone = lerp(baseTone,lerp(undercoat,aggregate,stone),flake*exposure);
                // Hairline fracture starts at a lintel corner and tapers into the wall.
                float t = win.y - win.w;
                float path = d.x - t*.43 - (patch-.5)*.064 - (grit-.5)*.016;
                float crack = (1-smoothstep(.001,.004+fwidth(path),abs(path))) *
                    saturate(.009/max(.001,fwidth(path))) * step(0,t) * (1-smoothstep(.06,.46,t)) *
                    smoothstep(.56,.75,hashCell(floor(float2(IN.metres.x-win.x, IN.metres.y-t)*3)
                        + sign(win.x)*14 + _WeatherOffset.xy) + age*.18) * age * hasOpening;
                baseTone *= 1-.73*crack;
                relief = -.002*grout - .006*flake*exposure - .004*stone*exposure - .003*crack;
                roughness = .10 + age*.12;
            }
            // Project the height gradient onto the material axes, independent of camera roll.
            float2 dx = ddx(p), dy = ddy(p);
            float det = dx.x*dy.y - dx.y*dy.x;
            float2 slope = (ddx(relief)*float2(dy.y,-dy.x) + ddy(relief)*float2(-dx.y,dx.x))
                * sign(det) / max(abs(det), .000004);
            o.Normal = normalize(half3(bump.xy * roughness * _BumpScale - clamp(slope,-.42,.42),max(.4,bump.z)));
            o.Albedo = max(baseTone,.015);
            o.Smoothness = lerp(_Glossiness,.045,age);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
