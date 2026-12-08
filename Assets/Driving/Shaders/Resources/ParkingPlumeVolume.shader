Shader "Driving/Parking Plume Volume"
{
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Front ZTest Always ZWrite Off
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler3D _Gas, _Noise;
            float _DrivingFireReduction, _DrivingSmokeReduction, _BlastReduction, _BlastSampling;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float3 _Extent, _SkyLight;
            float _Clock, _VehicleFire, _Visibility;
            struct Varyings { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.screen = ComputeScreenPos(o.pos);
                o.world = mul(unity_ObjectToWorld, vertex).xyz;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 viewForward = -UNITY_MATRIX_V[2].xyz;
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float3 origin = _WorldSpaceCameraPos;
                float depth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen));
                float sceneDistance;
                if (unity_OrthoParams.w > .5)
                {
                    ray = viewForward;
                    origin = i.world - ray*dot(i.world-_WorldSpaceCameraPos,ray);
                    #if defined(UNITY_REVERSED_Z)
                        depth = 1-depth;
                    #endif
                    sceneDistance = lerp(_ProjectionParams.y,_ProjectionParams.z,depth);
                }
                else sceneDistance = LinearEyeDepth(depth)/max(.001,dot(ray,viewForward));

                float3 o = mul(unity_WorldToObject,float4(origin,1)).xyz + .5;
                float3 d = mul((float3x3)unity_WorldToObject,ray);
                float3 inv = 1.0/(d+float3(1e-8,1e-8,1e-8));
                float3 a = -o*inv, b = (1-o)*inv;
                float3 nearT = min(a,b), farT = max(a,b);
                float enter = max(0,max(nearT.x,max(nearT.y,nearT.z)));
                float leave = min(sceneDistance,min(farT.x,min(farT.y,farT.z)));
                if (leave <= enter) discard;
                float stride = .046;
                float jitter = frac(52.9829189*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
                float trans = 1;
                float3 rgb = 0;
                [loop] for (float t=enter+stride*jitter; t<leave && trans>.009; t+=stride)
                {
                    float3 uv = o+d*t;
                    float3 g = tex3Dlod(_Gas,float4(uv,0)).xyz;
                    stride = g.x > .3 ? .017 * (1 + .55 * lerp(_DrivingFireReduction, _BlastReduction, _BlastSampling))
                                      : .046 * (1 + .5 * _DrivingSmokeReduction * saturate(g.y * 8));
                    if (g.x + g.y < .012) continue;
                    float3 p = uv*_Extent;
                    // Distort vertically stretched mixing layers as they rise. The thin hot
                    // surfaces between fuel-rich and cool pockets give flames their bright rims.
                    float3 adv = p - float3(.07,1.32,.04)*_Clock;
                    float3 roll = tex3Dlod(_Noise,float4(adv*float3(.095,.065,.095),0)).rgb-.5;
                    float3 folded = adv*float3(.194,.079,.194) + .15*roll;
                    float broad = tex3Dlod(_Noise,float4(folded,0)).r-.5;
                    float fine = tex3Dlod(_Noise,float4(folded*2.43 + .073*roll,0)).g-.5;
                    float filament = tex3Dlod(_Noise,float4(folded*4.71,0)).b-.5;
                    float mixture = broad + .35*fine + .085*filament;
                    float heat = g.x*(1 + 1.18*mixture);
                    float fade = saturate((1-uv.y)*9) * saturate(min(min(uv.x,1-uv.x),min(uv.z,1-uv.z))*10);
                    float hot = smoothstep(.39,1.02,heat);
                    float sheet = 1-smoothstep(.030,.178,abs(mixture - (.22-.19*saturate(g.z))));
                    float burn = hot*(.15+1.25*sheet)*fade;
                    float soot = max(0,g.y*(1+1.85*mixture)-.022)*fade*(1-.72*hot);
                    burn *= lerp(1, .5, _VehicleFire);
                    float absorption = soot*3.8 + burn*8.8;
                    float opacity = 1-exp(-absorption*stride);
                    float glow = smoothstep(.48,1.28,heat) * (.54+.46*sheet);
                    float3 fire = lerp(float3(1.18,.067,.002),float3(2.8,.61,.016),smoothstep(.04,.54,glow));
                    fire = lerp(fire,float3(3.6,1.98,.54),smoothstep(.52,1,glow));
                    fire = lerp(fire, float3(4.5, 3.3, 1.65), _VehicleFire * smoothstep(.62,.96,glow));
                    float3 smoke = float3(.009,.011,.014);
                    if (soot > .025)
                    {
                        // Sky light enters from above. Two short shadow samples give dense
                        // curls a shaded core and leave thin edges lit by the sky and burner.
                        float3 offset = float3(.12,.23,-.06)/_Extent;
                        float cover = tex3Dlod(_Gas,float4(uv+offset,0)).y
                                    + tex3Dlod(_Gas,float4(uv+offset*2.6,0)).y;
                        smoke += _SkyLight * (.12+.47*exp(-2.7*cover));
                        smoke += float3(.085,.031,.007)*saturate(g.x);
                    }
                    float3 colour = (smoke*soot*3.8 + fire*burn*8.8)/max(.0001,absorption);
                    rgb += trans*opacity*colour;
                    trans *= 1-opacity;
                }
                float alpha = 1-trans;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    rgb = LinearToGammaSpace(rgb/max(alpha,.0001))*alpha;
                #endif
                return float4(rgb,alpha) * _Visibility;
            }
            ENDCG
        }
    }
}
