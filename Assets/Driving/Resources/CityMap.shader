Shader "Driving/CityMap"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Route;
            float4 _View, _Axes, _Player, _Pin, _Ends;

            float2 projectPoint(float2 world)
            {
                float2 d = (world - _View.xy) / _View.z;
                return float2(dot(d,float2(_Axes.x,-_Axes.y)),dot(d,_Axes.yx));
            }

            // Dots distinguish the off-road approach from the drivable route.
            float approach(float2 p, float2 a, float2 b, float unit)
            {
                float2 delta = (b-a)*unit;
                float2 v = (p-a)*unit;
                float n = max(1,round(length(delta)/7));
                float t = saturate(dot(v,delta)/max(.001,dot(delta,delta)));
                return length(v - delta*(round(t*n)/n));
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float2 world = _View.xy + _View.z * float2(dot(p,_Axes.xy),dot(p,float2(-_Axes.y,_Axes.x)));
                float2 uv = world / (2 * _View.w) + .5;
                float3 colour = tex2D(_MainTex, uv).rgb;
                float unit = _Axes.z * .5 / _Axes.w;
                float aa = 1 / _Axes.w;
                float3 ink = float3(.035,.07,.095);
                float3 amber = float3(1,.75,.16);
                #ifndef UNITY_COLORSPACE_GAMMA
                    ink = GammaToLinearSpace(ink);
                    amber = GammaToLinearSpace(amber);
                #endif
                if (any(abs(world) > _View.w)) colour = ink;
                float2 grid = abs(frac(world / 100 + .5) - .5) * 100 * unit / _View.z;
                colour = lerp(colour,1,.065*saturate(1-min(grid.x,grid.y)/aa));

                float2 north = float2(-_Axes.y, _Axes.x);
                float northRadius = (unit - 16) / max(abs(north.x),abs(north.y));
                if (_Pin.z > 0)
                {
                    if (_Pin.w > 0 && all(abs(world) <= _View.w))
                    {
                        float metres = (1 - tex2D(_Route,uv).r) * 12.75;
                        float dots = min(approach(world,_Player.xy,_Ends.xy,unit/_View.z),
                                         approach(world,_Pin.xy,_Ends.zw,unit/_View.z));
                        colour = lerp(colour,ink,saturate((2.5-dots)/aa));
                        colour = lerp(colour,amber,saturate((1.8-dots)/aa));
                        float width = max(2.2, .85 * unit / _View.z);
                        float dRoute = metres >= 12.74 ? 100 : metres * unit / _View.z - width;
                        colour = lerp(colour,ink,saturate((1.3-dRoute)/aa + .5));
                        colour = lerp(colour,amber,saturate(.5-dRoute/aa));
                    }
                    float2 pin = projectPoint(_Pin.xy);
                    if (_Player.w < .5) pin /= max(1,max(abs(pin.x),abs(pin.y))/.87);
                    // Preserve the exact pin position when the destination lies due north.
                    if (length(pin*unit - north*northRadius) < 23)
                        northRadius = dot(pin*unit,north) - 24;
                    float d = length((p-pin)*unit);
                    colour = lerp(colour,ink,saturate((11-d)/aa));
                    colour = lerp(colour,amber,saturate((9-d)/aa));
                    colour = lerp(colour,ink,saturate((4-d)/aa));
                }
                if (_Player.w < .5)
                {
                    // Upright N in a dark disc at the north edge of the rotating map.
                    float2 n = p*unit - north*northRadius;
                    colour = lerp(colour,ink,saturate(.5+(10.5-length(n))/aa));
                    float stems = abs(abs(n.x)-3.6);
                    float diagonal = abs(n.x + .72*n.y)*.81;
                    float glyph = max(abs(n.y)-5.6,min(stems,diagonal)-1.05);
                    colour = lerp(colour,1,saturate(.5-glyph/aa));
                }
                float2 v = (p-projectPoint(_Player.xy))*unit;
                float2 dir = float2(sin(_Player.z),cos(_Player.z));
                float x = abs(dot(v,float2(dir.y,-dir.x))), y = dot(v,dir);
                float arrow = max((x + .42*y - 6)*.92, -y - 5 - .45*x);
                colour = lerp(colour,ink,saturate((2.5-arrow)/aa));
                colour = lerp(colour,1,saturate((.5-arrow)/aa));

                float2 q = (abs(p)-1)*unit + 14;
                float edge = length(max(q,0)) + min(max(q.x,q.y),0) - 14;
                colour = lerp(colour,ink,saturate((edge+4)/aa));
                colour = lerp(colour,.52,saturate((edge+1.6)/aa));
                return float4(colour,saturate(-edge/aa));
            }
            ENDCG
        }
    }
}
