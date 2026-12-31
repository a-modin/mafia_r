Shader "Driving/Vehicle Glass"
{
    Properties
    {
        [HideInInspector] _FractureMask ("Fractures and holes", 2D) = "black" {}
        [HideInInspector] _FractureState ("Damage", Vector) = (0,0,0,0)
        [HideInInspector] _FractureU ("Damage U", Vector) = (0,0,0,0)
        [HideInInspector] _FractureV ("Damage V", Vector) = (0,0,0,0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Face culling", Float) = 0
        _PowderRetention ("Fresh snow retention at centre", Range(0,1)) = 1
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
        [HideInInspector] _CoachSnow ("Coach snow", Range(0,1)) = 0
        [HideInInspector] _WindowTint ("Additional tint", Range(0,1)) = 0
        [HideInInspector] _WindowGrime ("Window grime", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull] ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GlassVertex
            #pragma fragment GlassFragment
            // Keep the material usable in projects without a package dependency.
            #include "UnityCG.cginc"
            #include "UnityPBSLighting.cginc"
            #include "VehicleGlass.cginc"
            float4 _MainLightPosition;
            half4 _MainLightColor;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 pane : TEXCOORD0;
                float4 maps : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 view : TEXCOORD3;
            };
            Varyings GlassVertex(appdata_full v)
            {
                Input data;
                vert(v, data);
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,v.vertex).xyz);
                o.pane = float4(data.pane, data.snowPane);
                o.maps = float4(data.contactUV, data.fracture);
                return o;
            }
            half4 GlassFragment(Varyings i, float facing : VFACE) : SV_Target
            {
                Input data;
                data.pane = i.pane.xy;
                data.snowPane = i.pane.zw;
                data.contactUV = i.maps.xy;
                data.fracture = i.maps.zw;
                data.facing = facing;
                SurfaceOutputStandard s = (SurfaceOutputStandard)0;
                surf(data, s);
                half3 n = normalize(i.normal) * s.Normal.z;
                half3 v = normalize(i.view);
                half3 light = max(0,ShadeSH9(half4(n,1))) + _MainLightColor.rgb * saturate(dot(n,_MainLightPosition.xyz));
                half fresnel = lerp(.04h,1.h,pow(1-saturate(dot(n,v)),5)) * s.Smoothness;
                half4 env = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,reflect(-v,n),6*(1-s.Smoothness));
                half reflectivity = lerp(fresnel,1,s.Metallic);
                half3 rgb = s.Albedo * light * s.Alpha * (1-reflectivity) + s.Emission;
                rgb += DecodeHDR(env,unity_SpecCube0_HDR) * reflectivity;
                return half4(rgb,lerp(s.Alpha,1,reflectivity));
            }
            ENDHLSL
        }
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard alpha:premul vertex:vert
        #pragma target 3.0
        #include "VehicleGlass.cginc"
        ENDCG
    }
}
