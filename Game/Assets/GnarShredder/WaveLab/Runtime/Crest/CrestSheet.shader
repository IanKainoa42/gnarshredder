Shader "GnarShredder/WaveLab/CrestSheet"
{
    Properties
    {
        _FoamColor ("Foam Color", Color) = (0.9, 0.98, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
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
            float4 _FoamColor;

            struct Attributes
            {
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float energy : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                CrestVertex vertex = _CrestVertices[input.vertexID];
                Varyings output;
                output.positionCS = TransformWorldToHClip(vertex.position);
                output.energy = saturate(vertex.rollerEnergy * vertex.active);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(_FoamColor.rgb, _FoamColor.a * input.energy);
            }
            ENDHLSL
        }
    }
}
