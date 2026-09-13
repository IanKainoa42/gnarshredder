using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// CPU-side copy of the latest wave field, refreshed once per frame by
    /// <see cref="WaterQueryService.Refresh"/> so gameplay probes can sample
    /// synchronously without issuing a GPU readback per query. Data is one to
    /// two frames behind the live simulation.
    /// </summary>
    public sealed class WaveFieldCache
    {
        /// <summary>
        /// Flow velocity is flux/depth; near the wet/dry front depth approaches
        /// DryDepth (1 cm) and the raw division produces catapult velocities.
        /// Sampled velocity uses this depth floor and a physical speed cap.
        /// </summary>
        public const float VelocityDepthFloor = 0.2f;

        public const float MaxFlowSpeed = 8f;

        public const float MaxVerticalVelocity = 5f;

        private readonly WaveGridDescriptor _grid;
        private Vector4[] _hydrodynamics;
        private float[] _bathymetry;
        private Vector4[] _breakers;
        private float[] _rollers;
        private float[] _verticalVelocity;
        private float[] _previousEta;
        private float _previousSimTime = float.NaN;

        public WaveFieldCache(WaveGridDescriptor grid)
        {
            _grid = grid;
        }

        public bool HasData { get; private set; }

        public int Version { get; private set; }

        /// <summary>Simulation time the stored field was read at; NaN until
        /// the first store, or when the caller gave no time. Consumers that
        /// draw the present from this field lead by its age.</summary>
        public float SimTime => _previousSimTime;

        // Raw field access for systems that scan the whole grid (crest tracing);
        // per-cell Sample() calls would be needlessly heavy there. Read-only.
        /// <summary>
        /// Breaker phase as the solver packed it into <c>breakers.y</c>. The one
        /// place that decode lives, so a caller can reject a cell on the raw
        /// buffer without paying for a whole <see cref="Sample(Vector2)"/>.
        /// </summary>
        public static BreakerPhase DecodePhase(Vector4 breaker)
        {
            // Cast, not Mathf.RoundToInt: that routes through Math.Round(double)
            // and its banker's rounding, which costs more than everything else
            // in a full-grid scan put together. The solver writes whole phase
            // numbers, so the two agree on every value that can occur.
            return (BreakerPhase)Mathf.Clamp((int)(breaker.y + 0.5f), 0, (int)BreakerPhase.Dissipated);
        }

        /// <summary>
        /// The same four buffers as the <c>IReadOnlyList</c> properties, typed so
        /// a full-grid scan reads them without an interface call per cell. Reading
        /// 184,320 cells through the interface cost 5 of the 6 ms the lip
        /// extractor spent per sim tick.
        /// </summary>
        public ReadOnlySpan<Vector4> HydrodynamicsSpan => _hydrodynamics;

        public ReadOnlySpan<float> BathymetrySpan => _bathymetry;

        public ReadOnlySpan<Vector4> BreakersSpan => _breakers;

        public ReadOnlySpan<float> RollersSpan => _rollers;

        public IReadOnlyList<Vector4> Hydrodynamics => _hydrodynamics;

        public IReadOnlyList<Vector4> Breakers => _breakers;

        public IReadOnlyList<float> Rollers => _rollers;

        /// <summary>Still-water depth per cell, tide included.</summary>
        public IReadOnlyList<float> Bathymetry => _bathymetry;

        /// <param name="simTime">Simulation time of this field, used to derive the surface's
        /// vertical velocity between consecutive stores. NaN disables the derivative.</param>
        public void Store(Vector4[] hydrodynamics, float[] bathymetry, Vector4[] breakers, float[] rollers, float simTime = float.NaN)
        {
            if (hydrodynamics == null || bathymetry == null || breakers == null || rollers == null)
            {
                throw new ArgumentNullException(hydrodynamics == null ? nameof(hydrodynamics) : bathymetry == null ? nameof(bathymetry) : breakers == null ? nameof(breakers) : nameof(rollers));
            }

            if (hydrodynamics.Length < _grid.CellCount || bathymetry.Length < _grid.CellCount ||
                breakers.Length < _grid.CellCount || rollers.Length < _grid.CellCount)
            {
                throw new ArgumentException("Wave field arrays are smaller than the grid cell count.");
            }

            _verticalVelocity ??= new float[_grid.CellCount];
            _previousEta ??= new float[_grid.CellCount];
            var deltaTime = simTime - _previousSimTime;
            if (HasData && !float.IsNaN(simTime) && !float.IsNaN(_previousSimTime) && deltaTime > 1e-5f)
            {
                for (var index = 0; index < _grid.CellCount; index++)
                {
                    _verticalVelocity[index] = Mathf.Clamp(
                        (hydrodynamics[index].w - _previousEta[index]) / deltaTime,
                        -MaxVerticalVelocity,
                        MaxVerticalVelocity);
                }
            }
            else
            {
                Array.Clear(_verticalVelocity, 0, _verticalVelocity.Length);
            }

            for (var index = 0; index < _grid.CellCount; index++)
            {
                _previousEta[index] = hydrodynamics[index].w;
            }
            _previousSimTime = simTime;

            _hydrodynamics = hydrodynamics;
            _bathymetry = bathymetry;
            _breakers = breakers;
            _rollers = rollers;
            HasData = true;
            Version++;
        }

        public WaveSample Sample(Vector2 position)
        {
            if (!HasData)
            {
                return WaveSample.Invalid;
            }

            return Sample(_grid, position, _hydrodynamics, _bathymetry, _breakers, _rollers, _verticalVelocity);
        }

        public static WaveSample Sample(
            in WaveGridDescriptor grid,
            Vector2 position,
            IReadOnlyList<Vector4> hydrodynamics,
            IReadOnlyList<float> bathymetry,
            IReadOnlyList<Vector4> breakers,
            IReadOnlyList<float> rollers,
            IReadOnlyList<float> verticalVelocities = null)
        {
            if (!grid.Contains(position))
            {
                return WaveSample.Invalid;
            }

            var cell = grid.WorldToCell(position);
            var cellIndex = cell.y * grid.Width + cell.x;
            var hydro = hydrodynamics[cellIndex];
            var depth = Mathf.Max(hydro.x, GpuNearshoreSolver.DryDepth);
            var eta = hydro.w;
            var left = hydrodynamics[cell.y * grid.Width + Mathf.Max(cell.x - 1, 0)].w;
            var right = hydrodynamics[cell.y * grid.Width + Mathf.Min(cell.x + 1, grid.Width - 1)].w;
            var back = hydrodynamics[Mathf.Max(cell.y - 1, 0) * grid.Width + cell.x].w;
            var front = hydrodynamics[Mathf.Min(cell.y + 1, grid.Height - 1) * grid.Width + cell.x].w;
            var normal = new Vector3(
                -(right - left) / (2f * grid.CellSize.x),
                1f,
                -(front - back) / (2f * grid.CellSize.y)).normalized;

            var bathyLeft = bathymetry[cell.y * grid.Width + Mathf.Max(cell.x - 1, 0)];
            var bathyRight = bathymetry[cell.y * grid.Width + Mathf.Min(cell.x + 1, grid.Width - 1)];
            var bathyBack = bathymetry[Mathf.Max(cell.y - 1, 0) * grid.Width + cell.x];
            var bathyFront = bathymetry[Mathf.Min(cell.y + 1, grid.Height - 1) * grid.Width + cell.x];
            var bathymetryNormal = new Vector3(
                (bathyRight - bathyLeft) / (2f * grid.CellSize.x),
                1f,
                (bathyFront - bathyBack) / (2f * grid.CellSize.y)).normalized;

            var breaker = breakers[cellIndex];
            var phase = DecodePhase(breaker);
            var direction = new Vector2(breaker.z, breaker.w);
            var velocity = new Vector2(hydro.y, hydro.z) / Mathf.Max(depth, VelocityDepthFloor);
            if (velocity.sqrMagnitude > MaxFlowSpeed * MaxFlowSpeed)
            {
                velocity = velocity.normalized * MaxFlowSpeed;
            }

            return new WaveSample(
                true,
                eta,
                normal,
                velocity,
                verticalVelocities == null ? 0f : verticalVelocities[cellIndex],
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
}
