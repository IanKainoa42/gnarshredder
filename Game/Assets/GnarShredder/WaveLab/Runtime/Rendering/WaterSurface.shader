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
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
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
                float height : TEXCOORD2;
                float lighting : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float2 simulationUV = input.uv;
                float4 hydro = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV, 0);
                float roller = SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_RollerEnergy, simulationUV, 0).r;
                float2 texel = 1.0 / max(_GridSize.xy, 2.0);
                float leftHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(texel.x, 0), 0).w;
                float rightHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(texel.x, 0), 0).w;
                float backHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(0, texel.y), 0).w;
                float frontHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(0, texel.y), 0).w;
                float3 world = float3(
                    _GridOrigin.x + simulationUV.x * _GridExtent.x,
                    hydro.w,
                    _GridOrigin.y + simulationUV.y * _GridExtent.y);
                output.positionCS = TransformWorldToHClip(world);
                output.uv = simulationUV;
                output.foam = saturate(roller * 2.5 + abs(hydro.w) * 2.0);
                output.height = hydro.w;
                float3 normal = normalize(float3(
                    -(rightHeight - leftHeight) / max(_GridExtent.x * texel.x * 2.0, 0.001),
                    1.0,
                    -(frontHeight - backHeight) / max(_GridExtent.y * texel.y * 2.0, 0.001)));
                output.lighting = saturate(dot(normal, normalize(float3(-0.35, 0.85, -0.3))) * 0.5 + 0.5);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 water = _WaterColor.rgb * (0.72h + 0.55h * input.lighting);
                water += input.height * half3(0.06h, 0.12h, 0.16h);
                return half4(lerp(water, _FoamColor.rgb, input.foam), _WaterColor.a);
            }
            ENDHLSL
        }
    }
}
