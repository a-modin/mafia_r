Shader "Driving/SoftSmoke"
{
    Properties { _MainTex ("Smoke", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off Lighting Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 vertex:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.vertex=UnityObjectToClipPos(v.vertex); o.color=v.color; o.uv=v.uv; return o; }
            fixed4 frag(v2f i):SV_Target { float2 p=i.uv*2-1;
                float uneven=.07*sin(8*p.x+3*p.y)*cos(7*p.y-2*p.x);
                float density=1-smoothstep(.32+uneven,.88+uneven,length(p));
                fixed4 puff=i.color;
                puff.a*=density*(.8+.2*tex2D(_MainTex,i.uv).a);
                return puff; }
            ENDCG
        }
    }
}
