Shader "Driving/Coach hardware"
{
    Properties
    {
        [HideInInspector] _CoachSnow ("Coach snow", Range(0,1)) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        _Metallic ("Metallic", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        #include "CoachSnow.cginc"
        float4x4 _GrimePanelToCar;
        struct Input { fixed4 color : COLOR; float3 car; half up; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.color = v.color;
            o.car = mul(_GrimePanelToCar,v.vertex).xyz;
            o.up = v.normal.y;
        }
        fixed4 _Color;
        half _Metallic;
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // The FBX stores each part's finish on the face corners.
            o.Albedo = IN.color.rgb * _Color.rgb;
            o.Smoothness = IN.color.a;
            o.Metallic = _Metallic;
            if (_CoachSnow > 0)
                o.Metallic *= 1 - coachDeposit(IN.car, IN.up, o.Albedo, o.Smoothness);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
