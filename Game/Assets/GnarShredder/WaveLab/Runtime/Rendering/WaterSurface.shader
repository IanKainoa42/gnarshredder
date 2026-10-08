Shader "GnarShredder/WaveLab/WaterSurface"
{
    Properties
    {
        _WaterColor ("Water Deep Base", Color) = (0.04, 0.22, 0.38, 1.0)
        _WaterShallowColor ("Water Shallow / Face", Color) = (0.08, 0.52, 0.62, 1.0)
        _ScatterColor ("Subsurface Scatter Color", Color) = (0.16, 0.78, 0.68, 1.0)
        _SunColor ("Sun Color", Color) = (1.0, 0.98, 0.92, 1.0)
        _SkyZenithColor ("Sky Zenith Color", Color) = (0.32, 0.58, 0.88, 1.0)
        _SkyHorizonColor ("Sky Horizon Color", Color) = (0.65, 0.82, 0.96, 1.0)
        _FoamColor ("Foam Color", Color) = (0.92, 0.98, 1.0, 1.0)
        _SSSIntensity ("SSS Intensity", Range(0.0, 5.0)) = 2.2
        _SSSPower ("SSS Power", Range(1.0, 20.0)) = 5.0
        _Glossiness ("Glossiness", Range(0.0, 1.0)) = 0.94
        _WireframeOpacity ("Wireframe Opacity", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "WaveSurfaceDisplacement.hlsl"

            TEXTURE2D(_Hydrodynamics);
            SAMPLER(sampler_Hydrodynamics);
            TEXTURE2D(_BreakerState);
            SAMPLER(sampler_BreakerState);
            TEXTURE2D(_RollerEnergy);
            SAMPLER(sampler_RollerEnergy);
            // One texel per grid column from the lip builder: r = crest z,
            // g = face length, b = remap strength, a = trough eta.
            TEXTURE2D(_FaceColumns);
            float _FaceRemapEnabled;
            SAMPLER(sampler_linear_clamp);
            // Breaker state holds a discrete phase enum and a direction that can
            // flip sign between neighbors — bilinear filtering invents phases
            // that never existed (a Dissipated(5)/None(0) seam interpolates
            // straight through the Active(2)-Bore(4) band), so it must be
            // point-sampled.
            SAMPLER(sampler_point_clamp);

            float4 _GridOrigin;
            float4 _GridExtent;
            float4 _GridSize;

            float4 _WaterColor;
            float4 _WaterShallowColor;
            float4 _ScatterColor;
            float4 _SunColor;
            float4 _SkyZenithColor;
            float4 _SkyHorizonColor;
            float4 _FoamColor;
            float _SSSIntensity;
            float _SSSPower;
            float _Glossiness;
            float _WireframeOpacity;
            // Global, set by WaveLabController.SetNeonGrid: 1 swaps the
            // photoreal shading for the neon wireframe below.
            float _WaveLabNeon;
            float _WaveLabNeonTime;

            // Neon wireframe: deep obsidian liquid with glowing grid lines every
            // four solver cells riding the displaced surface, so the wave
            // reads by its shape alone. Lines run cyan in the troughs through
            // magenta at the crests and go white where the roller runs; a
            // faint obsidian fill keeps the face legible between lines.
            float3 NeonGrid(float2 uv, float3 normalWS, float eta, float roller, float foamGate)
            {
                float2 cell = uv * (_GridSize.xy - 1.0) * 0.25;
                cell.y -= _Time.y * 0.4;
                cell.x -= _WaveLabNeonTime * 1.5;
                float2 distanceToLine = abs(frac(cell + 0.5) - 0.5);
                float2 aa = max(fwidth(cell), 1e-4);
                float2 lineFactor = 1.0 - smoothstep(aa * 0.5, aa * 1.6, distanceToLine);
                float wire = max(lineFactor.x, lineFactor.y);
                // Lines thinner than a pixel alias into mush: fade them out.
                float fade = saturate(1.4 - (aa.x + aa.y) * 1.2);
                float height = saturate(eta * 0.6 + 0.35);
                float3 cyan = float3(0.05, 0.95, 1.0);
                float3 magenta = float3(1.0, 0.15, 0.85);
                float3 lineColor = lerp(cyan, magenta, height);
                float foam = smoothstep(0.004, 0.06, roller);
                foam = max(foam, 0.5 * saturate(eta * 2.0) * foamGate);
                lineColor = lerp(lineColor, float3(1.0, 1.0, 1.0), foam * 0.6);

                // Unified obsidian liquid background matching BarrelLip.shader:
                float3 background = float3(0.003, 0.005, 0.008);
                float3 lightDir = normalize(float3(-0.35, 0.85, -0.3));
                float NdotL = saturate(dot(normalize(normalWS), lightDir));
                float lightShade = NdotL * 0.35 + 0.65;
                float3 fill = background + lineColor * (0.04 + 0.06 * height) * lightShade + lineColor * (foam * 0.18);
                return lerp(fill, lineColor * (1.0 + 0.4 * foam), wire * fade);
            }

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float4 waveData : TEXCOORD3; // x: eta (height), y: total depth (h), z: roller, w: phase
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float2 simulationUV = input.uv;
                float4 hydro = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV, 0);
                float roller = SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_linear_clamp, simulationUV, 0).r;
                float4 breaker = SAMPLE_TEXTURE2D_LOD(_BreakerState, sampler_point_clamp, simulationUV, 0);

                float2 texel = 1.0 / max(_GridSize.xy, 2.0);
                // Whitewater reads the roller field through a five-tap cross
                // blur: the raw texel-per-cell values, interpolated across
                // triangles, stamp the bore into 0.3 m squares.
                roller = 0.4 * roller + 0.15 * (
                    SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_linear_clamp, simulationUV + float2(texel.x, 0), 0).r +
                    SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_linear_clamp, simulationUV - float2(texel.x, 0), 0).r +
                    SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_linear_clamp, simulationUV + float2(0, texel.y), 0).r +
                    SAMPLE_TEXTURE2D_LOD(_RollerEnergy, sampler_linear_clamp, simulationUV - float2(0, texel.y), 0).r);
                float leftHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(texel.x, 0), 0).w;
                float rightHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(texel.x, 0), 0).w;
                float backHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(0, texel.y), 0).w;
                float frontHeight = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(0, texel.y), 0).w;

                // Wide-tap smoothing for silky continuous surface normal (filters micro-jitter)
                float leftWide = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(texel.x * 2.0, 0), 0).w;
                float rightWide = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(texel.x * 2.0, 0), 0).w;
                float backWide = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV - float2(0, texel.y * 2.0), 0).w;
                float frontWide = SAMPLE_TEXTURE2D_LOD(_Hydrodynamics, sampler_Hydrodynamics, simulationUV + float2(0, texel.y * 2.0), 0).w;

                leftHeight = leftHeight * 0.7 + leftWide * 0.3;
                rightHeight = rightHeight * 0.7 + rightWide * 0.3;
                backHeight = backHeight * 0.7 + backWide * 0.3;
                frontHeight = frontHeight * 0.7 + frontWide * 0.3;

                float3 world = float3(
                    _GridOrigin.x + simulationUV.x * _GridExtent.x,
                    hydro.w,
                    _GridOrigin.y + simulationUV.y * _GridExtent.y);

                // Crest steepening in breaking cells. Shared with
                // SplashParticles.compute through WaveSurfaceDisplacement.hlsl so a
                // spark is born on the surface that gets drawn rather than on the
                // raw heightfield underneath it.
                float phase = breaker.y;
                float4 breakerSmooth = SAMPLE_TEXTURE2D_LOD(_BreakerState, sampler_linear_clamp, simulationUV, 0);
                world += WaveLipNudge(hydro.w, breakerSmooth.x, breakerSmooth.zw, roller);

                // Face remap under the barrel. DrawnWaterField.FaceRemap mirrors
                // this exactly -- change both. The depth-averaged solver hands
                // us a mound; the lip mesh (BarrelLipBuilder) throws an ellipse
                // off its plateau edge and roots its inner wall on that
                // ellipse's lower arc at the root angle. A single-valued
                // heightfield can never overhang, but its vertices can slide:
                // every vertex ahead of the plateau edge is pulled back to the
                // wall at its own height -- the ellipse's arc below the root,
                // a cubic from the root into the plateau edge above it -- and
                // never forward, so face, roof and curtain read as one loop.
                // The minimum of two surfaces monotone in height never folds;
                // the ellipse's bottom lies past the trough, so the trough seam
                // is untouched; and it all scales with the strength about the
                // crest, so a strip end fading to nothing remaps nothing.
                // Row 0: crest z, face length, strength, trough eta. Row 1: the
                // tube's horizontal and vertical radii, crest eta.
                float4 face = SAMPLE_TEXTURE2D_LOD(_FaceColumns, sampler_linear_clamp, float2(simulationUV.x, 0.25), 0);
                float4 tube = SAMPLE_TEXTURE2D_LOD(_FaceColumns, sampler_linear_clamp, float2(simulationUV.x, 0.75), 0);
                float faceStrength = face.b * _FaceRemapEnabled;
                float remapWeight = 0.0;
                float remapSlopeGain = 1.0;
                if (faceStrength > 0.001 && face.g > 0.05 && tube.r > 0.05 && tube.g > 0.05)
                {
                    // Only the face itself: past the trough the next wave
                    // stands at crest height again.
                    if (world.z > face.r && world.z - face.r < face.g)
                    {
                        remapWeight = faceStrength;
                        float lx = (world.z - face.r) / faceStrength;
                        float a = tube.r;
                        float b = tube.g;
                        float ly = (world.y - tube.b) / faceStrength;
                        float cy = face.a + b - tube.b;
                        // BarrelLipBuilder.CentreForward and RootAngle (200 deg).
                        float cx = 1.15 * a;
                        float sinRoot = -0.34202;
                        float cosRoot = -0.93969;
                        float yRoot = cy + b * sinRoot;
                        float xRoot = cx + a * cosRoot;
                        float target = 1e9;
                        if (yRoot < -1e-3 && ly >= yRoot)
                        {
                            float f = saturate(ly / yRoot);
                            target = xRoot * f * f * f;
                        }
                        else
                        {
                            float yn = (ly - cy) / b;
                            if (yn > -1.0 && yn < 1.0)
                            {
                                target = cx - a * sqrt(1.0 - yn * yn);
                            }
                        }

                        if (target < lx)
                        {
                            remapSlopeGain = 1.0 / max(target / lx, 0.08);
                            world.z = face.r + faceStrength * target;
                        }
                    }
                }

                // Gerstner-style horizontal chop toward crests, shared with
                // SplashParticles.compute. etaGrad comes back fold-damped for the
                // shading normal below.
                float2 cellWorld = _GridExtent.xy * texel;
                float2 etaGrad;
                world.xz += WaveChopOffset(
                    hydro.w, leftHeight, rightHeight, backHeight, frontHeight,
                    cellWorld, remapWeight, etaGrad);

                // Hard slope cap for shading only. The curvature damping above
                // reacts to the shock's own second derivative, which is noisy
                // right where it matters most — a heightfield can only ever
                // tilt, never truly invert past vertical the way an overturning
                // face does, so as the real slope climbs toward that limit the
                // damping term can flicker between barely-active and fully-
                // active frame to frame. Clamp the shading slope unconditionally
                // instead of trusting that heuristic to always catch it: this
                // bounds normal.y away from zero no matter how the gradient
                // swings, so Fresnel can never flash full sky reflection.
                float2 normalGrad = etaGrad;
                // The remap compresses the face along z, so the shading slope
                // steepens by the same factor; the wall may shade near-vertical.
                normalGrad.y *= remapSlopeGain;
                float slopeMag = length(normalGrad);
                float maxShadingSlope = lerp(1.8, 6.0, remapWeight);
                normalGrad *= min(1.0, maxShadingSlope / max(slopeMag, 1e-5));

                output.positionCS = TransformWorldToHClip(world);
                output.uv = simulationUV;
                output.normalWS = normalize(float3(-normalGrad.x, 1.0, -normalGrad.y));
                output.positionWS = world;
                // Foam gate from the bilinear breaker mask (0 none, 0.5 onset,
                // 1 active..bore), never the phase enum: a per-cell 0/1 gate
                // checkerboards wherever bore and dissipated cells interleave,
                // and interpolating the enum fabricates breaking mid-values.
                float breakerFoamGate = smoothstep(0.25, 0.9, breakerSmooth.x);
                output.waveData = float4(hydro.w, max(hydro.x, 0.01), roller, breakerFoamGate);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                float3 normal = normalize(input.normalWS);
                float3 lightDir = normalize(float3(-0.35, 0.85, -0.3));
                float3 halfVector = normalize(lightDir + viewDir);

                float eta = input.waveData.x;
                float depth = input.waveData.y;
                float roller = input.waveData.z;
                float breakerFoamGate = input.waveData.w;

                // 1. Optical Depth (Beer-Lambert Absorption)
                // Red & yellow wavelengths absorb fast in deep water; green/blue penetrate.
                float depthAbsorption = saturate(1.0 - exp(-depth * 0.28));
                float3 deepWater = _WaterColor.rgb;
                float3 shallowWater = lerp(_WaterColor.rgb, _WaterShallowColor.rgb, saturate(eta * 0.6 + 0.3));
                float3 waterBase = lerp(shallowWater, deepWater, depthAbsorption);

                // 2. Subsurface Scattering (Forward Translucency & Crest Glow)
                // Light shines through the thin upper face and plunging lip towards the camera
                float3 sssLightDir = normalize(lightDir + normal * 0.45);
                float forwardScatter = pow(saturate(dot(-viewDir, sssLightDir)), _SSSPower);
                float wrapScatter = saturate((-dot(normal, lightDir) + 0.35) / 1.35);
                float crestThinness = saturate(eta * 0.85 + 0.25) * saturate(1.0 - normal.y * 0.55);
                float3 sssColor = _ScatterColor.rgb * (forwardScatter * 2.2 + wrapScatter * 0.6) * _SSSIntensity * crestThinness;

                // 3. Diffuse & Ambient Lighting
                float NdotL = saturate(dot(normal, lightDir));
                float3 skyAmbient = lerp(_SkyHorizonColor.rgb * 0.12, _SkyZenithColor.rgb * 0.28, saturate(normal.y * 0.5 + 0.5));
                float3 internalLuminance = waterBase * (NdotL * 0.6 + 0.4) + skyAmbient * waterBase + sssColor;

                // 4. Fresnel Reflection & Specular Glints
                float NdotV = saturate(dot(normal, viewDir));
                float fresnel = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                float3 reflectDir = reflect(-viewDir, normal);
                float3 skyReflection = lerp(_SkyHorizonColor.rgb, _SkyZenithColor.rgb, saturate(reflectDir.y * 0.7 + 0.3));

                float NdotH = saturate(dot(normal, halfVector));
                float specular = pow(NdotH, _Glossiness * 180.0 + 16.0) * (fresnel * 2.5 + 0.08);
                float3 specGlint = _SunColor.rgb * specular;

                float3 waterSurfaceColor = lerp(internalLuminance, skyReflection, fresnel) + specGlint;

                // 5. Foam & Aeration Whitewater
                float foamAmount = smoothstep(0.004, 0.065, roller);
                foamAmount = max(foamAmount, 0.35 * saturate(eta * 2.0) * breakerFoamGate);

                // Procedural cellular aeration noise for natural froth texture
                // Two incommensurate sin/cos lattices at different scales and
                // rotations: one reads as a checkerboard across the shelf.
                // Add slow _Time.y translation to create subtle, continuous
                // aeration motion instead of remaining locked to world space.
                float2 foamUV = input.positionWS.xz * 2.5 + _Time.y * float2(0.3, 0.4);
                float froth = sin(foamUV.x * 3.1 + foamUV.y * 1.9) * cos(foamUV.y * 3.7 - foamUV.x * 2.3 + _Time.y * 0.5);
                float2 foamUV2 = float2(input.positionWS.x * 0.83 - input.positionWS.z * 0.56, input.positionWS.x * 0.56 + input.positionWS.z * 0.83) * 1.7 - _Time.y * float2(0.5, 0.2);
                froth = 0.6 * froth + 0.7 * sin(foamUV2.x * 2.6 + 1.3) * cos(foamUV2.y * 1.7 - foamUV2.x * 0.9 + _Time.y * 0.6);
                float foamCoverage = saturate(foamAmount * 1.5 + froth * 0.18 * foamAmount);

                float3 finalColor = lerp(waterSurfaceColor, _FoamColor.rgb * (NdotL * 0.5 + 0.5), foamCoverage);

                // 6. Optional Simulation Wireframe
                if (_WireframeOpacity > 0.001)
                {
                    float2 cell = input.uv * (_GridSize.xy - 1.0);
                    float2 distanceToLine = abs(frac(cell + 0.5) - 0.5);
                    float2 aa = max(fwidth(cell), 1e-4);
                    float2 lineFactor = 1.0 - smoothstep(aa * 0.6, aa * 1.8, distanceToLine);
                    float wire = max(lineFactor.x, lineFactor.y);
                    float fade = saturate(1.2 - (aa.x + aa.y) * 0.8);
                    finalColor = lerp(finalColor, finalColor * 0.35, wire * fade * _WireframeOpacity);
                }

                if (_WaveLabNeon > 0.5)
                {
                    finalColor = NeonGrid(input.uv, input.normalWS, eta, roller, breakerFoamGate);
                }

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }
}
