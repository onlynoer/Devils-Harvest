// A mesh that looks like the terrain under it: the terrain's first control (splat) texture blends its first four
// layers, tiled as the terrain tiles them, with URP lighting. UV0 is the terrain-normalised position (0-1 across it).
// Used for the false floor over hidden pitfalls, which has to read as plain ground.
Shader "DevilsHarvest/TerrainPatch"
{
    Properties
    {
        [NoScaleOffset] _Control ("Control (splat 0-3)", 2D) = "red" {}
        _Splat0 ("Layer 0", 2D) = "grey" {}
        _Splat1 ("Layer 1", 2D) = "grey" {}
        _Splat2 ("Layer 2", 2D) = "grey" {}
        _Splat3 ("Layer 3", 2D) = "grey" {}
        [NoScaleOffset][Normal] _Normal0 ("Normal 0", 2D) = "bump" {}
        [NoScaleOffset][Normal] _Normal1 ("Normal 1", 2D) = "bump" {}
        [NoScaleOffset][Normal] _Normal2 ("Normal 2", 2D) = "bump" {}
        [NoScaleOffset][Normal] _Normal3 ("Normal 3", 2D) = "bump" {}
        _NormalScales ("Normal scales", Vector) = (1, 1, 1, 1)
        _Smoothness ("Smoothness per layer", Vector) = (0, 0, 0, 0)
        _Metallic ("Metallic per layer", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _Splat0_ST, _Splat1_ST, _Splat2_ST, _Splat3_ST;
        half4 _NormalScales, _Smoothness, _Metallic;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Control); SAMPLER(sampler_Control);
            TEXTURE2D(_Splat0); SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1); TEXTURE2D(_Splat2); TEXTURE2D(_Splat3);
            TEXTURE2D(_Normal0); TEXTURE2D(_Normal1); TEXTURE2D(_Normal2); TEXTURE2D(_Normal3);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half fog : TEXCOORD4;
                half3 vertexSH : TEXCOORD5;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = input.uv;
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.fog = ComputeFogFactor(position.positionCS.z);
                output.vertexSH = SampleSH(normal.normalWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 control = SAMPLE_TEXTURE2D(_Control, sampler_Control, input.uv);
                control /= max(dot(control, 1.0h), 1e-3h);
                float2 uv0 = input.uv * _Splat0_ST.xy + _Splat0_ST.zw;
                float2 uv1 = input.uv * _Splat1_ST.xy + _Splat1_ST.zw;
                float2 uv2 = input.uv * _Splat2_ST.xy + _Splat2_ST.zw;
                float2 uv3 = input.uv * _Splat3_ST.xy + _Splat3_ST.zw;

                half3 albedo = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, uv0).rgb * control.r
                             + SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, uv1).rgb * control.g
                             + SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, uv2).rgb * control.b
                             + SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, uv3).rgb * control.a;
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Splat0, uv0), _NormalScales.x) * control.r
                               + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Splat0, uv1), _NormalScales.y) * control.g
                               + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Splat0, uv2), _NormalScales.z) * control.b
                               + UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Splat0, uv3), _NormalScales.w) * control.a;
                normalTS.z += 1e-4h;

                half3 bitangent = input.tangentWS.w * cross(input.normalWS, input.tangentWS.xyz);
                half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, input.normalWS)));

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fog;
                inputData.bakedGI = SampleSHPixel(input.vertexSH, normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = dot(control, _Metallic);
                surface.smoothness = dot(control, _Smoothness);
                surface.normalTS = normalTS;
                surface.occlusion = 1;
                surface.alpha = 1;

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
