Shader "Driving/Hood smoke"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Vertex { float4 position : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Fragment { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1) };
            Fragment vert(Vertex v)
            {
                Fragment o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }
            float _DrivingSmokeReduction;
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
            float noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(i), hash(i+float2(1,0)), f.x),
                            lerp(hash(i+float2(0,1)), hash(i+1), f.x), f.y);
            }
            fixed4 frag(Fragment i) : SV_Target
            {
                float2 p = i.uv*2-1;
                float2 q = p*2.8 + float2(0, _Time.y*.22);
                float cloud = .6*noise2(q);
                cloud += .28 * (_DrivingSmokeReduction < 1.5 ? noise2(q*2.1) : .5);
                cloud += .12 * (_DrivingSmokeReduction < .5 ? noise2(q*4.4) : .5);
                if (_DrivingSmokeReduction < 0) cloud += .07 * (noise2(q*8.9) - .5);
                float density = saturate((1-length(p))*2.5 + cloud - 1);
                fixed4 col = i.color;
                col.rgb *= .75 + .5*cloud;
                col.a *= density*density*(.45 + .55*cloud);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
}
