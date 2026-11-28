Shader "Hidden/Driving/WinterFinish"
{
    Properties { _MainTex("Source",2D)="white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float Luma(float3 c) { return dot(c,float3(0.299,0.587,0.114)); }
            float4 frag(v2f_img i):SV_Target
            {
                float2 p=_MainTex_TexelSize.xy;
                float3 c=tex2D(_MainTex,i.uv).rgb;
                float3 n=tex2D(_MainTex,i.uv+float2(0,p.y)).rgb;
                float3 s=tex2D(_MainTex,i.uv-float2(0,p.y)).rgb;
                float3 e=tex2D(_MainTex,i.uv+float2(p.x,0)).rgb;
                float3 w=tex2D(_MainTex,i.uv-float2(p.x,0)).rgb;
                float lo=min(Luma(c),min(min(Luma(n),Luma(s)),min(Luma(e),Luma(w))));
                float hi=max(Luma(c),max(max(Luma(n),Luma(s)),max(Luma(e),Luma(w))));
                float edge=saturate((hi-lo-0.055)*3);
                float3 colour=lerp(c,(n+s+e+w)*0.25,edge*0.45);
                float3 glow=0;
                for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++)
                    glow+=max(0,tex2D(_MainTex,i.uv+float2(x,y)*p*4).rgb-1);
                colour+=glow*0.025;
                return float4(colour,1);
            }
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            float4 twilight(v2f_img i):SV_Target
            {
                float3 c = frag(i).rgb;
                float luma = Luma(c);
                float warmth = smoothstep(.035, .25, c.r - c.b);
                float shadows = (1 - smoothstep(.14, .80, luma)) * (1 - warmth);
                c = lerp(c, luma.xxx, .22 * (1 - warmth));
                c *= lerp(float3(1,1,1), float3(.89,.98,1.15), shadows);

                float2 depthUV = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) depthUV.y = 1 - depthUV.y;
                #endif
                float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, depthUV);
                float distance = LinearEyeDepth(rawDepth);
                #if defined(UNITY_REVERSED_Z)
                rawDepth = 1 - rawDepth;
                #endif
                if (unity_OrthoParams.w > .5)
                    distance = lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                float haze = .38 * smoothstep(14, 120, distance);
                // Keep the haze responsive to night lighting and local highlights.
                float3 mist = float3(.72,.84,1) * (.085 + .76*luma);
                c = lerp(c, mist, haze * (1 - .65*warmth));

                float3 halo = 0;
                for (int k=0; k<8; k++)
                {
                    float angle = k * .78539816;
                    float2 delta = float2(cos(angle),sin(angle))*abs(_MainTex_TexelSize.xy)*7;
                    float3 tap = tex2D(_MainTex, i.uv + delta).rgb;
                    halo += tap * smoothstep(.62,1.15,max(tap.r,max(tap.g,tap.b)));
                }
                return float4(c + halo*.012, 1);
            }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment twilight
            ENDCG
        }
    }
}
