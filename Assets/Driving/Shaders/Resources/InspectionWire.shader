Shader "Hidden/Driving/Inspection Wire" {
 SubShader {
    Tags { "RenderType"="Opaque" }
    Pass {
        Name "MODEL"
        ZWrite Off ZTest LEqual Cull Back Offset -1,-1
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"
        float4 vert(float4 position : POSITION) : SV_POSITION {
            float3 eye = UnityObjectToViewPos(position.xyz);
            float4 clip = mul(UNITY_MATRIX_P, float4(eye, 1));
            // Bias in metres so a wide camera range cannot expose the far side of a panel.
            eye.z = min(eye.z + .0003, -_ProjectionParams.y);
            float4 offset = mul(UNITY_MATRIX_P, float4(eye, 1));
            clip.z = offset.z * clip.w / offset.w;
            return clip;
        }
        fixed4 frag() : SV_Target { return fixed4(.02,.48,.59,1); }
        ENDCG
    }
 }
 SubShader { Tags { "RenderType"="TransparentCutout" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="Transparent" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="TreeOpaque" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="TreeTransparentCutout" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
}
