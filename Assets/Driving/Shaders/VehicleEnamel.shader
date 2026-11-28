Shader "Driving/Vehicle enamel"
{
    Properties {
        _Color ("Enamel colour", Color) = (.8,.8,.8,1)
        _Glossiness ("Clean smoothness", Range(0,1)) = .77
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows vertex:vert
        #pragma target 3.0
        fixed4 _Color;
        half _Glossiness;
        struct Input { float3 panel; float upward; };
        void vert(inout appdata_full v, out Input o) {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.panel=v.vertex.xyz * float3(length(unity_ObjectToWorld._m00_m10_m20),
                length(unity_ObjectToWorld._m01_m11_m21),length(unity_ObjectToWorld._m02_m12_m22));
            o.upward=UnityObjectToWorldNormal(v.normal).y;
        }
        float enamelGrain(float2 p) {
            float2 i=floor(p), u=frac(p); u=u*u*(3-2*u);
            // Hash the four cell corners without large trigonometric arguments.
            float2 cell=frac(i*float2(.1031,.1030));
            float4 x=frac(cell.x+float4(0,.1031,0,.1031));
            float4 y=frac(cell.y+float4(0,0,.1030,.1030));
            float4 h=frac((x*31.7+y*59.2)*(x+y+.57));
            return lerp(lerp(h.x,h.y,u.x),lerp(h.z,h.w,u.x),u.y);
        }
        void surf(Input IN,inout SurfaceOutputStandardSpecular o) {
            float2 p=IN.panel.xz+IN.panel.y*float2(.37,.81);
            float film=enamelGrain(p*2.8+11)*.7+enamelGrain(p*10)*.3;
            float salt=(1-smoothstep(.15,.9,IN.upward))*smoothstep(.34,.85,film);
            o.Albedo=lerp(_Color.rgb*.94,float3(.29,.27,.24),salt*.19);
            o.Smoothness=saturate(_Glossiness-.06*film-.24*salt);
            o.Specular=lerp(.044,.031,salt);
            o.Occlusion=1; o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
