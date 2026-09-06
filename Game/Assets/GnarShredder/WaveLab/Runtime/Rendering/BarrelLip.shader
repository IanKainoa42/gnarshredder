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

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionWS = world;
                output.positionCS = TransformWorldToHClip(world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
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

                // 4. The lip aerates as it falls: from the top of the throw to
                // the plunge it turns from glass into whitewater.
                float plunge = smoothstep(0.55, 0.95, input.uv.y);
                surfaceColor = lerp(surfaceColor, _FoamColor.rgb * (NdotL * 0.5 + 0.5), plunge * 0.85);

                // 5. Subtle Streamline Contours along the curl
                if (_StreamlineStrength > 0.001)
                {
                    float row = input.uv.y * 12.0;
                    float distanceToLine = abs(frac(row + 0.5) - 0.5);
                    float aa = max(fwidth(row), 1e-4);
                    float streamline = 1.0 - smoothstep(aa * 0.6, aa * 1.8, distanceToLine);
                    surfaceColor = lerp(surfaceColor, surfaceColor * 0.75, streamline * _StreamlineStrength);
                }

                // Neon: the lip is a glowing magenta sheet ruled with its
                // streamlines, white where it plunges, to match the water grid.
                if (_WaveLabNeon > 0.5)
                {
                    float neonRow = input.uv.y * 12.0;
                    float neonDistance = abs(frac(neonRow + 0.5) - 0.5);
                    float neonAA = max(fwidth(neonRow), 1e-4);
                    float neonLine = 1.0 - smoothstep(neonAA * 0.5, neonAA * 1.6, neonDistance);
                    float3 lipColor = lerp(float3(1.0, 0.15, 0.85), float3(1.0, 1.0, 1.0), plunge);
                    surfaceColor = lerp(lipColor * 0.25, lipColor * 1.2, neonLine);
                }

                return half4(surfaceColor, 1.0);
            }
            ENDHLSL
        }
    }
}
