Shader "GnarShredder/WaveLab/CrestSheet"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct CrestVertex
            {
                float3 position;
                float3 velocity;
                float volume;
                float age;
                float active;
                float rollerEnergy;
            };

            StructuredBuffer<CrestVertex> _CrestVertices;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
            };

            static const float2 CornerOffsets[6] =
            {
                float2(-1, -1), float2(1, -1), float2(1, 1),
                float2(-1, -1), float2(1, 1), float2(-1, 1)
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                uint particle = vertexID / 6;
                float2 corner = CornerOffsets[vertexID % 6];
                CrestVertex data = _CrestVertices[particle];

                float life = saturate(data.age / 2.5);
                // Droplets grow slightly as they fall, fading out with age.
                float size = lerp(0.10, 0.30, saturate(data.age * 1.2)) * data.active;
                float3 cameraRight = normalize(UNITY_MATRIX_V[0].xyz);
                float3 cameraUp = normalize(UNITY_MATRIX_V[1].xyz);
                float3 world = data.position + (cameraRight * corner.x + cameraUp * corner.y) * size;

                Varyings output;
                output.positionCS = TransformWorldToHClip(world);
                output.uv = corner;
                output.fade = (1.0 - life) * data.active;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half falloff = saturate(1.0 - length(input.uv));
                return half4(0.92h, 0.97h, 1.0h, falloff * input.fade * 0.85h);
            }
            ENDHLSL
        }
    }
}
