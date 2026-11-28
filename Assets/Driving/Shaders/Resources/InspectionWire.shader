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
        float4 vert(float4 position : POSITION) : SV_POSITION { float4 clip = UnityObjectToClipPos(position);
            #if UNITY_REVERSED_Z
                clip.z += 0.00012 * clip.w;
            #else
                clip.z -= 0.00012 * clip.w;
            #endif
            return clip; }
        fixed4 frag() : SV_Target { return fixed4(.02,.48,.59,1); }
        ENDCG
    }
 }
 SubShader { Tags { "RenderType"="TransparentCutout" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="Transparent" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="TreeOpaque" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
 SubShader { Tags { "RenderType"="TreeTransparentCutout" } UsePass "Hidden/Driving/Inspection Wire/MODEL" }
}
