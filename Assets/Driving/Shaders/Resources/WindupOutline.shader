Shader "Hidden/Driving/WindupOutline"
{
    SubShader
    {
        ZWrite Off
        ZTest LEqual
        CGINCLUDE
        #include "UnityCG.cginc"
        float2 _WindupOffset;
        float4 mask(float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
        float4 border(float4 vertex : POSITION) : SV_POSITION
        {
            float4 clipPos = UnityObjectToClipPos(vertex);
            clipPos.xy += _WindupOffset * (2.0 * 1.25 / _ScreenParams.xy) * clipPos.w;
            return clipPos;
        }
        fixed4 white() : SV_Target { return fixed4(1,1,1,1); }
        ENDCG
        Pass
        {
            ColorMask 0
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex mask
            #pragma fragment white
            ENDCG
        }
        Pass
        {
            Stencil { Ref 1 ReadMask 1 Comp NotEqual }
            CGPROGRAM
            #pragma vertex border
            #pragma fragment white
            ENDCG
        }
    }
}
