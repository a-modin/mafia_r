Shader "Driving/Shell Galvanized Steel"
{
    Properties
    {
        _MainTex ("Zinc sheets", 2D) = "white" {}
        _Wear ("Wear", Range(0,1)) = .25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #include "BenchFinish.cginc"
        sampler2D _MainTex;
        half _Wear;
        struct Input { float2 uv_MainTex; float3 sheet; float3 worldRefl; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            // FBX local Z is vertical and -Y points towards the handle.
            float3 p = benchMetres(v.vertex.xyz);
            o.sheet = float3(p.x, p.z, -p.y);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 p = IN.sheet;
            half3 source = tex2D(_MainTex, IN.uv_MainTex).rgb;
            half tone = dot(source, half3(.28,.61,.11));
            half grain = benchNoise(p*91);
            grain = lerp(grain,.5,smoothstep(.006,.025,length(fwidth(p))));
            half runs = benchNoise(p*float3(24,2.8,24));
            half flecks = benchNoise(p*13);
            half damp = 1-smoothstep(.015,.39,p.y);
            half seam = 1-smoothstep(.02,.105,abs(p.z+.51));
            half oxide = smoothstep(.055,.20,source.r-source.b);
            half damage = .34*runs + .42*flecks + .24*grain + .31*damp + .10*seam + .21*oxide;
            half rust = smoothstep(1.13-.53*_Wear,1.26-.53*_Wear,damage)*smoothstep(0,.24,_Wear);
            half3 steel = half3(.92,.97,1.04) * (tone*1.04 + .055 + .08*(grain-.5));
            steel = lerp(steel,source,.63*_Wear);
            half3 patina = lerp(half3(.21,.125,.076),half3(.66,.34,.15),.6*grain+.4*flecks);
            o.Albedo = lerp(steel,patina,rust);
            o.Metallic = lerp(.89-.32*_Wear,.075,rust);
            o.Smoothness = lerp(.76-.38*_Wear+.09*(grain-.5),.19,rust);
            // Road spray, dried mud and vertical runoff build up late in the wear range.
            half heavy = smoothstep(.36,1,_Wear);
            half patches = benchNoise(p*float3(3.1,2.4,3.1));
            half streak = benchNoise(p*float3(56,3,56));
            half grime = .42*patches + .26*runs + .17*flecks + .15*streak;
            half spray = 1-smoothstep(.04,1.18,p.y+.58*(.5-patches)+.24*(.5-grain));
            half dirt = heavy*smoothstep(.37,.75,grime+.41*spray+.13*seam+.1*oxide);
            half3 mud = lerp(half3(.055,.041,.031),half3(.29,.215,.144),.55*grain+.45*flecks);
            o.Albedo = lerp(o.Albedo,lerp(mud,patina,.46*rust),dirt);
            o.Metallic *= 1-.97*dirt;
            o.Smoothness = lerp(o.Smoothness,.11,dirt);
            // A broad sky reflection keeps corrugations legible in the probe-free viewer.
            half sky = smoothstep(-.35,.48,normalize(IN.worldRefl).y);
            o.Emission = steel * half3(.78,.89,1) * (.09+.28*sky) * o.Metallic
                       * saturate(2 * ShadeSH9(half4(0,1,0,1)));
        }
        ENDCG
    }
    FallBack "Standard"
}
