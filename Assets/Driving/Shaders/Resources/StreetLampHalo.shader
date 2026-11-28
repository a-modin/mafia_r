Shader "Driving/Street Lamp Halo"
{
    Properties
    {
        _Radius ("Halo radius", Float) = 1
        _Brightness ("Halo brightness", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        Cull Off ZWrite Off ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Radius, _Brightness;
            struct Vertex { float4 centre : POSITION; float2 corner : TEXCOORD0; float4 colour : COLOR; float3 facing : TEXCOORD1; };
            struct Varyings { float4 pos : SV_POSITION; float2 corner : TEXCOORD0; float3 colour : COLOR; };

            Varyings vert(Vertex v)
            {
                Varyings o;
                float3 view = UnityObjectToViewPos(v.centre);
                view.xy += v.corner * _Radius;
                o.pos = mul(UNITY_MATRIX_P, float4(view,1));
                o.corner = v.corner;
                float3 world = mul(unity_ObjectToWorld, v.centre).xyz;
                float3 toEye = unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz : normalize(_WorldSpaceCameraPos - world);
                float visibility = dot(v.facing,v.facing) > .5 ? smoothstep(-.8,.2,dot(v.facing,toEye)) : 1;
                o.colour = v.colour.rgb * (_Brightness * visibility);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float r2 = dot(i.corner,i.corner);
                float glow = .57 * exp2(-55*r2) + .19 * exp2(-7*r2);
                return half4(i.colour * glow * (1-smoothstep(.65,1,r2)),0);
            }
            ENDCG
        }
    }
}
