Shader "GnarShredder/WaveLab/WaterSurface"
{
    Properties
    {
        _WaterColor ("Water Color", Color) = (0.03, 0.25, 0.42, 0.88)
        _FoamColor ("Foam Color", Color) = (0.9, 0.98, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Hydrodynamics);
            SAMPLER(sampler_Hydrodynamics);
            TEXTURE2D(_BreakerState);
            SAMPLER(sampler_BreakerState);
            TEXTURE2D(_RollerEnergy);
            SAMPLER(sampler_RollerEnergy);
            float4 _GridOrigin;
            float4 _GridExtent;
            float4 _GridSize;
            float4 _WaterColor;
            float4 _FoamColor;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float foam : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float2 simulationUV = input.uv;
                float4 hydro = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV, 0);
                float roller = SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_RollerEnergy, simulationUV, 0).r;
                float3 world = float3(
                    _GridOrigin.x + simulationUV.x * _GridExtent.x,
                    hydro.w,
                    _GridOrigin.y + simulationUV.y * _GridExtent.y);
                output.positionCS = TransformWorldToHClip(world);
                output.uv = simulationUV;
                output.foam = saturate(roller);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return lerp(_WaterColor, _FoamColor, input.foam);
            }
            ENDHLSL
        }
    }
}
