Shader "Driving/Phone booth glass"
{
    Properties
    {
        _MainTex ("Smears / fingerprints / dust", 2D) = "black" {}
        _Flutes ("Vertical fluting", Range(0,1)) = 0
        _Dirt ("Grime", Range(0,2)) = 1
        [HideInInspector] _FractureMask ("Fracture mask", 2D) = "black" {}
        [HideInInspector] _FractureState ("Tempered damage", Vector) = (0,0,0,0)
        [HideInInspector] _FractureU ("Pane U", Vector) = (0,0,0,0)
        [HideInInspector] _FractureV ("Pane V", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard alpha:premul vertex:vert noforwardadd
        #pragma target 3.0
        #include "GlassShards.cginc"
        sampler2D _MainTex;
        float4 _FractureU, _FractureV, _FractureState;
        half _Flutes, _Dirt;
        struct Input
        {
            float2 uv_MainTex;
            float2 pane;
            float2 offset;
            float side : VFACE;
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.pane = float2(dot(_FractureU,v.vertex),dot(_FractureV,v.vertex));
            o.offset = v.texcoord1.xy;
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 uv = i.uv_MainTex;
            float2 st = uv + i.offset;
            half3 scan = tex2D(_MainTex,st).rgb;
            float2 border = min(uv,1-uv);
            half edge = exp2(-min(border.x,border.y)*44);
            half touch = tex2D(_MainTex,st*2.7).g * exp2(-5*border.y-4*border.x);
            half streaks = tex2D(_MainTex,st*float2(2.6,.32)).b;
            half soil = saturate(_Dirt*(.48*scan.r + .64*touch + .25*scan.b +
                                     (.24 + .38*streaks)*edge + .16*streaks*(1-uv.y)));
            float phase = uv.x * 46;
            float ripple = sin(6.2831853*phase) * _Flutes * (1-smoothstep(.18,.50,fwidth(phase)));
            o.Normal = normalize(half3(.16*ripple + .025*scan.r,0,i.side>0?1:-1));
            o.Albedo = lerp(half3(.23,.32,.32), half3(.61,.55,.44),soil);
            o.Smoothness = .971 - soil*.69 - .09*_Flutes;
            o.Metallic = .055;
            o.Alpha = .066 + .16*_Flutes + .50*soil + abs(ripple)*.055;
            UNITY_BRANCH if (_FractureState.x > 0)
            {
                float2 cell = (i.pane - _FractureState.zw)*_FractureState.y;
                float2 pieces = shards(cell,1.37);
                half seam = 1 - smoothstep(.015,.13,pieces.x);
                half detail = 1 - smoothstep(.35,1.3,max(length(ddx(cell)),length(ddy(cell))));
                half frost = .39 + .32*lerp(.5,pieces.y,detail) + .39*lerp(.21,seam,detail);
                frost += .35 * (1-smoothstep(.2,3,length(cell)));
                o.Albedo = half3(.79,.90,.91)*frost;
                o.Alpha = .92;
                o.Smoothness = .36;
            }
        }
        ENDCG
    }
}
