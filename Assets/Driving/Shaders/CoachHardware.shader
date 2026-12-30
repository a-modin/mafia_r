Shader "Driving/Coach hardware"
{
    Properties
    {
        [HideInInspector] _CoachSnow ("Coach snow", Range(0,1)) = 0
        [HideInInspector] _CabinGlow ("Ceiling lights", Color) = (0,0,0,0)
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
        struct Input { fixed4 color : COLOR; float3 car; half up; half diffuser; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.color = v.color;
            o.car = mul(_GrimePanelToCar,v.vertex).xyz;
            o.up = v.normal.y;
            // Frosted strips in the two ceiling rails (Tools/Ikarus/complete.py).
            // Vertex colours distinguish the lenses from their metal surrounds.
            o.diffuser = abs(abs(v.vertex.x) - .675) < .066 &&
                abs(v.vertex.y - 2.018) < .015 && v.color.r > .65 ? 1 : 0;
        }
        fixed4 _Color;
        half4 _CabinGlow;
        half _Metallic;
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // The FBX stores each part's finish on the face corners.
            o.Albedo = IN.color.rgb * _Color.rgb;
            // Soft bounce inside the coach between the ceiling fixtures.
            o.Emission = _CabinGlow.rgb * (IN.diffuser + .23h * o.Albedo);
            o.Smoothness = IN.color.a;
            o.Metallic = _Metallic;
            if (_CoachSnow > 0)
                o.Metallic *= 1 - coachDeposit(IN.car, IN.up, o.Albedo, o.Smoothness);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
