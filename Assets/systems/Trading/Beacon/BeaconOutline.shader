// A glowing rim round a beacon object, seen through walls. The mesh is pushed out along its normals by a fixed
// number of pixels, and drawn only where BeaconMask didn't mark the object itself.
Shader "DevilsHarvest/BeaconOutline"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (2, 1, .3, 1)
        _Width ("Width (pixels)", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+21" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref 64 ReadMask 64 Comp NotEqual }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Width;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float4 position = TransformObjectToHClip(input.positionOS.xyz);
                float3 normal = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(input.normalOS));
                float2 direction = normal.xy;
                float length2 = dot(direction, direction);
                direction = length2 > 1e-8 ? direction * rsqrt(length2) : float2(0, 0);
                position.xy += direction * (_Width * 2.0 / _ScreenParams.xy) * position.w;
                output.positionCS = position;
                return output;
            }

            half4 frag(Varyings input) : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}
