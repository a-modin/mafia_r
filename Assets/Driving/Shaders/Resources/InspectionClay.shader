Shader "Hidden/Driving/Inspection Clay" {
 SubShader {
    Tags { "RenderType"="Opaque" }
    Pass {
        Name "MODEL"
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"
        struct Varying { float4 position:SV_POSITION; half3 normal:TEXCOORD0; };
        Varying vert(appdata_base v) {
            Varying o; o.position=UnityObjectToClipPos(v.vertex);
            o.normal=UnityObjectToWorldNormal(v.normal); return o;
        }
        fixed4 frag(Varying i):SV_Target {
            float shade=.27+.47*saturate(dot(normalize(i.normal),normalize(float3(-.4,.8,.3))));
            return fixed4(shade,shade,shade,1);
        }
        ENDCG
    }
 }
 SubShader { Tags { "RenderType"="TransparentCutout" } UsePass "Hidden/Driving/Inspection Clay/MODEL" }
 SubShader { Tags { "RenderType"="Transparent" } UsePass "Hidden/Driving/Inspection Clay/MODEL" }
 SubShader { Tags { "RenderType"="TreeOpaque" } UsePass "Hidden/Driving/Inspection Clay/MODEL" }
 SubShader { Tags { "RenderType"="TreeTransparentCutout" } UsePass "Hidden/Driving/Inspection Clay/MODEL" }
}
