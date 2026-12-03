Shader "Driving/Vehicle Snow Dust"
{
    Properties { _Color ("Snow albedo", Color) = (.78,.79,.80,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert alpha:fade fullforwardshadows vertex:vert
        fixed4 _Color;
        struct Input { float2 grainUV; fixed4 color : COLOR; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.grainUV = v.texcoord.xy;
            o.color = v.color;
            // Keep the lighting of the airborne snow independent of the camera-facing quad.
            v.normal = normalize(mul(float3(0,1,0), (float3x3)unity_ObjectToWorld));
        }
        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 xy = IN.grainUV * 2 - 1;
            half density = saturate(1 - dot(xy,xy));
            o.Albedo = _Color.rgb * IN.color.rgb;
            o.Alpha = IN.color.a * density * density;
        }
        ENDCG
    }
}
