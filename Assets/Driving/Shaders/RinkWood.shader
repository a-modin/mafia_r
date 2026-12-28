Shader "Driving/Weathered rink boards"
{
    Properties { _MainTex ("Painted boards", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _MainTex;
        struct Input { float2 uv_MainTex; float3 local; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.local = v.vertex.xyz;
        }
        float hash(float2 p)
        {
            float3 v=frac(p.xyx*float3(.1031,.1030,.0973));
            v+=dot(v,v.yzx+33.33);
            return frac((v.x+v.y)*v.z);
        }
        float grain(float2 p)
        {
            float2 i=floor(p), f=frac(p);
            f=f*f*(3-2*f);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                        lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
        }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float2 uv=i.uv_MainTex;
            float3 paint=tex2D(_MainTex,uv).rgb;
            float2 p=uv.y<.18 ? uv.yx : uv;
            float streak=grain(p*float2(203,17));
            float fibre=grain(p*float2(710,93));
            float dirt=grain(p*float2(30,8));
            float wet=1-smoothstep(.03,.46,i.local.y+.1*streak);
            float flakes=streak*.4+fibre*.26+dirt*.34+wet*.13;
            float3 wood=lerp(float3(.14,.099,.063),float3(.54,.42,.29),fibre*.65+streak*.35);
            float bare=max(step(.997,uv.x),smoothstep(.59,.65,flakes));
            o.Albedo=lerp(paint*(.63+.29*dirt+.14*streak),wood,bare)*(1-.42*wet);
            o.Smoothness=.08;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
