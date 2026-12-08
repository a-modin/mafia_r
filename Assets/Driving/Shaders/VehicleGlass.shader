Shader "Driving/Vehicle Glass"
{
    Properties
    {
        _Color ("Glass tint", Color) = (.35,.39,.39,.29)
        _Glossiness ("Smoothness", Range(0,1)) = .94
        _Metallic ("Metallic", Range(0,1)) = 0
        [HideInInspector] _GlassPowderU ("Powder horizontal projection", Vector) = (0,0,0,0)
        [HideInInspector] _GlassPowderV ("Powder vertical projection", Vector) = (0,0,0,0)
        [HideInInspector] _GlassPowderBounds ("Pane bounds in metres", Vector) = (-10,-10,10,10)
        [HideInInspector] _GlassPowderDiagonalBounds ("Pane diagonal bounds", Vector) = (-20,-20,20,20)
        [HideInInspector] _WiperContactMap ("Blade contact", 2D) = "white" {}
        [HideInInspector] _GlassWipeTimes ("Last contact per sweep angle", 2D) = "black" {}
        [HideInInspector] _GlassMelt ("Melted snow", Range(0,1)) = 0
        [HideInInspector] _WindowGrime ("Window grime", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard alpha:premul vertex:vert
        #pragma target 3.0
        fixed4 _Color;
        half _Glossiness, _Metallic, _WindowGrime, _GlassMelt;

        float _GlassSnowClock;
        float4 _WiperU, _WiperV, _GlassPowderU, _GlassPowderV;
        float4 _GlassPowderBounds, _GlassPowderDiagonalBounds;
        sampler2D _WiperContactMap, _GlassWipeTimes;
        struct Input { float2 pane; float2 snowPane; float2 contactUV; float facing : VFACE; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            // Anchor the dirt to the pane as the window slides or its door swings.
            o.contactUV = float2(dot(_WiperU,v.vertex), dot(_WiperV,v.vertex));
            float3 metres = v.vertex.xyz * float3(length(unity_ObjectToWorld._m00_m10_m20),
                length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
            o.snowPane = metres.xy + metres.z * float2(.71,-.68);
            if (any(_GlassPowderU.xyz))
                o.snowPane = float2(dot(_GlassPowderU, v.vertex), dot(_GlassPowderV, v.vertex));
            o.pane = v.vertex.xy + v.vertex.z * float2(.63,.84);
        }

        float hash(float2 cell)
        {
            float3 p = frac(cell.xyx * float3(.1031,.1030,.0973));
            p += dot(p,p.yzx + 33.33);
            return frac((p.x+p.y)*p.z);
        }
        float noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f*f*(3-2*f);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                        lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
        }
        float powderNoise(float2 p, float frequency, float pixelSize)
        {
            // Average unresolved crystals as the gameplay camera pulls away.
            return lerp(noise(p * frequency), .5, smoothstep(.35,1.25,pixelSize * frequency));
        }

        half settledPowder(Input IN)
        {
            if (_GlassSnowClock <= 0) return 0;
            float code = round(tex2D(_WiperContactMap, IN.contactUV).r * 255);
            float wipedAt = code < 254 ? tex2D(_GlassWipeTimes,float2((code+.5)/254,.5)).r : 0;
            float exposure = max(0, _GlassSnowClock - wipedAt);

            float2 p = IN.snowPane;
            float2 diagonal = float2(p.x+p.y,p.x-p.y);
            float2 gap = min(p-_GlassPowderBounds.xy, _GlassPowderBounds.zw-p);
            float2 bevel = .7071 * min(diagonal-_GlassPowderDiagonalBounds.xy, _GlassPowderDiagonalBounds.zw-diagonal);
            float toSeal = min(min(gap.x,gap.y),min(bevel.x,bevel.y));
            float aboveBase = p.y-_GlassPowderBounds.y;

            float pixelSize = max(length(ddx(p)),length(ddy(p)));
            float2 rotated = float2(.8*p.x-.6*p.y,.6*p.x+.8*p.y);
            float cloud = .63*noise(rotated*5.3+13) + .37*powderNoise(p+7,17,pixelSize);
            float clusters = powderNoise(rotated+2,64,pixelSize);
            float grit = powderNoise(p+3,209,pixelSize);
            float crystals = powderNoise(rotated+8,487,pixelSize);
            float edge = 1-smoothstep(.002,.022+.045*clusters,toSeal);
            float sill = 1-smoothstep(.006,.04+.045*cloud,aboveBase);
            float deposit = .36*cloud + .22*clusters + .29*grit + .13*crystals;
            // The windshield has a blade projection across the whole pane. Fresh powder
            // should be visible again during the two-second pause between strokes.
            float halfLife = any(_WiperU.xyz) ? .65 : 14;
            float mass = 1-exp2(-exposure / halfLife);
            // The first grains catch in patches. A translucent veil builds between them.
            float coverage = smoothstep(.69-.36*mass,.94-.27*mass,deposit+.12*edge+.09*sill);
            return saturate(mass * (.04 + .74*coverage + .12*edge + .09*sill)) / 3;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            o.Normal = half3(0, 0, IN.facing >= 0 ? 1 : -1);
            float2 p = IN.pane;
            half smudges = smoothstep(.32,.83,noise(p*7)*.65 + noise(p*21)*.35);
            float2 grain = float2(p.x + .31*p.y,p.y);
            half scratches = smoothstep(.76,.94,noise(grain*float2(14,330))) *
                             saturate(1-max(fwidth(grain.y)*330,0));
            half haze = _WindowGrime*(.032 + .11*smudges + .044*scratches);
            o.Albedo = lerp(_Color.rgb,half3(.53,.51,.47),haze*2);
            o.Metallic = _Metallic;
            o.Smoothness = saturate(_Glossiness-haze*1.65);
            half snow = settledPowder(IN) * (1 - _GlassMelt);
            half glassAlpha = lerp(_Color.a,1,haze) * (1-snow);
            o.Alpha = glassAlpha + snow;
            half3 powder = half3(.91,.95,1);
            o.Albedo = (o.Albedo * glassAlpha + powder * snow) / max(o.Alpha,.0001h);
            o.Emission = powder * (.055h * snow);
            o.Smoothness = lerp(o.Smoothness, .26, snow);
            o.Metallic *= 1-snow;

        }
        ENDCG
    }
}
