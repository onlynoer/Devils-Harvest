// Glowing lava cracks for URP (floor, cliff walls and rocks).
// Meant for thin ribbon meshes:
//   UV0.x = distance along the crack in metres, UV0.y = 0..1 across it.
//   Vertex color: r = brightness (fades toward the tips and up the walls), g = random phase per crack.
// Heat pulses creep along each crack, the whole crack flickers slowly, and everything flares with the arena's
// rage (global _ArenaRage, set by HellFire.Rage: 0 calm, ~0.4 fighting, 1 enraged).
// Additive and unlit, so it glows over whatever surface it lies on; bloom makes it bleed. Fog fades it out.
Shader "Devils Harvest/Glow Crack"
{
    Properties
    {
        [HDR] _HotColor ("Hot (centre)", Color) = (4, 1.3, 0.25, 1)
        [HDR] _EdgeColor ("Edge", Color) = (1.2, 0.12, 0.02, 1)
        _Intensity ("Intensity", Float) = 1
        _Sharpness ("Profile Sharpness (high = thin bright core)", Float) = 2.5
        [Header(Life)]
        _PulseSpeed ("Pulse Speed (m/s along the crack)", Float) = 0.6
        _PulseLength ("Pulse Spacing (m)", Float) = 3.5
        _PulseAmount ("Pulse Amount", Range(0, 1)) = 0.55
        _Flicker ("Flicker", Range(0, 1)) = 0.25
        _RageBoost ("Extra brightness when enraged", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _HotColor, _EdgeColor;
                float _Intensity, _Sharpness;
                float _PulseSpeed, _PulseLength, _PulseAmount, _Flicker, _RageBoost;
            CBUFFER_END
            float _ArenaRage;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float fog : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.color = input.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float rage = saturate(_ArenaRage);
                float phase = i.color.g * 37.0;

                // Across: bright core fading to the edges.
                float across = 1.0 - abs(i.uv.y * 2.0 - 1.0);
                float core = pow(saturate(across), _Sharpness);

                // Along: soft heat pulses creeping along the crack (faster when the arena is enraged),
                // plus a slower, irregular breathing so neighbouring cracks never sync up.
                float speed = _PulseSpeed * (1.0 + rage * 1.5);
                float wave = sin((i.uv.x / max(_PulseLength, 0.1)) * 6.2832 - t * speed / max(_PulseLength, 0.1) * 6.2832 + phase);
                float wave2 = sin(i.uv.x * 1.7 - t * speed * 2.3 + phase * 1.7);
                float pulse = 1.0 + _PulseAmount * (0.65 * wave + 0.35 * wave2);
                float breathe = 1.0 - _Flicker * (0.5 + 0.5 * sin(t * (0.9 + i.color.g) + phase) * sin(t * 2.3 + phase * 0.5));

                float heat = core * pulse * breathe * i.color.r;
                float3 col = lerp(_EdgeColor.rgb, _HotColor.rgb, saturate(heat * heat));
                col *= heat * _Intensity * (1.0 + rage * _RageBoost);
                // Additive: fog should hide the glow, not tint it.
                col *= ComputeFogIntensity(i.fog);
                return half4(max(col, 0), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
