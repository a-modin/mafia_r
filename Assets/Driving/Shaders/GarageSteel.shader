Shader "Driving/Garage Steel"
{
    Properties
    {
        _MainTex ("Painted steel", 2D) = "white" {}
        _Paint ("Paint", Color) = (.57647,.29804,.24314,1)
        _Wear ("Wear", Range(0,1)) = .35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5
        #include "BenchFinish.cginc"
        sampler2D _MainTex;
        float4 _Paint;
        half _Wear;
        struct Input { float2 uv_MainTex; float3 steel; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.steel = float3(-v.vertex.x, -v.vertex.z, -v.vertex.y);
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = IN.steel;
            half3 src = tex2D(_MainTex, IN.uv_MainTex).rgb;
            half base = max(src.r, .01);
            half3 paint = _Paint.rgb * lerp(.55 + base*.78, base/.57647, smoothstep(0,.35,_Wear));
            half oldRust = smoothstep(.05,.2,src.g-src.b);
            half dark = 1 - smoothstep(.12,.34,base);
            half stain = benchNoise(p*3.8);
            half flakes = benchNoise(p*24);
            half grain = benchNoise(p*117);
            half runs = benchNoise(p*float3(43,3,43));
            half foot = 1-smoothstep(.02,.47,p.y);
            half threshold = .33*stain + .31*flakes + .17*grain + .19*runs + .30*foot + .17*dark + .24*oldRust;
            half rust = smoothstep(1.19-.65*_Wear,1.29-.65*_Wear,threshold)*smoothstep(0,.22,_Wear);
            half3 oxide = lerp(half3(.19,.084,.044),half3(.71,.34,.125),saturate(.65*grain+.62*flakes-.28));
            paint = lerp(paint,src,oldRust*smoothstep(.02,.32,_Wear));
            paint = lerp(paint,half3(.62,.59,.53),.38*_Wear*stain);
            o.Albedo = lerp(paint,oxide*(.68+.46*stain),rust);
            o.Metallic = .21*(1-rust);
            o.Smoothness = lerp(.42,.12,_Wear)*(1-.65*rust);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
