Shader "Driving/Beacon Lens"
{
    Properties
    {
        _Color ("Lens", Color) = (0.05, 0.28, 0.85, 1)
        [PerRendererData] _Pulse ("Reflector", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert
        #pragma target 3.0
        half3 _Color;
        half _Pulse;

        struct Input { float3 lensPos; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.lensPos = v.vertex.xyz;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // Both lens meshes run from the centre housing towards the end cap.
            float3 p = IN.lensPos;
            float belt = exp2(-1500 * p.y * p.y);
            float ribs = .93 + .07 * cos(540 * p.x) * cos(540 * p.z);
            float focus = exp2(-135 * (p.x - .412) * (p.x - .412)) * belt;
            o.Albedo = _Color * ribs * (1 - .45 * belt);
            o.Smoothness = .78;
            o.Metallic = .12;
            o.Emission = _Color * (.065 + _Pulse * (1.2 + 4 * focus) * ribs)
                       + _Pulse * focus * focus * .93;
        }
        ENDCG
    }
    FallBack "Standard"
}
