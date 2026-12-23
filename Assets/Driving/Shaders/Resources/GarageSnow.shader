Shader "Driving/Garage Snow"
{
    Properties { _MainTex ("Drift slopes and height", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        sampler2D _MainTex;
        struct Input { float3 worldPos; };

        void vert(inout appdata_full v)
        {
            // World X/Z projection stays fixed across mesh changes.
            float3 n = UnityObjectToWorldNormal(v.normal);
            float3 axis = abs(n.x) < .98 ? float3(1,0,0) : float3(0,0,1);
            float3 tangent = normalize(axis - n * dot(n,axis));
            v.tangent = float4(mul((float3x3)unity_WorldToObject,tangent), -1);
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 p = i.worldPos.xz;
            half3 mound = tex2D(_MainTex, p * .28).rgb;
            half3 crust = tex2D(_MainTex, p * 1.13).rgb;
            half3 grain = tex2D(_MainTex, p * 7.7).rgb;
            half2 slope = (mound.xy - .5) * .78 + (crust.xy - .5) * .47 + (grain.xy - .5) * .35;
            o.Normal = normalize(half3(slope, 1));
            half shade = dot(half3(mound.z, crust.z, grain.z), half3(.28,.34,.38));
            o.Albedo = lerp(half3(.45,.51,.57), half3(.68,.73,.78), shade);
            o.Smoothness = lerp(.13,.32,grain.z);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
