Shader "Driving/Weathered balcony cladding"
{
    Properties
    {
        _MainTex ("Paint grain", 2D) = "white" {}
        _Wear ("Wear", Range(0,1)) = 0.5
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Paint smoothness", Range(0,1)) = 0.22
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        half _Wear, _Glossiness;
        half4 _Color;
        struct Input { float2 uv_MainTex; };

        float hash(float2 p)
        {
            float3 h = frac(float3(p.xyx) * .1031);
            h += dot(h, h.yzx + 33.33);
            return frac((h.x + h.y) * h.z);
        }
        float noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f*f*(3-2*f);
            return lerp(lerp(hash(i), hash(i+float2(1,0)), f.x),
                        lerp(hash(i+float2(0,1)), hash(i+1), f.x), f.y);
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float id = floor(IN.uv_MainTex.x / 8);
            float2 p = float2(IN.uv_MainTex.x-id*8, IN.uv_MainTex.y);
            float2 samplePos = p + float2(fmod(id, 31), floor(id/31));
            float choice = hash(float2(id,2));
            // Faded sage, ochre, blue-grey, brick red and putty.
            float3 paint = choice < .22 ? float3(.26,.32,.25) :
                           choice < .4 ? float3(.39,.30,.17) :
                           choice < .6 ? float3(.27,.33,.36) :
                           choice < .75 ? float3(.32,.19,.155) : float3(.4,.38,.32);
            float stock = hash(float2(id,7));
            float phase = (stock > .8 ? p.y : p.x) * (stock > .8 ? 9 : 15);
            float relief = stock < .33 ? 0 : sin(phase*6.283) * .17;
            float sheet = floor(p.x / .7433);
            paint *= .92 + .16 * hash(float2(id,sheet));
            float seam = abs(frac(p.x/.7433+.5)-.5)*.7433;
            float rim = exp(-max(p.y-.02,0)*11) + .5*exp(-seam*41);
            float streak = noise(samplePos*float2(32,2.5));
            float coarse = noise(samplePos*8);
            float chips = noise(samplePos*60);
            float age = .52 + .34*hash(float2(id,9)) + .45*_Wear;
            float exposed = smoothstep(.92,1.06,(rim*.48+coarse*.35+chips*.27+streak*.25)*age);
            float3 oxide = lerp(float3(.09,.047,.027),float3(.29,.15,.071),chips);
            float grain = tex2D(_MainTex,samplePos*1.4).r;
            o.Albedo = lerp(paint*(.74+.27*grain+.22*coarse-.14*streak), oxide, exposed)*_Color.rgb;
            float dent = (streak-.5)*.16;
            o.Normal = normalize(float3((stock > .8 ? 0 : relief)+dent, stock > .8 ? relief : 0, 1));
            o.Metallic = .14*(1-exposed);
            o.Smoothness = _Glossiness*(1-.7*exposed);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
