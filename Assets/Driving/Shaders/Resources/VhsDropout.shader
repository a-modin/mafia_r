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

            sampler2D _MainTex, _Still;
            float4 _MainTex_TexelSize;
            float4 _Tape; // Normalized time, per-event seed, 50 Hz field index, VhsDropout.Style.

            float noise2(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float luma(float3 c) { return dot(c, float3(.299, .587, .114)); }

            float3 defeat(float2 uv, float aspect, float row, float jitter, float field)
            {
                float t = _Tape.x;
                float2 p = uv - .5;
                float x = p.x / aspect;
                float grain = noise2(float2(floor(x * 680), row + field * 481));
                float streak = noise2(float2(floor(x * 8 + jitter * 5), row + field * 481));
                float scratch = smoothstep(.974, 1, jitter) * smoothstep(.35, .82, streak);
                float scan = .94 + .06 * cos(row * UNITY_PI);
                float edge = smoothstep(.035, .43, dot(p, p));
                float3 live = tex2D(_MainTex, uv).rgb;
                float3 signal;

                if (_Tape.w < .5)
                {
                    // A jammed tape holds one frame. Only the two fields and RF noise move.
                    float impact = exp2(-t * 21);
                    float split = aspect * (.0025 + .021 * impact + .009 * scratch);
                    float2 q = uv + float2((jitter - .5) * split, .00065 * cos(row * UNITY_PI + field));
                    float3 c = tex2D(_Still, saturate(q)).rgb;
                    float3 ghost = tex2D(_Still, saturate(q - float2(split * 2, 0))).rgb;
                    float y = luma(c);
                    float fringe = luma(ghost) - y;
                    float3 cold = float3(.80, .93, 1.07) * (y * 1.18 - .055);
                    signal = lerp(c, cold, smoothstep(0, .21, t));
                    signal += fringe * float3(.65, .12, .09) + .11 * impact;
                    signal = signal * scan * (1 - .73 * edge) + (grain - .5) * .09 + scratch * .5;
                    signal *= 1 - .40 * smoothstep(.4, .85, t);
                }
                else if (_Tape.w < 1.5)
                {
                    // Sync fails in stationary patches, then the picture gives way to snow.
                    float patch = noise2(float2(floor(row / 6), floor(field / 4)));
                    float loss = smoothstep(.08, .55, t + .12 * (patch - .5));
                    float2 q = uv + float2(aspect * loss * (.036 * (patch - .5) + .012 * (jitter - .5)), 0);
                    float y = luma(tex2D(_MainTex, saturate(q)).rgb);
                    float snow = grain * .60 + streak * .14 + jitter * .13;
                    signal = lerp(lerp(live, y.xxx, saturate(t * 6)), snow.xxx, loss);
                    signal = (signal * scan + scratch * .5) * (1 - .40 * edge);
                    signal *= lerp(1, .08, smoothstep(.56, .83, t));
                }
                else
                {
                    // CRT power-off: collapse vertically, then pinch the line into a dot.
                    float h = 1 - smoothstep(.25, .42, t);
                    float w = 1 - smoothstep(.45, .59, t);
                    float2 size = max(float2(w, h), .001);
                    float2 q = p / size + .5;
                    float mask = 1 - smoothstep(.48, .5, max(abs(q.x - .5), abs(q.y - .5)));
                    float y = luma(tex2D(_MainTex, saturate(q)).rgb);
                    signal = lerp(live, float3(.86, 1, .94) * y, smoothstep(0, .24, t));
                    signal = (signal * scan + (grain - .5) * .06 + scratch * .46) * mask * (1 - .52 * edge);
                    float2 d = float2(max(0, abs(p.x) - .5 * w) / aspect, p.y);
                    float beam = exp2(-abs(d.y) * 340 - d.x * 112) + .33 * exp2(-length(d) * 55);
                    signal += float3(.77, 1, .94) * beam * smoothstep(.32, .42, t) * (1 - smoothstep(.55, .72, t));
                }
                float mixAmount = smoothstep(0, .025, t) * (1 - smoothstep(.84, 1, t));
                return lerp(live, max(signal, 0), mixAmount);
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float t = _Tape.x;
                float field = _Tape.z + _Tape.y;
                float2 uv = i.uv;
                float aspect = abs(_MainTex_TexelSize.x / _MainTex_TexelSize.y);
                float row = floor(uv.y * 480);
                float jitter = noise2(float2(row, field));
                if (_Tape.w < 2.5) return float4(defeat(uv, aspect, row, jitter, field), 1);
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
