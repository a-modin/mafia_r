Shader "Hidden/Driving/LampShadowDepth" {
 Properties { _MainTex ("Depth", 2D) = "white" {} }
 SubShader {
  Pass {
   Cull Off ZTest Always ZWrite Off
   CGPROGRAM
   #pragma target 4.5
   #pragma vertex vert_img
   #pragma fragment frag
   #include "UnityCG.cginc"
   Texture2D<float> _MainTex;
   float frag(v2f_img i) : SV_Target { return _MainTex.Load(int3(i.pos.xy,0)); }
   ENDCG
  }
  Pass {
   Cull Off ZTest LEqual ZWrite On ColorMask 0
   CGPROGRAM
   #pragma target 4.5
   #pragma vertex vert
   #pragma fragment frag
   Texture2D<float> _LampDepth;
   #include "UnityCG.cginc"
   float4 vert(float4 p : POSITION) : SV_POSITION
   {
       #if UNITY_UV_STARTS_AT_TOP
       p.y = -p.y;
       #endif
       return float4(p.xy, 0, 1);
   }
   float frag(float4 p : SV_POSITION) : SV_Depth {return _LampDepth.Load(int3(p.xy,0));}
   ENDCG
  }
 }
}
