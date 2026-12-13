Shader "Driving/Slide Steel"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "SnowProfile"="slide" }
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Slide fullforwardshadows vertex:vert
        #include "UnityPBSLighting.cginc"
        #include "BenchFinish.cginc"

        half _ClearSunlight;
        struct Input { float3 bed; float3 worldNormal; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // The slide prefab scales its imported mesh by three.
            o.bed = v.vertex.xyz * 3;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.bed.xz - float2(.025, 0);
            float grain = benchNoise(float3(p * float2(118, 3), 5));
            grain = lerp(grain, .5, smoothstep(.005, .016, fwidth(p.x)));
            float streak = benchNoise(float3(p * float2(37, 2), 8));
            float wear = (1 - smoothstep(.155, .25, abs(p.x) + .024 * (streak - .5)))
                       * smoothstep(-.82, -.68, p.y) * smoothstep(.25, .64, IN.worldNormal.y);
            float3 steel = float3(.55, .59, .64) * (.68 + .32 * streak + .32 * grain);
            o.Albedo = lerp(float3(.115, .122, .128), steel, wear);
            o.Metallic = lerp(.22, .88, wear);
            o.Smoothness = lerp(.3, .65 + .18 * grain, wear);
        }

        half4 LightingSlide(SurfaceOutputStandard s, float3 viewDir, UnityGI gi)
        {
            // Keep the broad reflection below the narrow highlight on the bend.
            gi.light.color *= 1 - .37 * smoothstep(.42, .86, s.Metallic);
            return LightingStandard(s, viewDir, gi);
        }

        void LightingSlide_GI(SurfaceOutputStandard s, UnityGIInput data, inout UnityGI gi)
        {
            LightingStandard_GI(s, data, gi);
            #if defined(UNITY_PASS_FORWARDBASE)
            // Longitudinal scoring spreads the sun's reflection across the chute.
            // Use the shadowed main light so a shaded slide stays dark.
            float3 v = lerp(data.worldViewDir, UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w);
            float3 h = normalize(gi.light.dir + v);
            float3 localH = normalize(mul((float3x3)unity_WorldToObject, h));
            float2 p = mul(unity_WorldToObject, float4(data.worldPos, 1)).xz * 3;
            float x = p.x - .025;
            float along = p.y - (.96 - .85 * (localH.z - .45)) + .85 * x * x;
            float across = x + .14 * localH.x;
            float focus = exp2(-230 * along * along - 100 * across * across);
            float sheen = exp2(-20 * along * along - 32 * across * across);
            float facing = saturate(dot(s.Normal, gi.light.dir) * 2);
            float reflection = smoothstep(.35, .96, dot(s.Normal, h));
            float polish = smoothstep(.42, .86, s.Metallic);
            gi.indirect.specular += gi.light.color * (_ClearSunlight * facing * polish * reflection
                                      * (10 * focus + 1.3 * sheen));
            #endif
        }
        ENDCG
    }
    FallBack "Standard"
}
