Shader "Driving/Bus Bellows"
{
    Properties
    {
        _Color ("Rubber", Color) = (.2,.21,.23,1)
        _Glossiness ("Smoothness", Range(0,1)) = .25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        struct Input { fixed4 color : COLOR; };
        fixed4 _Color;
        half _Glossiness;
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            o.Albedo = _Color.rgb * IN.color.r;
            o.Smoothness = _Glossiness * IN.color.r;
            o.Occlusion = IN.color.r;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
