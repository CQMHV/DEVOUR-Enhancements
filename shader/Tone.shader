// SPDX-License-Identifier: AGPL-3.0-only
Shader "Hidden/Devour.Enhancements/Tone"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
            #include "UnityCG.cginc"
            sampler2D_float _MainTex;
            float4 _MainTex_TexelSize;
            float _Shadows, _Highlights, _Local, _Detail;

            float luma(float3 rgb)
            {
                return max(0, dot(rgb, float3(0.2126, 0.7152, 0.0722)));
            }

            float sampleLight(float2 uv)
            {
                float2 edge = abs(_MainTex_TexelSize.xy) * 0.5;
                return luma(tex2Dlod(_MainTex, float4(clamp(uv, edge, 1-edge), 0, 0)).rgb);
            }

            float4 taps(float2 uv, float2 a, float2 b)
            {
                return float4(sampleLight(uv+a), sampleLight(uv-a),
                              sampleLight(uv+b), sampleLight(uv-b));
            }

            // Reject light across hard silhouettes. A smooth cutoff avoids a jump
            // when the flashlight crosses a sample as the player turns.
            float surround(float4 samples, float y)
            {
                float4 delta = samples - y;
                float4 distance = abs(delta) / (samples + y + 0.006);
                float4 weight = 1 - smoothstep(0.12, 0.65, distance);
                return dot(delta, weight) * 0.25;
            }

            // Compress the strongest channel and preserve RGB ratios, including tinted lights.
            float3 shoulder(float3 rgb, float start, float strength)
            {
                float peak = max(rgb.r, max(rgb.g, rgb.b));
                float excess = max(0, peak - start);
                float mapped = start + excess / (1 + strength * excess);
                return rgb * (mapped / max(peak, start));
            }

            // Preserve the black point and taper smoothly into unchanged midtones.
            float lift(float y, float limit, float gain, float rolloff)
            {
                float t = saturate(y / limit);
                return 1 + gain * (1-t) * (1-t) / (1 + rolloff * gain * t);
            }

            // Protect near-black texture before grading can clip it.
            float4 prepareTone(v2f_img i) : SV_Target
            {
                float4 color = tex2D(_MainTex, i.uv);
                if (_Shadows > 0)
                    color.rgb *= lift(luma(color.rgb), 0.08, _Shadows, 1.5);
                if (_Highlights > 0)
                    color.rgb = shoulder(color.rgb, 0.35, 2.4 * _Highlights);
                return color;
            }

            // Graded scene, sampled in linear light, before the screen overlay.
            float4 finishTone(v2f_img i) : SV_Target
            {
                float4 color = tex2D(_MainTex, i.uv);
                float y = luma(color.rgb);
                float scale = 1;
                if (y > 0 && y < 0.24 && _Shadows > 0)
                {
                    float k = 1.55 * _Shadows * max(1, 0.5 + 0.5 * _Shadows);
                    scale = lift(y, 0.24, k, 1.1);
                }
                // Frame-local adaptation. No exposure history or bright/dark pumping.
                UNITY_BRANCH if (_Local > 0)
                {
                    float2 d = abs(_MainTex_TexelSize.xy) * max(3, abs(_MainTex_TexelSize.w) / 180);
                    float nearDelta = surround(taps(i.uv, float2(d.x,0), float2(0,d.y)), y);
                    float farDelta = surround(taps(i.uv, d*3, float2(-d.x,d.y)*3), y);
                    float around = (0.6*nearDelta + 0.4*farDelta) / (y + 0.02);
                    float light = y * scale;
                    float dark = 1 - smoothstep(0, 0.20, light);
                    float bright = smoothstep(0.38, 1.05, light);
                    // Reduce the gain on evenly lit shadows after shadow lift.
                    float baseGain = lerp(0.26, 0.12, saturate(_Shadows));
                    float stops = baseGain * dark - 0.18 * bright
                                + 0.24 * clamp(around, -0.4, 0.4);
                    scale *= exp2(_Local * stops);
                }
                UNITY_BRANCH if (_Detail > 0)
                {
                    float2 p = abs(_MainTex_TexelSize.xy);
                    float4 delta = taps(i.uv, float2(p.x,0), float2(0,p.y)) - y;
                    float4 diff = abs(delta);
                    float span = max(max(diff.x, diff.y), max(diff.z, diff.w));
                    float edgeMask = 1 - smoothstep(0.12, 0.42, span / (y + 0.016));
                    float contrast = -dot(delta, float4(0.25,0.25,0.25,0.25)) / (y + 0.016);
                    // Dampen low-amplitude dark grain, leave strong contours alone.
                    float noise = (1 - smoothstep(0.015, 0.065, y)) * (1 - smoothstep(0.001, 0.004, span));
                    float compressed = saturate(abs(scale - 1) + saturate(_Highlights) * smoothstep(0.35, 0.7, y));
                    float gain = lerp(0.22 + 0.14 * compressed, -0.45, noise);
                    scale *= 1 + _Detail * edgeMask * clamp(contrast * gain, -0.065, 0.065);
                }
                color.rgb *= scale;
                // Catch highlights raised by grading or sharpening before the overlay.
                if (_Highlights > 0)
                    color.rgb = shoulder(color.rgb, 0.60, 2.5 * _Highlights);
                return color;
            }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment prepareTone
            #pragma target 3.0
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment finishTone
            #pragma target 3.0
            ENDCG
        }
    }
}
