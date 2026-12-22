Shader "Driving/Kiosk Siding"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Paint ("Siding", Color) = (0,0,0,0)
        [HideInInspector] _WidthScale ("Width scale", Float) = 1
        [HideInInspector] _Press ("Press", Float) = 0
        [HideInInspector] _PressSign ("Press sign", 2D) = "white" {}
        _Wear ("Wear", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _Metallic ("Metallic", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        float _WidthScale, _Press;
        sampler2D _PressSign;
        half4 _Color, _Paint;
        half _Glossiness, _Metallic, _Wear;
        struct Input { float2 uv_MainTex; float3 worldPos; };

        float hash21(float2 p)
        {
            float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
            q += dot(q, q.yzx + 33.33);
            return frac((q.x + q.y) * q.z);
        }

        float grain(float2 p)
        {
            float2 i = floor(p);
            float2 f = smoothstep(0, 1, frac(p));
            return lerp(lerp(hash21(i), hash21(i + float2(1,0)), f.x),
                        lerp(hash21(i + float2(0,1)), hash21(i + 1), f.x), f.y);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // The sign runs vertically in the original 4096px atlas. Keep both lines
            // of lettering at their authored size and extend only the side stripes.
            float2 uv = IN.uv_MainTex;
            float2 pixel = float2(uv.x, 1 - uv.y) * 4096;
            float delta = pixel.y - 1902;
            if (pixel.x >= 1472 && pixel.x <= 1542 && abs(delta) < 300)
            {
                float edge = 190 / _WidthScale;
                float distanceFromCentre = abs(delta);
                float mapped = distanceFromCentre <= edge
                    ? distanceFromCentre * _WidthScale
                    : 190 + (distanceFromCentre - edge) * 110 / (300 - edge);
                uv.y -= sign(delta) * (mapped - distanceFromCentre) / 4096;
            }
            half3 base = tex2D(_MainTex, uv).rgb;
            // Only the faded teal enamel in the shared atlas. Keep rust, lettering and trim.
            half mask = smoothstep(0.002, 0.035, (base.g + base.b) * 0.5 - base.r);
            half shade = dot(base, half3(0.3, 0.59, 0.11)) / 0.41;
            o.Albedo = lerp(base, saturate(_Paint.rgb * shade), mask * _Paint.a) * _Color.rgb;
            // Streaks follow the vertical corrugation. Salt and splash damage collect near the ground.
            float3 pos = IN.worldPos; // Viewer places the kiosk at the origin.
            float2 wall = float2(pos.x + pos.z, pos.y);
            half splash = 1 - smoothstep(.1, .75, pos.y);
            half streak = grain(wall * float2(34, 4));
            half fleck = grain(wall * 125);
            half exposure = .45 * streak + .32 * grain(wall * 11) + .23 * fleck + .19 * splash;
            half edge = exposure + _Wear * .69 - 1.31;
            half chip = smoothstep(-.055, .0, edge) * mask;
            half rust = smoothstep(.0, .08, edge);
            half3 oxide = lerp(half3(.29,.26,.23), half3(.43,.19,.075), rust);
            o.Albedo = lerp(o.Albedo, shade * .55, mask * _Wear * .33);
            o.Albedo = lerp(o.Albedo, oxide * (.65 + .55 * fleck) * shade, chip);
            if (_Press > .5 && pixel.x >= 1472 && pixel.x <= 1542 && abs(delta) < 300)
            {
                float2 signUV = float2(.5 - ((1 - uv.y) * 4096 - 1902) / 600, (1542 - pixel.x) / 70);
                o.Albedo = tex2D(_PressSign, signUV).rgb * (1 - .25 * _Wear * fleck);
            }
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness * (1 - .8 * mask * _Wear);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
