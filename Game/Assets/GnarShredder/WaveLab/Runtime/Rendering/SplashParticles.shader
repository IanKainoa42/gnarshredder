Shader "GnarShredder/WaveLab/SplashParticles"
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
                float2 params : TEXCOORD2; // x: fade, y: whiteTransition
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
                bool isLip = data.seed >= 1.5;
                float initialLife = isLip ? max(data.seed - 2.0, 0.1) : 1.0;
                float ageFraction = isLip ? saturate(1.0 - data.life / initialLife) : data.seed;

                // Fade over last 0.18s of life
                float fade = saturate(data.life / 0.18) * alive;

                // Droplet size: thick water chunks and spray that occlude light
                float size = (isLip ? lerp(0.09, 0.18, ageFraction) : lerp(0.06, 0.12, data.seed)) * alive;
                float3 cameraRight = normalize(UNITY_MATRIX_V[0].xyz);
                float3 cameraUp = normalize(UNITY_MATRIX_V[1].xyz);
                float3 world = data.position + (cameraRight * corner.x + cameraUp * corner.y) * size;

                // Color configuration: ZERO light emission! All particles act as absorbing,
                // light-occluding liquid matter. In neon mode, droplets have the deep, dark
                // obsidian/midnight oceanic tone of the water body, absorbing and blocking
                // background light and casting the inside of the wave tube into dark shadow.
                float whiteTransition = isLip ? smoothstep(0.65, 0.88, ageFraction) : 0.0;

                // Deep, light-blocking obsidian water (darker than the scene, absorbs light):
                float3 darkLiquid = float3(0.005, 0.008, 0.014);
                float3 mutedFoam = float3(0.035, 0.045, 0.060);
                float3 lipColor = lerp(darkLiquid, mutedFoam, whiteTransition);

                // Breaker foam (roller at base) in neon mode:
                float3 softBreaker = float3(0.012, 0.022, 0.030);

                float3 neon = isLip ? lipColor : softBreaker;
                float3 daylight = isLip ? lerp(float3(0.05, 0.08, 0.12), float3(0.24, 0.28, 0.32), whiteTransition) : float3(0.10, 0.14, 0.18);

                Varyings output;
                output.positionCS = TransformWorldToHClip(world);
                output.uv = corner;
                output.color = (_WaveLabNeon > 0.5) ? neon : daylight;
                output.params = float2(fade, whiteTransition);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.uv);
                if (r > 1.0) discard;

                // Dense light-blocking core:
                // Steep absorption curve so the center of each droplet is opaque enough
                // to strongly attenuate/block background light and cast the wave into deep shadow.
                float falloff = saturate(1.0 - r);
                float density = smoothstep(0.0, 0.45, falloff);

                // High alpha in droplet core (up to 0.82) to effectively block background light
                float alpha = density * input.params.x * 0.82;

                return half4(input.color, alpha);
            }
            ENDHLSL
        }
    }
}
