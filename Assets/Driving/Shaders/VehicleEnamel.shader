Shader "Driving/Vehicle enamel"
{
    Properties {
        [HideInInspector] _CoachFinish ("Coach projection", Float) = 0
        [HideInInspector] _CoachSnow ("Coach snow", Range(0,1)) = 0
        [HideInInspector] _RoadGrime ("Road grime", Range(0,1)) = 0
        [HideInInspector] _BodySoot ("Body soot", Range(0,1)) = 0
        _WetMudColor ("Wet road mud", Color) = (.285,.19,.132,1)
        _DryMudColor ("Dry road dust", Color) = (.465,.335,.24,1)
        _TopGrime ("Dust patches on upper panels", Range(0,1)) = 0
        [Toggle(_PANEL_OCCLUSION)] _VertexOcclusion ("Baked panel shadows", Float) = 0
        _Color ("Enamel colour", Color) = (.8,.8,.8,1)
        [Toggle(_SIDE_LIVERY)] _SideLivery ("Side livery", Float) = 0
        _LowerBody ("Belt height, flare width and height, sill width (m)", Vector) = (0,0,0,0)
        [NoScaleOffset] _SideMask ("Side mask (left below, right above)", 2D) = "black" {}
        [ToggleUI] _PaintAtlas ("Full colour UV livery", Float) = 0
        _SideSpan ("Side mask length (m)", Float) = 4
        [ToggleUI] _WrapStripe ("Straight stripe around trunk", Float) = 0
        _StripeColor ("Stripe colour", Color) = (.24,.41,.68,1)
        _Pearl ("Metallic paint", Range(0,1)) = 0
        _Glossiness ("Clean smoothness", Range(0,1)) = .77
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows vertex:vert
        #pragma target 3.0
        #pragma shader_feature_local _ _SIDE_LIVERY
        #pragma shader_feature_local _ _PANEL_OCCLUSION
        #ifdef _SIDE_LIVERY
        sampler2D _SideMask;
        fixed4 _StripeColor;
        float4 _LowerBody;
        half _WrapStripe, _IsTrunk, _SideSpan, _PaintAtlas;
        #endif
        #include "CoachSnow.cginc"
        half _CoachFinish;
        fixed4 _Color;
        half _Glossiness, _Pearl;
        float4x4 _GrimePanelToCar;
        half _RoadGrime, _BodySoot, _TopGrime;
        fixed4 _WetMudColor, _DryMudColor;
        struct Input { float3 car; float3 panel; float upward; float finishMask; };
        void vert(inout appdata_full v, out Input o) {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            // Share one interpolator with the trim mask on cars that bake shadow into alpha.
            #ifdef _PANEL_OCCLUSION
            o.finishMask = v.color.a;
            #else
            // Green marks the ribbed pillar trim. Blue marks sheltered cabin-side paint.
            o.finishMask=v.color.g-v.color.b;
            #endif
            o.car=mul(_GrimePanelToCar,v.vertex).xyz;
            o.panel=v.vertex.xyz * float3(length(unity_ObjectToWorld._m00_m10_m20),
                length(unity_ObjectToWorld._m01_m11_m21),length(unity_ObjectToWorld._m02_m12_m22));
            #ifdef _SIDE_LIVERY
            // Reuse two panel coordinates for a UV livery. ForwardBase has no free interpolators.
            if (_PaintAtlas > .5) o.panel.xz = v.texcoord.xy;
            #endif
            // Use the closed panel orientation so the pattern stays put when the hood opens.
            float3 carNormal = mul((float3x3)_GrimePanelToCar,v.normal);
            float norm2 = dot(carNormal,carNormal);
            o.upward = norm2 > 1e-6 ? carNormal.y * rsqrt(max(norm2,1e-6)) : UnityObjectToWorldNormal(v.normal).y;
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
            #ifdef _PANEL_OCCLUSION
            half finishMask = 0;
            o.Occlusion = lerp(IN.finishMask, 1, .2);
            #else
            half finishMask = IN.finishMask;
            o.Occlusion = 1;
            #endif
            float2 p=IN.panel.xz+IN.panel.y*float2(.37,.81);
            #ifdef _SIDE_LIVERY
            if (_PaintAtlas > .5) p = IN.car.xz + IN.car.y*float2(.37,.81);
            #endif
            if (_CoachFinish > .5) p = coachSurface(IN.car,IN.upward);
            float film=enamelGrain(p*2.8+11)*.7+enamelGrain(p*10)*.3;
            float salt=(1-smoothstep(.15,.9,IN.upward))*smoothstep(.34,.85,film);
            if (_CoachFinish > .5) salt *= 1-smoothstep(.4,1.15,IN.car.y);
            fixed3 enamel = _Color.rgb;
            #ifdef _SIDE_LIVERY
            // A factory two-tone scheme uses the same closed-panel coordinates as a livery.
            if (_LowerBody.x > 0) {
                float width = abs(IN.car.x);
                bool sill = width > _LowerBody.w && IN.car.y < _LowerBody.x;
                bool flare = width > _LowerBody.y && IN.car.y < _LowerBody.z;
                if (sill || flare) enamel = _StripeColor.rgb;
            } else {
                // Project both sides in closed-panel space, under the dust and soot.
                // Each half of the mask spans _SideSpan metres along the car and 0.5–1 m in height.
                float side = sign(IN.car.x);
                float2 uv = float2(.5 + side * IN.car.z / max(_SideSpan, .01), clamp(IN.car.y - .5, 0, .5) + .5 * step(0, side));
                // Extend the straight section of the shared lettering mask to both ends.
                if (_WrapStripe > .5) {
                    // Keep the lettering above the door crease and clear of the handle.
                    uv.x = clamp(uv.x - side * .027, .31, .69);
                    uv.y = clamp((IN.car.y - .831) * 1.28 + .3, 0, .5) + .5 * step(0, side);
                }
                half3 livery = tex2D(_SideMask, _PaintAtlas > .5 ? IN.panel.xz : uv).rgb;
                half mask = livery.r;
                bool rear = _WrapStripe > .5 && (_IsTrunk > .5 || (IN.car.z < -1.84 && IN.car.y > .81));
                if (rear) mask = 1;
                if ((abs(IN.car.x) > .72 || rear) && finishMask > -.5)
                    enamel = lerp(enamel, _StripeColor.rgb, mask);
                if (_PaintAtlas > .5) enamel = livery;
            }
            #endif
            o.Albedo=lerp(enamel*.94,float3(.29,.27,.24),salt*.19);
            o.Smoothness=saturate(_Glossiness-.06*film-.24*salt);
            o.Specular=lerp(.044,.031,salt);
            // Slightly tinted reflections and brighter highlights on metallic finishes.
            if (_Pearl > 0) {
                o.Albedo += _Pearl * .08 * (o.Albedo + .16);
                o.Specular += _Pearl * (.035 + _Color.rgb * .08);
            }
            // The FBX marks the complete insert, including its bevels, per polygon.
            if (finishMask > .5) {
                float ribs = smoothstep(.15,.55,frac((IN.panel.y-.955)*52));
                o.Albedo = lerp(float3(.023,.024,.026),float3(.075,.077,.079),ribs);
                o.Smoothness = .24;
            }
            if (_RoadGrime > 0 && finishMask > -.5) {
                float3 car = IN.car;
                // A thin dusty film dulls exposed paint even above the road spray.
                float2 surface = car.xz + car.y * float2(.37,.81);
                if (_CoachFinish > .5) surface = p;
                float dust = _RoadGrime * lerp(.09,.30,film);
                bool deck = IN.upward > .8;
                float rub = enamelGrain(surface * (deck ? float2(38,38) : float2(50,5)) + film);
                float scuff = smoothstep(.64,.91,rub) * smoothstep(.48,.75,film) * _RoadGrime;
                o.Albedo = lerp(o.Albedo,_DryMudColor.rgb,dust);
                o.Albedo = lerp(o.Albedo,float3(.42,.40,.38),.075 * scuff);
                o.Smoothness = lerp(o.Smoothness,.26,saturate(dust * 2.3 + .27 * scuff));
                float2 spray = float2(car.z + car.x * .79, car.y);
                // Side projection collapses into stripes on the hood. Sample the top in metres.
                if (deck) spray = car.xz;
                float wash = enamelGrain(spray * float2(3.5, 6.0));
                float streak = enamelGrain(spray * (deck ? float2(11,11) : float2(13.0, 4.0)) + wash * .75);
                float deposit = wash * .65 + streak * .35;
                // The 2107's handles span .81–.87 m. Use one level across all panels.
                float top = lerp(.49, .84, _RoadGrime) + (wash - .5) * .025;
                float fade = 1 - smoothstep(top - .20, top, car.y);
                // Break the upper wash into patches and isolated drops.
                float drops = enamelGrain(spray * (deck ? float2(95, 95) : float2(41, 54)) + streak * .8);
                float edgeHeight = smoothstep(top - .18, top + .025, car.y);
                float threshold = lerp(.26, .84, edgeHeight);
                float softness = max(.08, fwidth(drops) * .5);
                float spatter = smoothstep(threshold - softness, threshold + softness, drops);
                float edgeBand = smoothstep(top - .18, top - .11, car.y)
                               * (1 - smoothstep(top - .015, top + .025, car.y));
                fade = lerp(fade, spatter, edgeBand * .65);
                float coverage = fade * lerp(.77, 1.0, deposit) * _RoadGrime;
                if (deck) {
                    coverage *= .09 + .38 * smoothstep(.68, .92, drops);
                    // Settled dust sits above the wheel spray height. Keep broad
                    // patches visible from overhead, with finer specks up close.
                    float patches = smoothstep(.39, .75, .76 * deposit + .24 * rub);
                    float specks = smoothstep(.72 - softness, .72 + softness, drops);
                    float settled = _TopGrime * _RoadGrime * smoothstep(.8, .97, IN.upward)
                                  * (.48 * patches + .19 * specks);
                    coverage += (1 - coverage) * settled;
                }
                float3 mud = lerp(_WetMudColor.rgb, _DryMudColor.rgb, deposit);
                o.Albedo = lerp(o.Albedo,mud,coverage);
                o.Smoothness = lerp(o.Smoothness,.18,coverage);
                o.Specular = lerp(o.Specular,.03,coverage * _Pearl);
            }
            if (_CoachSnow > 0) {
                half amount = coachDeposit(IN.car, IN.upward, o.Albedo, o.Smoothness);
                o.Specular = lerp(o.Specular,.035,amount);
            }
            if (_BodySoot > 0) {
                float2 surface = IN.car.xz + IN.car.y * float2(.43,.72);
                if (_CoachFinish > .5) surface = p;
                float mottling = enamelGrain(surface*3.1)*.7 + enamelGrain(surface*17)*.3;
                // The soot front travels from the engine towards the boot in car space.
                float distanceFromEngine = saturate((2.1-IN.car.z)/4.2);
                float threshold = .61*distanceFromEngine + .17*mottling;
                float coverage = smoothstep(threshold,threshold+.21,_BodySoot);
                o.Albedo = lerp(o.Albedo, lerp(.022,.055,mottling), coverage);
                o.Specular = lerp(o.Specular,.014,coverage);
                o.Smoothness = lerp(o.Smoothness,.12,coverage);
            }
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
