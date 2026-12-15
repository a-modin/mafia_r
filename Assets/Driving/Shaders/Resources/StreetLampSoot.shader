Shader "Driving/Street Lamp Soot"
{
    Properties
    {
        _MainTex ("Base", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = .2
        _Soot ("Soot", Range(0,1)) = 0
        _TowardFire ("Direction to fire", Vector) = (1,0,0,0)
        _Foot ("Post base", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color;
        half _Glossiness, _Soot;
        float3 _Foot, _TowardFire;
        struct Input { float2 uv_MainTex; float3 worldPos; float3 worldNormal; };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = IN.worldPos - _Foot;
            fixed3 baseColor = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            float grain = tex2D(_MainTex, float2(p.x + p.z, p.y) * .73).r;
            half facing = smoothstep(0, .55, dot(normalize(IN.worldNormal), _TowardFire));
            // The imported post is 6.8 m tall. Soften the edge below its midpoint.
            float fadeStart = 2.55 + .35 * (grain - .5) + .09 * sin(15*p.x - 12*p.z);
            half coverage = _Soot * facing * (1 - smoothstep(fadeStart, 3.4, p.y));
            o.Albedo = lerp(baseColor, baseColor * (.035 + .08 * grain), coverage);
            o.Smoothness = _Glossiness * (1 - coverage);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
