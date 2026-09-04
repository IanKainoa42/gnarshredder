using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class GpuNearshoreSolver : IDisposable
    {
        public const int MaximumSubsteps = 16;
        public const float CourantNumber = 0.45f;
        public const float DryDepth = 0.01f;

        private readonly WaveGridDescriptor _grid;
        private readonly BathymetryField _bathymetry;
        private readonly WaveMaker _waveMaker;
        private readonly ComputeShader _compute;
        private readonly GpuWaveState _state;
        private readonly GraphicsBuffer _boundaryBuffer;
        private readonly BreakerSystem _breakerSystem;
        private readonly Vector4[] _boundarySamples;
        private readonly float[] _initialDepths;
        private readonly uint[] _faultReadback = new uint[4];
        private readonly float _publicDeltaTime;
        private readonly float _maximumStillDepth;

        private readonly int _initializeKernel;
        private readonly int _boundaryKernel;
        private readonly int _fluxXKernel;
        private readonly int _fluxZKernel;
        private readonly int _updateKernel;
        private readonly int _averageStagesKernel;
        private const int DispersionCorrections = 1;
        private const int LineThreads = 64;
        private readonly int _dispersionInitializeKernel;
        private readonly int _dispersionForwardZKernel;
        private readonly int _dispersionBackwardZKernel;
        private readonly int _dispersionForwardXKernel;
        private readonly int _dispersionBackwardXKernel;
        private readonly int _dispersionResidualKernel;
        private readonly int _applyDispersionKernel;
        private readonly int _spongeKernel;
        private readonly int _faultReduceKernel;

        private float _lastMaximumSpeed;
        private bool _disposed;

        public GpuNearshoreSolver(
            WaveGridDescriptor grid,
            BathymetryField bathymetry,
            WaveSimulationSettings settings,
            WaveMaker waveMaker,
            ComputeShader computeShader,
            float publicDeltaTime,
            ComputeShader breakerShader = null,
            BreakerParameters? breakerParameters = null)
        {
            if (bathymetry == null)
            {
                throw new ArgumentNullException(nameof(bathymetry));
            }

            if (computeShader == null)
            {
                throw new ArgumentNullException(nameof(computeShader));
            }

            if (bathymetry.Grid.Width != grid.Width || bathymetry.Grid.Height != grid.Height)
            {
                throw new ArgumentException("Bathymetry and solver grids must match.", nameof(bathymetry));
            }

            if (publicDeltaTime <= 0f || float.IsNaN(publicDeltaTime) || float.IsInfinity(publicDeltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(publicDeltaTime));
            }

            _grid = grid;
            _bathymetry = bathymetry;
            _waveMaker = waveMaker;
            _compute = computeShader;
            _publicDeltaTime = publicDeltaTime;
            Settings = settings.Validated();
            _initialDepths = bathymetry.CopyDepths();

            for (var index = 0; index < _initialDepths.Length; index++)
            {
                _maximumStillDepth = Mathf.Max(_maximumStillDepth, _initialDepths[index]);
            }

            _state = new GpuWaveState(grid);
            _boundaryBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, grid.Width, sizeof(float) * 4);
            _boundaryBuffer.name = "Wave Boundary Samples";
            _boundarySamples = new Vector4[grid.Width];
            if (breakerShader != null)
            {
                _breakerSystem = new BreakerSystem(grid, _state, breakerShader, breakerParameters);
            }

            _initializeKernel = _compute.FindKernel("Initialize");
            _boundaryKernel = _compute.FindKernel("Boundary");
            _fluxXKernel = _compute.FindKernel("FluxX");
            _fluxZKernel = _compute.FindKernel("FluxZ");
            _updateKernel = _compute.FindKernel("Update");
            _averageStagesKernel = _compute.FindKernel("AverageStages");
            _dispersionInitializeKernel = _compute.FindKernel("DispersionInitialize");
            _dispersionForwardZKernel = _compute.FindKernel("DispersionForwardZ");
            _dispersionBackwardZKernel = _compute.FindKernel("DispersionBackwardZ");
            _dispersionForwardXKernel = _compute.FindKernel("DispersionForwardX");
            _dispersionBackwardXKernel = _compute.FindKernel("DispersionBackwardX");
            _dispersionResidualKernel = _compute.FindKernel("DispersionResidual");
            _applyDispersionKernel = _compute.FindKernel("ApplyDispersion");
            _spongeKernel = _compute.FindKernel("Sponge");
            _faultReduceKernel = _compute.FindKernel("FaultReduce");

            BindConstants();
            Reset();
        }

        public WaveSimulationSettings Settings { get; }

        public long Tick { get; private set; }

        public SolverFault Fault { get; private set; }

        public WaveFieldSnapshot Snapshot => _state.Snapshot(Tick);

        public bool HasBreakerSystem => _breakerSystem != null;

        public int LastSubstepCount { get; private set; }

        public static float PredictedDispersivePhaseSpeed(float period, float depth)
        {
            var waveNumber = DispersionRelation.SolveWaveNumber(period, depth);
            return Mathf.Sqrt(
                DispersionRelation.Gravity * depth /
                (1f + waveNumber * waveNumber * depth * depth / 3f));
        }

        public static float SpongeWeightAtRow(int row, int height, int spongeCells = 16)
        {
            if (height < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(height));
            }

            if ((uint)row >= (uint)height)
            {
                throw new ArgumentOutOfRangeException(nameof(row));
            }

            var clampedCells = Mathf.Clamp(spongeCells, 1, height - 1);
            var shoreStart = Mathf.Max(height - clampedCells, 1);
            if (row < shoreStart)
            {
                return 0f;
            }

            var normalized = (row - shoreStart + 1f) / clampedCells;
            return 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(normalized));
        }

        public bool Step()
        {
            ThrowIfDisposed();
            if (Fault.HasFault)
            {
                return false;
            }

            var requiredSubsteps = RequiredSubsteps(_lastMaximumSpeed);
            if (requiredSubsteps > MaximumSubsteps)
            {
                Fault = new SolverFault(SolverFaultCode.StabilityLimit, -1, -1, requiredSubsteps);
                return false;
            }

            LastSubstepCount = Mathf.Max(1, requiredSubsteps);
            var substepDeltaTime = _publicDeltaTime / LastSubstepCount;
            for (var substep = 0; substep < LastSubstepCount; substep++)
            {
                // Heun (SSP-RK2): two forward-Euler stages of the whole
                // substep operator, averaged. Second-order fluxes need it;
                // forward Euler on them is unconditionally unstable.
                var simulationTime = Tick * (double)_publicDeltaTime + substep * (double)substepDeltaTime;
                DispatchBoundary(_state.Current, simulationTime);
                DispatchStage(_state.Current, _state.Next, substepDeltaTime);
                DispatchBoundary(_state.Next, simulationTime + substepDeltaTime);
                DispatchStage(_state.Next, _state.StateScratch, substepDeltaTime);
                DispatchAverageStages();
                _breakerSystem?.Step(_state.Next, substepDeltaTime);
                _state.Swap();

                if (!ReduceFaultAndMaximumSpeed())
                {
                    return false;
                }
            }

            Tick++;
            Graphics.CopyTexture(_state.Current, _state.PublishedState);
            return true;
        }

        public void Reset()
        {
            ThrowIfDisposed();
            Tick = 0;
            LastSubstepCount = 0;
            Fault = SolverFault.None;
            _state.SelectStateA();
            InitializeGpuState();
            _breakerSystem?.Reset();
            _lastMaximumSpeed = Mathf.Sqrt(DispersionRelation.Gravity * _maximumStillDepth);
            Graphics.CopyTexture(_state.Current, _state.PublishedState);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _boundaryBuffer.Dispose();
            _state.Dispose();
        }

        private void BindConstants()
        {
            _compute.SetInts("_GridSize", _grid.Width, _grid.Height);
            _compute.SetVector("_CellSize", new Vector4(_grid.CellSize.x, _grid.CellSize.y, 0f, 0f));
            _compute.SetFloat("_DryDepth", DryDepth);
            _compute.SetInt("_SpongeCells", Mathf.Min(16, _grid.Height - 1));
            _compute.SetFloat("_SpongeStrength", 2.5f);
            _compute.SetFloat(
                "_BoundaryTangentialScale",
                _waveMaker == null ? 0f : Mathf.Tan(_waveMaker.DirectionDegrees * Mathf.Deg2Rad));
            _compute.SetInt("_BoundaryEnabled", _waveMaker == null ? 0 : 1);
            _compute.SetFloat("_BoundaryDepthOverCelerity", _waveMaker == null ? 0f : _waveMaker.DepthOverPhaseSpeed);
        }

        private void InitializeGpuState()
        {
            using (var initialDepthBuffer = new GraphicsBuffer(
                       GraphicsBuffer.Target.Structured,
                       _initialDepths.Length,
                       sizeof(float)))
            {
                initialDepthBuffer.SetData(_initialDepths);
                _compute.SetBuffer(_initializeKernel, "_InitialDepths", initialDepthBuffer);
                _compute.SetTexture(_initializeKernel, "_StateRead", _state.StateA);
                _compute.SetTexture(_initializeKernel, "_StateWrite", _state.StateB);
                _compute.SetTexture(_initializeKernel, "_Bathymetry", _state.Bathymetry);
                _compute.SetTexture(_initializeKernel, "_AccelerationRhs", _state.AccelerationRhs);
                _compute.SetTexture(_initializeKernel, "_AccelerationRead", _state.AccelerationA);
                _compute.SetTexture(_initializeKernel, "_BreakerState", _state.BreakerState);
                _compute.SetTexture(_initializeKernel, "_RollerEnergy", _state.RollerEnergy);
                _compute.SetTexture(_initializeKernel, "_CrestState", _state.CrestState);
                DispatchGrid(_initializeKernel, _grid.Width, _grid.Height);
            }
        }

        private void DispatchBoundary(RenderTexture state, double simulationTime)
        {
            if (_waveMaker != null)
            {
                for (var x = 0; x < _grid.Width; x++)
                {
                    var alongshore = _grid.CellToWorld(x, 0).x;
                    var sample = _waveMaker.Sample(alongshore, simulationTime);
                    _boundarySamples[x] = new Vector4(sample.SurfaceElevation, sample.NormalVelocity, sample.NormalAcceleration, 0f);
                }

                _boundaryBuffer.SetData(_boundarySamples);
            }

            _compute.SetTexture(_boundaryKernel, "_StateRead", state);
            _compute.SetTexture(_boundaryKernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetBuffer(_boundaryKernel, "_BoundarySamples", _boundaryBuffer);
            _compute.Dispatch(_boundaryKernel, DivideRoundUp(_grid.Width, 64), 1, 1);
        }

        private void DispatchStage(RenderTexture read, RenderTexture write, float deltaTime)
        {
            DispatchFluxes(read);
            DispatchUpdate(read, write, deltaTime);
            DispatchDispersion(read, write, deltaTime);
            DispatchSponge(write, deltaTime);
        }

        private void DispatchAverageStages()
        {
            _compute.SetTexture(_averageStagesKernel, "_StateRead", _state.Current);
            _compute.SetTexture(_averageStagesKernel, "_StateStage", _state.StateScratch);
            _compute.SetTexture(_averageStagesKernel, "_StateWrite", _state.Next);
            _compute.SetTexture(_averageStagesKernel, "_Bathymetry", _state.Bathymetry);
            DispatchGrid(_averageStagesKernel, _grid.Width, _grid.Height);
        }

        private void DispatchFluxes(RenderTexture read)
        {
            _compute.SetTexture(_fluxXKernel, "_StateRead", read);
            _compute.SetTexture(_fluxXKernel, "_FluxX", _state.FluxX);
            DispatchGrid(_fluxXKernel, _grid.Width + 1, _grid.Height);

            _compute.SetTexture(_fluxZKernel, "_StateRead", read);
            _compute.SetTexture(_fluxZKernel, "_FluxZ", _state.FluxZ);
            DispatchGrid(_fluxZKernel, _grid.Width, _grid.Height + 1);
        }

        private void DispatchUpdate(RenderTexture read, RenderTexture write, float deltaTime)
        {
            _compute.SetFloat("_DeltaTime", deltaTime);
            _compute.SetTexture(_updateKernel, "_StateRead", read);
            _compute.SetTexture(_updateKernel, "_StateWrite", write);
            _compute.SetTexture(_updateKernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(_updateKernel, "_FluxX", _state.FluxX);
            _compute.SetTexture(_updateKernel, "_FluxZ", _state.FluxZ);
            DispatchGrid(_updateKernel, _grid.Width, _grid.Height);
        }

        private void DispatchDispersion(RenderTexture stageInput, RenderTexture write, float deltaTime)
        {
            _compute.SetFloat("_DeltaTime", deltaTime);
            _compute.SetTexture(_dispersionInitializeKernel, "_StateRead", stageInput);
            _compute.SetTexture(_dispersionInitializeKernel, "_StateWrite", write);
            _compute.SetTexture(_dispersionInitializeKernel, "_AccelerationRhs", _state.AccelerationRhs);
            _compute.SetTexture(_dispersionInitializeKernel, "_AccelerationRead", _state.AccelerationA);
            _compute.SetBuffer(_dispersionInitializeKernel, "_BoundarySamples", _boundaryBuffer);
            DispatchGrid(_dispersionInitializeKernel, _grid.Width, _grid.Height);

            // Factorised solve (exact along z, then along x), then defect
            // corrections against the full operator. Point Jacobi could not
            // converge here: alpha/dx^2 is O(100) on the production grid.
            var current = _state.AccelerationB;
            var scratch = _state.AccelerationA;
            SolveDispersionLines(stageInput, _state.AccelerationRhs, null, scratch, current);
            for (var correction = 0; correction < DispersionCorrections; correction++)
            {
                _compute.SetTexture(_dispersionResidualKernel, "_Bathymetry", _state.Bathymetry);
                _compute.SetTexture(_dispersionResidualKernel, "_BreakerState", _state.BreakerState);
                _compute.SetTexture(_dispersionResidualKernel, "_StateRead", stageInput);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationRhs", _state.AccelerationRhs);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationBase", current);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationWrite", scratch);
                DispatchGrid(_dispersionResidualKernel, _grid.Width, _grid.Height);
                SolveDispersionLines(stageInput, scratch, current, scratch, scratch);
                (current, scratch) = (scratch, current);
            }

            var read = current;
            _compute.SetTexture(_applyDispersionKernel, "_StateRead", stageInput);
            _compute.SetTexture(_applyDispersionKernel, "_StateWrite", write);
            _compute.SetTexture(_applyDispersionKernel, "_AccelerationRhs", _state.AccelerationRhs);
            _compute.SetTexture(_applyDispersionKernel, "_AccelerationRead", read);
            DispatchGrid(_applyDispersionKernel, _grid.Width, _grid.Height);
        }

        /// <summary>
        /// Solves (1 - alpha d_zz)(1 - alpha d_xx) a = source line by line.
        /// The result lands in destination, plus baseField when one is given.
        /// Intermediate may alias source or destination: each sweep is its own
        /// dispatch and only ever reads textures written by an earlier one.
        /// </summary>
        private void SolveDispersionLines(RenderTexture state, RenderTexture source, RenderTexture baseField, RenderTexture intermediate, RenderTexture destination)
        {
            DispatchSweep(_dispersionForwardZKernel, state, source, null, null, _grid.Width);
            DispatchSweep(_dispersionBackwardZKernel, state, null, null, intermediate, _grid.Width);
            DispatchSweep(_dispersionForwardXKernel, state, intermediate, null, null, _grid.Height);
            DispatchSweep(_dispersionBackwardXKernel, state, null, baseField, destination, _grid.Height);
        }

        private void DispatchSweep(int kernel, RenderTexture state, RenderTexture read, RenderTexture baseField, RenderTexture write, int lineCount)
        {
            _compute.SetTexture(kernel, "_StateRead", state);
            _compute.SetTexture(kernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(kernel, "_BreakerState", _state.BreakerState);
            _compute.SetTexture(kernel, "_AccelerationSweep", _state.AccelerationSweep);
            _compute.SetTexture(kernel, "_AccelerationRead", read != null ? read : _state.AccelerationRhs);
            _compute.SetTexture(kernel, "_AccelerationWrite", write != null ? write : _state.AccelerationA);
            _compute.SetTexture(kernel, "_AccelerationBase", baseField != null ? baseField : _state.AccelerationRhs);
            _compute.SetFloat("_AccelerationBaseScale", baseField != null ? 1f : 0f);
            _compute.Dispatch(kernel, (lineCount + LineThreads - 1) / LineThreads, 1, 1);
        }

        private void DispatchSponge(RenderTexture write, float deltaTime)
        {
            _compute.SetFloat("_DeltaTime", deltaTime);
            _compute.SetTexture(_spongeKernel, "_StateWrite", write);
            _compute.SetTexture(_spongeKernel, "_Bathymetry", _state.Bathymetry);
            DispatchGrid(_spongeKernel, _grid.Width, _grid.Height);
        }

        private bool ReduceFaultAndMaximumSpeed()
        {
            _faultReadback[0] = 0;
            _faultReadback[1] = 0;
            _faultReadback[2] = uint.MaxValue;
            _faultReadback[3] = uint.MaxValue;
            _state.FaultBuffer.SetData(_faultReadback);

            _compute.SetTexture(_faultReduceKernel, "_StateRead", _state.Current);
            _compute.SetBuffer(_faultReduceKernel, "_Fault", _state.FaultBuffer);
            DispatchGrid(_faultReduceKernel, _grid.Width, _grid.Height);
            _state.FaultBuffer.GetData(_faultReadback);

            if ((_faultReadback[0] & 1u) != 0u)
            {
                Fault = new SolverFault(
                    SolverFaultCode.NonFiniteState,
                    (int)_faultReadback[2],
                    (int)_faultReadback[3],
                    LastSubstepCount);
                return false;
            }

            if ((_faultReadback[0] & 2u) != 0u)
            {
                Fault = new SolverFault(
                    SolverFaultCode.NegativeDepth,
                    (int)_faultReadback[2],
                    (int)_faultReadback[3],
                    LastSubstepCount);
                return false;
            }

            _lastMaximumSpeed = BitConverter.Int32BitsToSingle((int)_faultReadback[1]);
            return true;
        }

        private int RequiredSubsteps(float maximumSpeed)
        {
            // Unsplit 2D update: the Courant budget is shared by both
            // directions (a shore-normal wave still carries +/-c across x).
            // Limited MUSCL with Heun stays TVD below 0.6 in 1D at theta 1.3;
            // 0.45 summed over x and z keeps the margin. Per-direction 0.45
            // (0.9 combined) was fine for the first-order scheme and blew the
            // second-order one up to H/d 2.75 offshore.
            var inverseCellSize = 1f / _grid.CellSize.x + 1f / _grid.CellSize.y;
            return Mathf.Max(1, Mathf.CeilToInt(maximumSpeed * _publicDeltaTime * inverseCellSize / CourantNumber));
        }

        private void DispatchGrid(int kernel, int width, int height)
        {
            _compute.Dispatch(kernel, DivideRoundUp(width, 8), DivideRoundUp(height, 8), 1);
        }

        private static int DivideRoundUp(int value, int divisor)
        {
            return (value + divisor - 1) / divisor;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GpuNearshoreSolver));
            }
        }
    }
}
