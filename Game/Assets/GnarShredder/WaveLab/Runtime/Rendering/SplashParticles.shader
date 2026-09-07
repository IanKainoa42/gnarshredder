Shader "GnarShredder/WaveLab/SplashParticles"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        // Premultiplied: rgb is light the droplet adds, alpha is light it takes
        // away. Keeping those on separate channels is what lets a spark be a dark,
        // occluding lump of water and still glow along its wetted rim.
        Blend One OneMinusSrcAlpha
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
                // Lip and crest sparks pack their own initial lifetime into the seed as
                // 2.0 + life; everything else carries Emit's plain [0,1) random and lives
                // 0.5 + 0.9 * rand, so 1.4 is the span their age is measured against.
                bool isLip = data.seed >= 1.5;
                float initialLife = isLip ? max(data.seed - 2.0, 0.1) : 1.4;
                float ageFraction = saturate(1.0 - data.life / initialLife);

                // Fade over last 0.18s of life
                float fade = saturate(data.life / 0.18) * alive;

                // Droplet size, in metres. Small on purpose: bioluminescence in
                // water is a fine suspension, and a 4 cm spark is at the edge of
                // what still reads as a droplet rather than a ball. The old band
                // was twice this, which was invisible while the sparks were dark
                // and looked like thrown marbles the moment they started to glow.
                // Size and LipRate/CrestRate in SplashParticleRenderer trade against
                // each other - shrinking these without raising those thins the spray.
                float size = (isLip ? lerp(0.035, 0.075, ageFraction) : lerp(0.025, 0.055, data.seed)) * alive;
                float3 cameraRight = normalize(UNITY_MATRIX_V[0].xyz);
                float3 cameraUp = normalize(UNITY_MATRIX_V[1].xyz);
                float3 world = data.position + (cameraRight * corner.x + cameraUp * corner.y) * size;

                // Spray aerates on the way down: it leaves the face the colour of the
                // water it came off and is white by the time it lands.
                float whiteTransition = smoothstep(0.65, 0.88, ageFraction);

                // A spark is a piece of the wave, so it reads the wave's own colour off the
                // same height ramp NeonGrid uses in WaterSurface.shader - magenta at a crest,
                // cyan down in a trough. Still water is y = 0 here (the water vertex writes
                // eta straight into world.y), so a particle's world height is the same number
                // that shader feeds the ramp and a droplet matches the water beside it for its
                // whole arc. BarrelLip.shader reads it off world Y the same way; the three
                // palettes have to move together or the lip stops matching the face.
                float3 cyan = float3(0.05, 0.95, 1.0);
                float3 magenta = float3(1.0, 0.15, 0.85);
                float3 water = lerp(cyan, magenta, saturate(data.position.y * 0.6 + 0.35));
                float3 neon = lerp(water, float3(1.0, 1.0, 1.0), whiteTransition);

                float3 daylight = lerp(float3(0.05, 0.08, 0.12), float3(0.24, 0.28, 0.32), whiteTransition);

                Varyings output;
                output.positionCS = TransformWorldToHClip(world);
                output.uv = corner;
                output.color = (_WaveLabNeon > 0.5) ? neon : daylight;
                output.params = float2(fade, _WaveLabNeon);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r = length(input.uv);
                if (r > 1.0) discard;

                // Water, not a light. The body is opaque and takes light out of whatever is
                // behind it - that is what puts the inside of the tube in shadow - while the
                // glow lives in the wetted rim, where the sheet is one film thick. Bioluminescence
                // reads that way on real spray: the mass blocks, the edges light up.
                float body = smoothstep(1.0, 0.35, r);
                float film = smoothstep(0.0, 0.8, r) * (1.0 - smoothstep(0.82, 1.0, r));

                float fade = input.params.x;
                float neonMode = input.params.y;
                float alpha = body * fade * 0.85;

                // The core has to keep some glow of its own. A droplet only a few pixels
                // across has no room for a dark middle: drop the core to zero and every
                // spark reads as a ring, a field of soap bubbles rather than water. So the
                // rim is brightest and the body still carries about a third of it.
                // Daylight stays an ordinary premultiplied sprite (rgb = colour * alpha).
                // Neon unhooks the two so the core can occlude while the whole drop emits.
                float3 emission = input.color * lerp(alpha, (film * 1.15 + body * 0.40) * fade, neonMode);
                return half4(emission, alpha);
            }
            ENDHLSL
        }
    }
}
