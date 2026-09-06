Shader "GnarShredder/WaveLab/SplashParticles"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Splash
            {
                float3 position;
                float life;
                float3 velocity;
                float seed;
            };

            StructuredBuffer<Splash> _Particles;
            float _WaveLabNeon;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 color : TEXCOORD1;
                float fade : TEXCOORD2;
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
                Splash data = _Particles[particle];
                float alive = data.life > 0.0 ? 1.0 : 0.0;
                bool lip = data.seed >= 1.0;
                float t = lip ? data.seed - 1.0 : data.seed;
                // Sparks fade over their last half second and shrink with it.
                // Lip sparks are smaller and denser: a curtain, not a spray.
                float fade = saturate(data.life / 0.5) * alive;
                float size = (lip ? lerp(0.05, 0.11, t) : lerp(0.08, 0.22, t)) * (0.5 + 0.5 * fade) * alive;
                float3 cameraRight = normalize(UNITY_MATRIX_V[0].xyz);
                float3 cameraUp = normalize(UNITY_MATRIX_V[1].xyz);
                float3 world = data.position + (cameraRight * corner.x + cameraUp * corner.y) * size;

                float3 cyan = float3(0.1, 0.9, 1.0);
                float3 magenta = float3(1.0, 0.2, 0.9);
                float3 neon = lip ? lerp(float3(0.6, 0.95, 1.0), float3(1.0, 1.0, 1.0), t * 0.5) : lerp(cyan, magenta, t);
                float3 daylight = float3(0.9, 0.95, 1.0);

                Varyings output;
                output.positionCS = TransformWorldToHClip(world);
                output.uv = corner;
                output.color = _WaveLabNeon > 0.5 ? neon : daylight;
                output.fade = fade;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.uv);
                float falloff = saturate(1.0 - r);
                float core = falloff * falloff;
                float3 color = lerp(input.color, float3(1.0, 1.0, 1.0), core * 0.7) * (falloff * 0.9 + core) * input.fade;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
