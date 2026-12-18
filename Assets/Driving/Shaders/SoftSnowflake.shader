Shader "Driving/Soft Snowflake"
{
    Properties {
        [HideInInspector] _FlakeFalloff ("Particle softness", Float) = 3.5
        [HideInInspector] _SnowAmbient ("Ambient snow light", Color) = (.52,.57,.64,1)
        [HideInInspector] _SnowOpacity ("Ambient and lit opacity", Vector) = (.25,.98,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            int _SnowLightCount;
            float4 _SnowLightPosition[16],_SnowLightColour[16],_SnowLightDirection[16];
            float4 _SnowAmbient, _SnowOpacity;
            float _FlakeFalloff;
            struct appdata { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float distance:TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert(appdata v) {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv;
                float3 wp=mul(unity_ObjectToWorld,v.vertex).xyz;
                float3 illumination=_SnowAmbient.rgb;
                for(int j=0;j<_SnowLightCount;j++) {
                    float3 delta=wp-_SnowLightPosition[j].xyz;
                    float distSq=dot(delta,delta);
                    float invRange=_SnowLightPosition[j].w;
                    if (distSq*invRange*invRange >= 1) continue;
                    float dist=max(sqrt(distSq),.01);
                    float atten=1-smoothstep(.40,1,dist*invRange);
                    float cone=_SnowLightDirection[j].w;
                    float3 lightColour=_SnowLightColour[j].rgb;
                    float luminance=dot(lightColour,float3(.2126,.7152,.0722));
                    if (cone < -1)
                    {
                        float down=-delta.y;
                        float radius=min(3.4,.35+.78*max(0,down));
                        float pool=smoothstep(0,.18,down)*(1-smoothstep(radius*.30,radius,length(delta.xz)));
                        illumination += lerp(lightColour,luminance.xxx,.22)*atten*pool*min(1.15,1.65/max(.01,luminance));
                    }
                    else
                    {
                        float innerCone = max(cone + .0001, _SnowLightColour[j].w);
                        float beam = smoothstep(cone, innerCone, dot(delta/dist, _SnowLightDirection[j].xyz));
                        illumination += lerp(lightColour,luminance.xxx,.32)*atten*beam*(1-smoothstep(.15,.5,delta.y))*2.8;
                    }
                }
                // Keep unlit flakes legible; local lamps add contrast above the night baseline.
                float visibility=lerp(_SnowOpacity.x,_SnowOpacity.y,saturate(dot(illumination-_SnowAmbient.rgb,float3(.2126,.7152,.0722))));
                o.color=float4(v.color.rgb*min(illumination,1.25),v.color.a*visibility);
                o.distance=length(UnityObjectToViewPos(v.vertex)); UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            fixed4 frag(v2f i):SV_Target {
                float2 p=i.uv*2-1;
                float r=dot(p,p);
                float alpha=exp(-r*_FlakeFalloff)*(1-smoothstep(.55,1,r))*i.color.a*smoothstep(.7,3,i.distance);
                fixed4 col=fixed4(i.color.rgb,alpha);
                UNITY_APPLY_FOG(i.fogCoord,col); return col;
            }
            ENDCG
        }
    }
}
