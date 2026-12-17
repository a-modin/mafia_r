Shader "Hidden/Driving/VhsDropout"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Tape; // Normalized time, per-event seed and 50 Hz field index.

            float noise2(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float luma(float3 c) { return dot(c, float3(.299, .587, .114)); }

            float4 frag(v2f_img i) : SV_Target
            {
                float t = _Tape.x;
                float field = _Tape.z + _Tape.y;
                float2 uv = i.uv;
                float aspect = abs(_MainTex_TexelSize.x / _MainTex_TexelSize.y);
                float row = floor(uv.y * 480);
                float jitter = noise2(float2(row, field));
                float flutter = noise2(float2(17, field));
                // Three uneven passes with a partial recovery between them.
                float travel = t < .26 ? t * 5.9 :
                               t < .59 ? (t - .26) * 4.6 : (t - .59) * 4.1;
                float burst = 1 - smoothstep(.39, .60, abs(travel - .60));
                float peak = t < .26 ? .93 : (t < .59 ? .58 : 1);
                float envelope = smoothstep(0, .024, t) * (1 - smoothstep(.81, 1, t));
                float strength = envelope * lerp(.30, peak, burst);
                float lock = strength * (.75 + .25 * flutter);

                // A tracking tear sweeps across the raster, followed by a weaker echo.
                float head = 1.12 - travel + .055 * (flutter - .5);
                float d = uv.y - head;
                float band = 1 - smoothstep(.002, .095, abs(d));
                float echo = 1 - smoothstep(0, .03, abs(d - .19));
                float tracking = band + .48 * echo;
                float tear = tracking * (jitter * .054 + .025)
                           - .024 * exp2(-abs(d + .065) * 42);
                float sway = .0025 * sin(uv.y * 26 + field) + .003 * (jitter - .5);
                float slip = (flutter - .5) * .012 + .033 * exp2(-abs(travel - .42) * 13);
                uv.x += min(aspect, 1.25) * lock * (sway + tear);
                uv.y = frac(uv.y + lock * slip);

                // Lose colour lock before losing luminance. Chroma trails sharp edges.
                float3 c = tex2D(_MainTex, saturate(uv)).rgb;
                float3 trail = tex2D(_MainTex, saturate(uv - float2(.009 * aspect, 0))).rgb;
                float y = luma(c);
                float3 chroma = lerp(c - y, trail - luma(trail), .65);
                float loss = saturate(lock * (.82 + tracking));
                float3 signal = y + chroma * (1 - loss);
                signal *= .96 + .04 * cos(row * UNITY_PI);

                // Broken horizontal streaks of RF noise, with a few isolated white dropouts.
                float x = i.uv.x / aspect;
                float grains = noise2(float2(floor(x * 640), row + field * 481));
                float streak = noise2(float2(floor(x * 9 + jitter * 6), row + field * 481));
                float dropout = smoothstep(.982, 1, jitter) * smoothstep(.45, .9, streak);
                float snow = saturate(tracking * (jitter + .55 * streak) + dropout);
                signal = lerp(signal + (grains - .5) * .085, grains.xxx, snow);
                signal += dropout * .32;
                return float4(lerp(c, signal, strength), 1);
            }
            ENDCG
        }
    }
}
