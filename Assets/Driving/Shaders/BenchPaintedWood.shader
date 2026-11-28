Shader "Driving/Bench Painted Wood"
{
    Properties
    {
        _Color ("Paint tint", Color) = (1,1,1,1)
        _Wear ("Paint wear", Range(0,1)) = .32
        _Chips ("Chips", Range(0,1)) = .23
        [HideInInspector] _VariantSeed ("Variant seed", Float) = 0
        [HideInInspector] _HasFracture ("Has fracture geometry", Float) = 0
        [HideInInspector] _BoardOffset ("Board offset", Float) = 0
        [HideInInspector] _MeshCenter ("Mesh center", Vector) = (0,0,0,0)
        [HideInInspector] _MeshExtent ("Mesh extent", Vector) = (.82,.025,.016,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5
        #include "BenchFinish.cginc"

        fixed4 _Color;
        float _Wear, _Chips, _VariantSeed, _BoardOffset, _HasFracture;
        float3 _MeshCenter, _MeshExtent;

        struct Input
        {
            float3 objectPos;
            float fracture;
            float3 worldPos;
            INTERNAL_DATA
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // The imported slats lack these channels. Only generated fragments provide their data.
            bool hasFracture = _HasFracture > .5;
            o.objectPos = hasFracture ? v.texcoord2.xyz : v.vertex.xyz;
            o.fracture = hasFracture ? saturate(-v.texcoord1.x) : 0;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = benchMetres(IN.objectPos - _MeshCenter);
            float3 edgeDist = max(0, benchMetres(_MeshExtent) - abs(p));
            // On any face, the second-nearest bound is the distance to its edge.
            float edge = edgeDist.x + edgeDist.y + edgeDist.z -
                min(edgeDist.x,min(edgeDist.y,edgeDist.z)) - max(edgeDist.x,max(edgeDist.y,edgeDist.z));
            float3 offset = benchOffset(_VariantSeed + _BoardOffset * 47.71);
            float boardTone = benchHash(offset);
            float warp = benchNoise(p * float3(6,34,34) + offset);
            float coarse = benchNoise(p * float3(15,85,85) + offset);
            float pores = benchNoise(p * float3(105,490,490) + offset);

            // A knot bends the longitudinal grain on some boards. Its position
            // and strength differ per board.
            float knotX = lerp(-.67,.67,benchHash(offset + 23));
            float knotAcross = lerp(-.021,.021,benchHash(offset + 52));
            float2 knotPos = float2((p.x-knotX)*22, (p.y*.8+p.z*.6-knotAcross)*125);
            float knotRadius = length(knotPos);
            float knot = smoothstep(.48,.83,boardTone) * (1-smoothstep(.2,2.55,knotRadius));
            float bend = (warp-.5)*.007 + knot * .009 * sign(knotPos.y);
            float3 warped = p + float3(0,bend,bend*.72);
            float fibre = benchNoise(warped * float3(15,880,880) + offset);
            float grain = benchNoise(warped * float3(5,225,225) + offset);
            float rings = .5 + .5*sin(knotRadius*29 + coarse*3.4);
            float woodDetail = saturate(.48*grain + .37*fibre + .15*pores - knot*(.34+.27*rings));

            // Break up the wear along the grain so the rim never becomes one
            // continuous stripe. End chips reach farther into the sharp corners.
            float split = benchNoise(p * float3(32,165,165) + offset*2);
            float tear = .55*coarse + .29*split + .16*pores;
            float rimWidth = lerp(.002,.019,_Chips) * lerp(.35,1.45,split*coarse);
            float rim = 1-smoothstep(rimWidth*.20,rimWidth,edge);
            float endReach = lerp(.009,.138,_Chips) * lerp(.16,1.18,split);
            float end = 1-smoothstep(endReach*.18,endReach,edgeDist.x);
            float flakes = smoothstep(.96-.50*_Chips,.995-.50*_Chips,
                tear + .39*rim + .52*end + .18*rim*end) * smoothstep(0,.22,_Chips);

            float wearPattern = .58*coarse + .26*grain + .16*pores;
            float rub = smoothstep(.91-.61*_Wear,.99-.61*_Wear,
                wearPattern + .28*rim + .18*end + .14*knot) * smoothstep(0,.24,_Wear);
            float bare = max(max(rub,flakes), IN.fracture);
            float boardShade = lerp(.81,1.19,boardTone);
            float paintGrain = lerp(.69,1.21,woodDetail) * lerp(.83,1.11,warp);
            float3 paint = float3(.034,.073,.040) * paintGrain * boardShade * _Color.rgb;
            float3 timber = lerp(float3(.047,.027,.014),float3(.235,.150,.085),
                saturate(woodDetail*1.34 + flakes*.12 - end*.14));
            timber = lerp(timber, timber * 1.35, IN.fracture);
            float freshLip = saturate(flakes - rub) * rim * smoothstep(.42,.76,pores);
            o.Albedo = lerp(paint, timber, bare) + float3(.043,.023,.010)*freshLip;
            o.Smoothness = lerp(.15 + .10*pores,.07 + .08*woodDetail,bare);
            float height = (.00085 + bare*.00064)*grain + .00046*fibre +
                .00028*pores - .00061*flakes - .0010*knot*rings;
            o.Normal = benchNormal(IN.worldPos, WorldNormalVector(IN,float3(1,0,0)),
                WorldNormalVector(IN,float3(0,1,0)), height);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
