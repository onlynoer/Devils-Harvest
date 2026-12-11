// Thick, flowing lava for URP.
//  - The lava texture streams slowly along a swirling flow field (two-phase flow, so it never smears out).
//  - A second, slower and larger layer of dark crust plates drifts on top; bright molten rock shows where they part.
//  - Slow rolling waves move the surface itself (needs a dense mesh, e.g. 1 m grid).
//  - Unlit and emissive: it lights itself, bloom makes it glow. Fog applies.
// Uses the red channel of the lava texture as "heat" (dark crust = low, molten = high).
Shader "Devils Harvest/Molten Lava"
{
    Properties
    {
        _MainTex ("Lava Texture (red = heat)", 2D) = "white" {}
        _Tiling ("Tiling (repeats per metre)", Float) = 0.07
        [HDR] _HotColor ("Hot (white-yellow)", Color) = (5, 2.2, 0.6, 1)
        [HDR] _WarmColor ("Molten (orange)", Color) = (2.2, 0.45, 0.05, 1)
        _CrustColor ("Crust", Color) = (0.06, 0.018, 0.012, 1)
        _Glow ("Glow", Float) = 1
        [Header(Flow)]
        _FlowSpeed ("Flow Cycle Speed", Float) = 0.06
        _FlowStrength ("Swirl Strength", Float) = 0.45
        _Drift ("Drift Direction (xy)", Vector) = (0.35, 0.2, 0, 0)
        [Header(Crust)]
        _CrustAmount ("Crust Coverage", Range(0, 1)) = 0.5
        _CrustScale ("Crust Plate Size", Float) = 0.4
        _CrustDrift ("Crust Drift Speed", Float) = 0.012
        [Header(Waves)]
        _WaveHeight ("Wave Height (m)", Float) = 0.07
        _WaveSpeed ("Wave Speed", Float) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _Tiling;
            float4 _HotColor, _WarmColor, _CrustColor;
            float _Glow, _FlowSpeed, _FlowStrength;
            float4 _Drift;
            float _CrustAmount, _CrustScale, _CrustDrift;
            float _WaveHeight, _WaveSpeed;
        CBUFFER_END

        float Waves(float2 p, float t)
        {
            return sin(p.x * 0.31 + t) * 0.5 + sin(p.y * 0.23 - t * 1.3) * 0.35 + sin((p.x + p.y) * 0.55 + t * 0.7) * 0.15;
        }

        float3 DisplacedWorld(float3 objectPos)
        {
            float3 w = TransformObjectToWorld(objectPos);
            w.y += Waves(w.xz, _Time.y * _WaveSpeed) * _WaveHeight;
            return w;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.world = DisplacedWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Heat(float2 uv) { return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).r; }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.world.xz * _Tiling;

                // Big, slow swirls: a blurry low-frequency read of the same texture bends the flow.
                float2 swirl = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, p * 0.21 + t * 0.003, 3).rg;
                swirl = (swirl - float2(0.3, 0.08)) * 3.0;
                float2 flow = _Drift.xy + swirl * _FlowStrength;

                // Two-phase flow: two copies stream along `flow` and take turns. Each copy is invisible at the
                // moment it resets (weight 0 at phase 0 and 1, full at 0.5), so the restart never shows.
                // Every new cycle starts from a different spot of the texture (golden-ratio jump), and the whole
                // pattern also slides continuously, so the surface never repeats while you watch it.
                float cycle = t * _FlowSpeed;
                float cyc1 = cycle + 0.5;
                float ph0 = frac(cycle);
                float ph1 = frac(cyc1);
                float w0 = 1.0 - abs(1.0 - 2.0 * ph0);
                float w1 = 1.0 - w0;
                float2 jump0 = frac(floor(cycle) * float2(0.618034, 0.381966));
                float2 jump1 = frac(floor(cyc1) * float2(0.381966, 0.618034) + 0.37);
                float2 slide = _Drift.xy * (t * _FlowSpeed * 0.35);
                float h0 = Heat(p + jump0 - slide - flow * ph0);
                float h1 = Heat(p + jump1 - slide - flow * ph1);
                // Blending two unrelated copies flattens the contrast halfway through (the lava would look
                // washed out and "breathe"). Blend around the texture's mean and rescale to keep it crisp.
                float mean = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(0.5, 0.5), 12).r;
                float molten = saturate(mean + ((h0 - mean) * w0 + (h1 - mean) * w1) * rsqrt(w0 * w0 + w1 * w1));

                // Crust plates: bigger, slower, drifting the other way; molten rock glows through the gaps.
                float2 cp = p * _CrustScale - _Drift.yx * t * _CrustDrift + swirl * 0.04;
                float crustNoise = Heat(cp) * 0.65 + Heat(cp * 2.3 + 0.5) * 0.35;
                float crust = smoothstep(_CrustAmount - 0.12, _CrustAmount + 0.12, 1.0 - crustNoise);
                float glowing = saturate(molten * 1.5 - crust * 0.85);

                // Seams around the crust plates run hottest.
                float seam = 1.0 - abs(crust * 2.0 - 1.0);
                glowing = saturate(glowing + seam * 0.35 * (1.0 - crust));

                // Slow breathing, varying across the surface.
                float pulse = 0.82 + 0.18 * sin(t * 1.6 + i.world.x * 0.13) * sin(t * 1.05 + i.world.z * 0.11);

                float3 col = lerp(_CrustColor.rgb, _WarmColor.rgb, smoothstep(0.08, 0.5, glowing));
                col = lerp(col, _HotColor.rgb, smoothstep(0.55, 1.0, glowing));
                col *= _Glow * lerp(1.0, pulse, glowing);
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex depthVert
            #pragma fragment depthFrag
            struct DA { float4 positionOS : POSITION; };
            float4 depthVert(DA input) : SV_POSITION { return TransformWorldToHClip(DisplacedWorld(input.positionOS.xyz)); }
            half depthFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
