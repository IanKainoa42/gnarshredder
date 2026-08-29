using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    public sealed class WaterQueryService
    {
        private readonly WaveGridDescriptor _grid;
        private readonly WaveFieldSnapshot _snapshot;

        public WaterQueryService(WaveGridDescriptor grid, WaveFieldSnapshot snapshot)
        {
            _grid = grid;
            _snapshot = snapshot;
        }

        public void RequestSamples(IReadOnlyList<Vector2> positions, Action<IReadOnlyList<WaveSample>> callback)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            var copiedPositions = new Vector2[positions.Count];
            for (var index = 0; index < positions.Count; index++)
            {
                copiedPositions[index] = positions[index];
            }

            var samples = new WaveSample[copiedPositions.Length];
            if (!_snapshot.IsValid)
            {
                FillInvalid(samples);
                callback(samples);
                return;
            }

            AsyncGPUReadback.Request(_snapshot.Hydrodynamics, 0, request =>
            {
                if (request.hasError || !_snapshot.IsValid)
                {
                    FillInvalid(samples);
                    callback(samples);
                    return;
                }

                var hydrodynamics = request.GetData<Vector4>().ToArray();
                AsyncGPUReadback.Request(_snapshot.Bathymetry, 0, bathymetryRequest =>
                {
                    if (bathymetryRequest.hasError || !_snapshot.IsValid || _snapshot.BreakerState == null)
                    {
                        FillInvalid(samples);
                        callback(samples);
                        return;
                    }

                    var bathymetry = bathymetryRequest.GetData<float>().ToArray();
                    AsyncGPUReadback.Request(_snapshot.BreakerState, 0, breakerRequest =>
                    {
                        if (breakerRequest.hasError || !_snapshot.IsValid || _snapshot.RollerEnergy == null)
                        {
                            FillInvalid(samples);
                            callback(samples);
                            return;
                        }

                        var breakers = breakerRequest.GetData<Vector4>().ToArray();
                        AsyncGPUReadback.Request(_snapshot.RollerEnergy, 0, rollerRequest =>
                        {
                            if (rollerRequest.hasError)
                            {
                                FillInvalid(samples);
                                callback(samples);
                                return;
                            }

                            var rollers = rollerRequest.GetData<float>().ToArray();
                            PopulateSamples(copiedPositions, hydrodynamics, bathymetry, breakers, rollers, samples);
                            callback(samples);
                        });
                    });
                });
            });
        }

        private void PopulateSamples(
            IReadOnlyList<Vector2> positions,
            IReadOnlyList<Vector4> hydrodynamics,
            IReadOnlyList<float> bathymetry,
            IReadOnlyList<Vector4> breakers,
            IReadOnlyList<float> rollers,
            IList<WaveSample> destination)
        {
            for (var index = 0; index < positions.Count; index++)
            {
                var position = positions[index];
                if (!_grid.Contains(position))
                {
                    destination[index] = WaveSample.Invalid;
                    continue;
                }

                var cell = _grid.WorldToCell(position);
                var cellIndex = cell.y * _grid.Width + cell.x;
                var hydro = hydrodynamics[cellIndex];
                var depth = Mathf.Max(hydro.x, GpuNearshoreSolver.DryDepth);
                var eta = hydro.w;
                var left = hydrodynamics[cell.y * _grid.Width + Mathf.Max(cell.x - 1, 0)].w;
                var right = hydrodynamics[cell.y * _grid.Width + Mathf.Min(cell.x + 1, _grid.Width - 1)].w;
                var back = hydrodynamics[Mathf.Max(cell.y - 1, 0) * _grid.Width + cell.x].w;
                var front = hydrodynamics[Mathf.Min(cell.y + 1, _grid.Height - 1) * _grid.Width + cell.x].w;
                var normal = new Vector3(
                    -(right - left) / (2f * _grid.CellSize.x),
                    1f,
                    -(front - back) / (2f * _grid.CellSize.y)).normalized;

                var bathyLeft = bathymetry[cell.y * _grid.Width + Mathf.Max(cell.x - 1, 0)];
                var bathyRight = bathymetry[cell.y * _grid.Width + Mathf.Min(cell.x + 1, _grid.Width - 1)];
                var bathyBack = bathymetry[Mathf.Max(cell.y - 1, 0) * _grid.Width + cell.x];
                var bathyFront = bathymetry[Mathf.Min(cell.y + 1, _grid.Height - 1) * _grid.Width + cell.x];
                var bathymetryNormal = new Vector3(
                    (bathyRight - bathyLeft) / (2f * _grid.CellSize.x),
                    1f,
                    (bathyFront - bathyBack) / (2f * _grid.CellSize.y)).normalized;

                var breaker = breakers[cellIndex];
                var phase = (BreakerPhase)Mathf.Clamp(Mathf.RoundToInt(breaker.y), 0, (int)BreakerPhase.Dissipated);
                var direction = new Vector2(breaker.z, breaker.w);
                destination[index] = new WaveSample(
                    true,
                    eta,
                    normal,
                    new Vector2(hydro.y, hydro.z) / depth,
                    0f,
                    Vector3.zero,
                    depth,
                    bathymetryNormal,
                    phase,
                    direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.up,
                    Mathf.Max(0f, rollers[cellIndex]),
                    false,
                    Vector3.zero);
            }
        }

        private static void FillInvalid(IList<WaveSample> samples)
        {
            for (var index = 0; index < samples.Count; index++)
            {
                samples[index] = WaveSample.Invalid;
            }
        }
    }
}
