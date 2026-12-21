// SPDX-License-Identifier: AGPL-3.0-only
Shader "Hidden/DevourEnhancements/WorldRoute"
{
    Properties
    {
        _Tint ("Route tint", Color) = (1, .19, .19, .7)
        _Viewer ("Player and range", Vector) = (0, 0, 0, 20)
        _Width ("Width in metres", Float) = .08
        _Pitch ("Arrow spacing in metres", Float) = 0
        _Style ("Chase, wander or search", Float) = 0
        _Travel ("Distance since mesh update", Float) = 0
        _Length ("Path length", Float) = 0
        _Pulse ("Pursuit pulse", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Visibility", Float) = 4
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZTest [_ZTest]
            ZWrite Off
            Cull Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Tint, _Viewer;
            float _Width, _Pitch, _Style, _Travel, _Length, _Pulse;

            struct v2f
            {
                float4 clipPos : SV_POSITION;
                float2 metres : TEXCOORD0;
                float3 world : TEXCOORD1;
            };

            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f output;
                output.clipPos = UnityObjectToClipPos(vertex);
                output.metres = uv;
                output.world = mul(unity_ObjectToWorld, vertex).xyz;
                return output;
            }

            float coverage(float d)
            {
                return saturate(.5 - d / max(fwidth(d), .0005));
            }

            float4 frag(v2f i) : SV_Target
            {
                float lateral = abs(i.metres.x);
                float distanceAlong = i.metres.y - _Travel;
                float range = _Viewer.w - length(i.world - _Viewer.xyz);
                clip(min(range, min(distanceAlong, _Length - i.metres.y)));

                float stroke = lateral - _Width * (.5 + .12 * _Pulse);
                bool wander = _Style > .5 && _Style < 1.5;
                if (wander)
                {
                    float dash = abs(frac(distanceAlong + .5) - .5) - .30;
                    stroke = max(stroke, dash);
                }

                // The arc origin follows the boss. There is deliberately no
                // clock-based UV offset: advancing the origin already moves the arrows.
                float arrow = 1;
                if (_Pitch > 0)
                {
                    // A fixed lead keeps the final arrow at full speed even
                    // when there is less than one spacing left on the path.
                    float reach = max(.14, _Width * 1.55);
                    float first = reach + .02;
                    float delta = (frac((distanceAlong - first) / _Pitch + .5) - .5) * _Pitch;
                    float arm = abs(delta - reach * .57 + lateral * 1.22) - reach * .255;
                    arrow = max(arm, lateral - reach);
                }

                float ink = min(stroke, arrow);
                float edge = coverage(ink - .015);
                float body = coverage(ink);
                float3 route = lerp(_Tint.rgb, float3(1, .015, .025), _Pulse);
                float3 accent = lerp(route, float3(1, .96, .79), .68);
                float3 rgb = lerp(float3(.025, .012, .012), route, body);
                rgb = lerp(rgb, accent, coverage(arrow));
                float alpha = _Tint.a * (wander ? .57 : 1) * (1 - .28 * saturate(_Pulse * 2) + .28 * _Pulse);
                return float4(rgb, edge * alpha * saturate(range * 2));
            }
            ENDCG
        }
    }
}
