Shader "GnarShredder/WaveLab/BarrelLip"
{
    Properties
    {
        _LipWaterColor ("Lip Water Color", Color) = (0.06, 0.45, 0.55, 1.0)
        _ScatterColor ("Subsurface Scatter Color", Color) = (0.16, 0.78, 0.68, 1.0)
        _SunColor ("Sun Color", Color) = (1.0, 0.98, 0.92, 1.0)
        _SkyZenithColor ("Sky Zenith Color", Color) = (0.32, 0.58, 0.88, 1.0)
        _SkyHorizonColor ("Sky Horizon Color", Color) = (0.65, 0.82, 0.96, 1.0)
        _SSSIntensity ("SSS Intensity", Range(0.0, 5.0)) = 2.5
        _SSSPower ("SSS Power", Range(1.0, 20.0)) = 4.5
        _Glossiness ("Glossiness", Range(0.0, 1.0)) = 0.94
        _StreamlineStrength ("Streamline Strength", Range(0.0, 1.0)) = 0.15
        _FoamColor ("Plunge Foam Color", Color) = (0.92, 0.98, 1.0, 1.0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _LipWaterColor;
            float4 _ScatterColor;
            float4 _SunColor;
            float4 _SkyZenithColor;
            float4 _SkyHorizonColor;
            float _SSSIntensity;
            float _SSSPower;
            float _Glossiness;
            float _StreamlineStrength;
            float4 _FoamColor;
            // Global, set by WaveLabController.SetNeonGrid.
            float _WaveLabNeon;
            float _WaveLabNeonTime;
            float4 _GridOrigin;
            float4 _GridExtent;
            float4 _GridSize;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 uv2 : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionWS = world;
                output.positionCS = TransformWorldToHClip(world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.uv2 = input.uv2;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                float3 outwardNormal = normalize(input.normalWS);
                float3 lightDir = normalize(float3(-0.35, 0.85, -0.3));

                // Two-sided sheet: detect whether viewing the exterior lip or inside the tube
                float facing = dot(outwardNormal, viewDir);
                float3 normal = outwardNormal * (facing < 0.0 ? -1.0 : 1.0);
                float3 halfVector = normalize(lightDir + viewDir);

                // 1. Subsurface Scattering through the free-standing curling lip
                // The lip is a thin sheet of water, so forward backlighting is intense
                float3 sssLightDir = normalize(lightDir + outwardNormal * 0.35);
                float forwardScatter = pow(saturate(dot(-viewDir, sssLightDir)), _SSSPower);
                float wrapScatter = saturate((-dot(outwardNormal, lightDir) + 0.4) / 1.4);
                float3 sssColor = _ScatterColor.rgb * (forwardScatter * 2.5 + wrapScatter * 0.75) * _SSSIntensity;

                // 2. Diffuse and Ambient Lighting
                float NdotL = saturate(dot(normal, lightDir));
                float3 skyAmbient = lerp(_SkyHorizonColor.rgb * 0.12, _SkyZenithColor.rgb * 0.28, saturate(normal.y * 0.5 + 0.5));
                float3 baseWater = _LipWaterColor.rgb;
                float3 internalLuminance = baseWater * (NdotL * 0.55 + 0.45) + skyAmbient * baseWater + sssColor;

                // Inside the pocket/tube: darken base water while preserving transmitted glow from above
                if (facing < 0.0)
                {
                    internalLuminance = baseWater * 0.55 * (NdotL * 0.3 + 0.7) + sssColor * 0.85;
                }

                // 3. Fresnel Reflection & Specular Glints
                float NdotV = saturate(dot(normal, viewDir));
                float fresnel = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                float3 reflectDir = reflect(-viewDir, normal);
                float3 skyReflection = lerp(_SkyHorizonColor.rgb, _SkyZenithColor.rgb, saturate(reflectDir.y * 0.7 + 0.3));

                float NdotH = saturate(dot(normal, halfVector));
                float specular = pow(NdotH, _Glossiness * 180.0 + 16.0) * (fresnel * 2.5 + 0.08);
                float3 specGlint = _SunColor.rgb * specular;

                float3 surfaceColor = lerp(internalLuminance, skyReflection, fresnel * (facing < 0.0 ? 0.35 : 1.0)) + specGlint;

                // 4. Aeration near plunge
                float plunge = smoothstep(0.80, 0.98, input.uv.y);
                surfaceColor = lerp(surfaceColor, _FoamColor.rgb * (NdotL * 0.5 + 0.5), plunge * 0.85);

                // 5. Terminal Digital Tendril Shredding:
                // The sheet stays 100% solid through the entire curl and drop (uv.y <= 0.88).
                // In the final 12% before touching the trough water, horizontal rungs dissolve away
                // and the gaps between vertical streamlines clip out, forming physical liquid tendrils.
                if (input.uv.y > 0.88)
                {
                    float shredProgress = saturate((input.uv.y - 0.88) / 0.12);
                    float2 noiseCoord = input.positionWS.xz * 8.0 + float2(0.0, input.uv.y * 16.0);
                    float n1 = sin(noiseCoord.x * 2.5 + noiseCoord.y * 1.8);
                    float n2 = cos(noiseCoord.x * 3.8 - noiseCoord.y * 2.2);
                    float noise = frac(sin(dot(floor(noiseCoord * 1.5), float2(12.9898, 78.233))) * 43758.5453);
                    float shredPattern = saturate((n1 * 0.5 + n2 * 0.5) * 0.45 + 0.3 + 0.25 * noise);
                    clip(shredPattern - shredProgress * 0.90);
                }

                // 6. Subtle Streamline Contours along the curl
                if (_StreamlineStrength > 0.001)
                {
                    // Animate the flow of the streamline contours
                    float row = input.uv.y * 12.0 - _Time.y * 1.5;
                    float distanceToLine = abs(frac(row + 0.5) - 0.5);
                    float aa = max(fwidth(row), 1e-4);
                    float streamline = 1.0 - smoothstep(aa * 0.6, aa * 1.8, distanceToLine);
                    surfaceColor = lerp(surfaceColor, surfaceColor * 0.75, streamline * _StreamlineStrength);
                }

                // Neon: Flow-aligned curvilinear grid continuation.
                // Across-wave lines (X) match the water surface grid spacing and phase exactly.
                // Along-flow lines (Y) follow the physical arc over the lip and stretch under gravity.
                if (_WaveLabNeon > 0.5)
                {
                    // Across-wave coordinate: perfectly aligned with WaterSurface.shader
                    // input.uv2.x was computed directly from wave-grid coordinates at the crest
                    float cellX = input.uv2.x;

                    // Along-flow coordinate, per vertex: BarrelLipBuilder starts each root on
                    // the water's own rung and advances it by arc length, so the rungs cross
                    // the weld and run up the back skin unbroken.
                    float u = input.uv.y;
                    float cellY = input.uv2.y;

                    float2 cell = float2(cellX, cellY);
                    cell.y -= _Time.y * 0.4;
                    cell.x -= _WaveLabNeonTime * 1.5;
                    float2 distanceToLine = abs(frac(cell + 0.5) - 0.5);
                    float2 aa = max(fwidth(cell), 1e-4);
                    float2 lineFactor = 1.0 - smoothstep(aa * 0.5, aa * 1.6, distanceToLine);

                    // Near the trough plunge (u > 0.85), fade horizontal rungs so vertical tendrils stream down
                    float rungFade = saturate((0.95 - u) / 0.10);
                    float horizontalLine = lineFactor.y * rungFade;
                    float verticalLine = lineFactor.x;
                    float wire = max(verticalLine, horizontalLine);

                    float fade = saturate(1.4 - (aa.x + aa.y) * 1.2);
                    float height = saturate(input.positionWS.y * 0.6 + 0.35);
                    // Outside the tube the lines run cyan to magenta like the water;
                    // inside it they run yellow to amber, so the underside of the lip
                    // reads as the underside from any angle.
                    float3 lineColor = facing < 0.0
                        ? lerp(float3(1.0, 0.92, 0.2), float3(1.0, 0.55, 0.05), height)
                        : lerp(float3(0.05, 0.95, 1.0), float3(1.0, 0.15, 0.85), height);
                    lineColor = lerp(lineColor, float3(0.65, 0.70, 0.75), plunge * 0.55);

                    // Deep obsidian light-blocking pocket:
                    // Inside the barrel (facing < 0.0), the water volume is pitch-black obsidian (float3(0.003, 0.005, 0.008)),
                    // absorbing all ambient/horizon light and turning the barrel into a dark cavern to creep into.
                    float lightShade = facing < 0.0 ? 0.15 : (NdotL * 0.35 + 0.65);
                    float3 background = float3(0.003, 0.005, 0.008);
                    float3 waterBody = background + lineColor * (facing < 0.0 ? 0.02 : (0.04 + 0.06 * height)) * lightShade;

                    // Wireframe intensity: crisp on the outside, matching water surface; nearly as
                    // bright inside, where the colour already says which side you are on
                    float wireIntensity = facing < 0.0 ? 0.9 : 1.0;
                    surfaceColor = lerp(waterBody, lineColor * wireIntensity, wire * fade);
                }

                return half4(surfaceColor, 1.0);
            }
            ENDHLSL
        }
    }
}
