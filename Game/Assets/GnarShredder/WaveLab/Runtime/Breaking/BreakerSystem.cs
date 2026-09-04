using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class BreakerSystem
    {
        public const float RollerHalfLife = 1.5f;

        private readonly WaveGridDescriptor _grid;
        private readonly GpuWaveState _state;
        private readonly ComputeShader _compute;
        private readonly BreakerParameters _parameters;
        private readonly int _resetKernel;
        private readonly int _detectKernel;
        private readonly int _dilateKernel;
        private readonly int _advanceKernel;

        public BreakerSystem(
            WaveGridDescriptor grid,
            GpuWaveState state,
            ComputeShader compute,
            BreakerParameters? parameters = null)
        {
            _grid = grid;
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _compute = compute ?? throw new ArgumentNullException(nameof(compute));
            _parameters = parameters ?? BreakerParameters.Default;
            _resetKernel = _compute.FindKernel("Reset");
            _detectKernel = _compute.FindKernel("Detect");
            _dilateKernel = _compute.FindKernel("Dilate");
            _advanceKernel = _compute.FindKernel("Advance");

            _compute.SetInts("_GridSize", grid.Width, grid.Height);
            _compute.SetVector("_CellSize", new Vector4(grid.CellSize.x, grid.CellSize.y, 0f, 0f));
            _compute.SetVector("_OnsetParameters", new Vector4(
                _parameters.OnsetRatio,
                _parameters.OnsetSlope,
                _parameters.OnsetFroude,
                _parameters.OnsetTicks));
            _compute.SetVector("_ExitParameters", new Vector4(
                _parameters.ExitRatio,
                _parameters.ExitRollerEnergy,
                _parameters.ExitTicks,
                _parameters.RollerHalfLife));
            _compute.SetVector("_TimingParameters", new Vector4(
                _parameters.ActiveDuration,
                _parameters.CollapsingDuration,
                0.2f,
                0.1f));
        }

        public void Reset()
        {
            _compute.SetTexture(_resetKernel, "_ResetBreakerState", _state.BreakerState);
            _compute.SetTexture(_resetKernel, "_ResetBreakerHistory", _state.BreakerHistory);
            _compute.SetTexture(_resetKernel, "_ResetBreakerStateScratch", _state.BreakerStateScratch);
            _compute.SetTexture(_resetKernel, "_ResetBreakerHistoryScratch", _state.BreakerHistoryScratch);
            _compute.SetTexture(_resetKernel, "_ResetCandidateA", _state.BreakerCandidateA);
            _compute.SetTexture(_resetKernel, "_ResetCandidateB", _state.BreakerCandidateB);
            _compute.SetTexture(_resetKernel, "_ResetRollerEnergy", _state.RollerEnergy);
            _compute.SetTexture(_resetKernel, "_ResetRollerScratch", _state.RollerScratch);
            Dispatch(_resetKernel);
        }

        public void Step(RenderTexture hydrodynamics, float deltaTime)
        {
            if (hydrodynamics == null)
            {
                throw new ArgumentNullException(nameof(hydrodynamics));
            }

            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            }

            _compute.SetTexture(_detectKernel, "_Hydrodynamics", hydrodynamics);
            _compute.SetTexture(_detectKernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(_detectKernel, "_CandidateWrite", _state.BreakerCandidateA);
            Dispatch(_detectKernel);

            _compute.SetTexture(_dilateKernel, "_CandidateRead", _state.BreakerCandidateA);
            _compute.SetTexture(_dilateKernel, "_CandidateWrite", _state.BreakerCandidateB);
            Dispatch(_dilateKernel);

            _compute.SetFloat("_DeltaTime", deltaTime);
            _compute.SetTexture(_advanceKernel, "_Hydrodynamics", hydrodynamics);
            _compute.SetTexture(_advanceKernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(_advanceKernel, "_CandidateRead", _state.BreakerCandidateB);
            _compute.SetTexture(_advanceKernel, "_BreakerStateRead", _state.BreakerState);
            _compute.SetTexture(_advanceKernel, "_BreakerHistoryRead", _state.BreakerHistory);
            _compute.SetTexture(_advanceKernel, "_RollerEnergyRead", _state.RollerEnergy);
            _compute.SetTexture(_advanceKernel, "_BreakerStateWrite", _state.BreakerStateScratch);
            _compute.SetTexture(_advanceKernel, "_BreakerHistoryWrite", _state.BreakerHistoryScratch);
            _compute.SetTexture(_advanceKernel, "_RollerEnergyWrite", _state.RollerScratch);
            Dispatch(_advanceKernel);

            Graphics.CopyTexture(_state.BreakerStateScratch, _state.BreakerState);
            Graphics.CopyTexture(_state.BreakerHistoryScratch, _state.BreakerHistory);
            Graphics.CopyTexture(_state.RollerScratch, _state.RollerEnergy);
        }

        private void Dispatch(int kernel)
        {
            _compute.Dispatch(kernel, DivideRoundUp(_grid.Width, 8), DivideRoundUp(_grid.Height, 8), 1);
        }

        private static int DivideRoundUp(int value, int divisor)
        {
            return (value + divisor - 1) / divisor;
        }

        public static bool[] DilateOnsetCandidates(bool[] candidates, int width, int height)
        {
            if (candidates == null)
            {
                throw new ArgumentNullException(nameof(candidates));
            }

            if (width <= 0 || height <= 0 || candidates.Length != checked(width * height))
            {
                throw new ArgumentException("Candidate dimensions do not match the supplied array.");
            }

            var result = (bool[])candidates.Clone();
            for (var z = 0; z < height; z++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (candidates[z * width + x])
                    {
                        continue;
                    }

                    // Gap fill only — mirrors the Dilate kernel in Breaker.compute:
                    // a non-candidate joins the front when flanked by at least two
                    // detected candidates, so lone candidates never grow outward.
                    var candidateNeighbors = 0;
                    for (var offsetZ = -1; offsetZ <= 1; offsetZ++)
                    {
                        for (var offsetX = -1; offsetX <= 1; offsetX++)
                        {
                            if (offsetX == 0 && offsetZ == 0)
                            {
                                continue;
                            }

                            var neighborX = x + offsetX;
                            var neighborZ = z + offsetZ;
                            if ((uint)neighborX < (uint)width &&
                                (uint)neighborZ < (uint)height &&
                                candidates[neighborZ * width + neighborX])
                            {
                                candidateNeighbors++;
                            }
                        }
                    }

                    result[z * width + x] = candidateNeighbors >= 2;
                }
            }

            return result;
        }

        public static float DecayRollerEnergy(float initialEnergy, float elapsedTime)
        {
            if (initialEnergy < 0f || elapsedTime < 0f ||
                float.IsNaN(initialEnergy) || float.IsInfinity(initialEnergy) ||
                float.IsNaN(elapsedTime) || float.IsInfinity(elapsedTime))
            {
                throw new ArgumentOutOfRangeException();
            }

            return initialEnergy * Mathf.Pow(0.5f, elapsedTime / RollerHalfLife);
        }
    }
}
