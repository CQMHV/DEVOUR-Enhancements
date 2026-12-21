// SPDX-License-Identifier: AGPL-3.0-only
Shader "Hidden/Devour.Enhancements/Tone"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D_float _MainTex;
            float _Shadows, _Highlights;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 color = tex2D(_MainTex, i.uv);
                // Scale RGB together, preserving hue and alpha. Keep the black point fixed.
                float peak = max(0, max(color.r, max(color.g, color.b)));
                float dark = saturate(1 - peak / 0.20);
                float boost = 3 * dark * dark / (1 + 40 * peak);
                // Smooth shoulder above 35% linear light. At full strength approach 0.85.
                float excess = max(0, peak - 0.35);
                float compressed = 0.35 + excess / (1 + 2 * _Highlights * excess);
                float scale = peak > 0.35 ? compressed / max(peak, 0.35) : 1 + _Shadows * boost;
                color.rgb *= scale;
                return color;
            }
            ENDCG
        }
    }
}
