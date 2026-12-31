Shader "Driving/Fluted headlight glass"
{
    Properties
    {
        [HideInInspector] _LensXY ("XY lens plane", Float) = 0
        [HideInInspector] _ReflectorSpacing ("Reflector spacing (m)", Float) = 0
        _Color ("Glass tint and opacity", Color) = (.69,.80,.91,.39)
        [HDR] _EmissionColor ("Light", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            CGPROGRAM
            float _LensXY, _ReflectorSpacing;
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            half4 _Color, _EmissionColor;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 lens : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 eye : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // Both E34 lamps use the imported X/Z plane and a 72 mm radius.
                o.lens = lerp(v.vertex.xz, v.vertex.xy, _LensXY) / .072;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.eye = WorldSpaceViewDir(v.vertex);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            // Fade each pitch separately before subpixel grooves begin to shimmer.
            float2 flute(float x)
            {
                float keep = 1 - smoothstep(.18,.58,fwidth(x));
                float a = x * 2 * UNITY_PI;
                return float2(sin(a), pow(saturate(.5+.5*cos(a)),8)) * keep;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.lens;
                if (_ReflectorSpacing > 0) p.x -= sign(p.x) * (_ReflectorSpacing / .144);
                float r = length(p);
                float y = abs(p.y + .025*p.x*p.x);
                float bands = smoothstep(.30,.32,y);
                float2 grooves = lerp(flute(9*p.x),flute(18*p.x),bands);
                float fade = 1 - smoothstep(.87,.97,r);
                float2 ruling = flute(17*y);
                float seam = 1 - smoothstep(.006,.021 + fwidth(y),abs(y-.31));
                float3 eye = normalize(i.eye);
                float3 across = normalize(UnityObjectToWorldDir(float3(1,0,0)));
                float3 up = normalize(UnityObjectToWorldDir(float3(0,0,1)));
                float3 n = normalize(i.normal + fade * (.145*grooves.x*across + .045*bands*ruling.x*up));
                float3 ray = reflect(-eye,n);
                half3 sky = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,ray,1.3),unity_SpecCube0_HDR);
                float fresnel = .075 + .86*pow(1-saturate(dot(eye,n)),4);
                float edge = smoothstep(.85,1,r);
                float rim = 1 - smoothstep(.008,.028+fwidth(r),abs(r-.913));
                float lines = fade*(.35*grooves.y + .08*bands*ruling.y + .15*seam);
                // Curved reflection across the crown, broken up by the moulded ribs.
                float horizon = .41 - .22*p.x*p.x + .26*dot(eye,up) - .32*p.x*dot(eye,across);
                float sheen = fade * (1-smoothstep(.02,.31,abs(p.y-horizon+.065*grooves.x)));
                float glint = pow(saturate(dot(ray,_WorldSpaceLightPos0.xyz)),96);
                float opacity = saturate(_Color.a + .7*lines + .28*edge + fresnel + .09*sheen + .045*bands);
                half3 ambient = max(.035,ShadeSH9(float4(n,1)));
                float relief = fade*(.06*grooves.x + .022*bands*ruling.x);
                half daylight = saturate(ambient.g * 2.4);
                half3 glass = _Color.rgb * (ambient*(.34+lines+.14*edge) + daylight*(.06 + .58*lines + relief));
                glass += half3(.80,.91,1) * daylight * (.19*sheen + .26*rim);
                glass += sky*(fresnel + .25*lines + .12*edge) + .65*glint*_LightColor0.rgb;
                // Premultiplied glass transmits the real bowl and projector. The
                // same renderer is removed on impact, taking the lit pattern with it.
                glass += _EmissionColor.rgb * (.28+.55*saturate(1-r*r)+.9*lines);
                half4 result = half4(glass,opacity);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,result,half4(unity_FogColor.rgb*opacity,opacity));
                return result;
            }
            ENDCG
        }
    }
}
