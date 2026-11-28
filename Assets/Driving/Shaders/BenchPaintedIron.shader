Shader "Driving/Bench Painted Iron"
{
    Properties
    {
        _Color ("Paint tint", Color) = (1,1,1,1)
        _Wear ("Paint wear", Range(0,1)) = .32
        _Chips ("Chips and gouges", Range(0,1)) = .23
        _Rust ("Rust", Range(0,1)) = .40
        [HideInInspector] _VariantSeed ("Variant seed", Float) = 0
        [HideInInspector] _BoardOffset ("Part offset", Float) = 0
        [HideInInspector] _MeshCenter ("Mesh center", Vector) = (0,0,0,0)
        [HideInInspector] _MeshExtent ("Mesh extent", Vector) = (.06,.5,.4,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5
        #include "BenchFinish.cginc"

        fixed4 _Color;
        float _Wear, _Chips, _Rust, _VariantSeed, _BoardOffset;
        float3 _MeshCenter, _MeshExtent;

        struct Input
        {
            float3 objectPos;
            float3 objectNormal;
            float3 worldPos;
            INTERNAL_DATA
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.objectPos = v.vertex.xyz;
            o.objectNormal = v.normal;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = benchMetres(IN.objectPos - _MeshCenter);
            float3 offset = benchOffset(_VariantSeed + 31.47*_BoardOffset);
            float casting = benchNoise(p * 245 + offset);
            float mottling = benchNoise(p * 20 + offset);
            float grit = benchNoise(p * 87 + offset * 2);
            float cheek = abs(normalize(IN.objectNormal).x);
            float rim = smoothstep(.12,.93,cheek) * (1 - smoothstep(.96,1,cheek));
            float flake = .42*mottling + .32*grit + .26*casting;
            float worn = smoothstep(.97-.56*_Wear,1.04-.56*_Wear,
                flake + .40*rim) * smoothstep(0,.15,_Wear);
            float3 scratchPos = float3(p.x, p.y+p.z*.73, p.z-p.y*.73);
            float scratches = benchNoise(scratchPos * float3(112,16,420) + offset);
            float chip = smoothstep(.90-.46*_Chips, .96-.46*_Chips,
                .72*scratches+.28*grit+.22*rim) * smoothstep(0,.14,_Chips);
            float3 up = unity_ObjectToWorld._m10_m11_m12;
            float heightAboveFoot = dot(up, IN.objectPos - _MeshCenter) + dot(abs(up), _MeshExtent);
            float foot = 1 - smoothstep(.018,.14,heightAboveFoot);
            float oxidePattern = benchNoise(p*34 + offset*3);
            float rust = smoothstep(1.04-.70*_Rust, 1.19-.70*_Rust,
                .68*oxidePattern + .52*foot + .19*rim + .15*max(worn,chip)) * smoothstep(0,.18,_Rust);

            float3 paint = lerp(float3(.017,.016,.015), float3(.065,.057,.049),
                .48*grit+.32*mottling+.20*casting) * _Color.rgb;
            float3 steel = lerp(float3(.13,.118,.099), float3(.32,.30,.264), grit);
            float3 oxide = lerp(float3(.069,.026,.010), float3(.28,.101,.035), .63*grit+.37*casting);
            float exposed = max(worn, chip);
            o.Albedo = lerp(lerp(paint,steel,exposed), oxide, rust);
            o.Metallic = lerp(.09,.63,exposed) * (1-rust);
            o.Smoothness = lerp(lerp(.28,.52,exposed),.13,rust);
            float height = .00039*casting + .00047*grit + .00023*rust - .00033*chip;
            o.Normal = benchNormal(IN.worldPos, WorldNormalVector(IN,float3(1,0,0)),
                WorldNormalVector(IN,float3(0,1,0)), height);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
