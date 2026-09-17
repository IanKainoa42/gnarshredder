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
        private readonly int _filterXKernel;
        private readonly int _filterZKernel;
        /// <summary>Defect corrections against the full dispersion operator
        /// per solve. One is 36% of the tick on the Mac (2.4 of 6.6 ms,
        /// 2026-09-03) and was kept because the oblique splitting error
        /// without it was not acceptable.</summary>
        public const int DefaultDispersionCorrections = 1;
        /// <summary>Madsen-Sorensen enhancement B of the dispersion operator:
        /// (1 - (1/3 + B) d^2 lap) a = -g grad(eta - B d^2 lap eta). B = 0 is
        /// Peregrine, whose restoring force on a wave at kd > 2 falls
        /// towards zero: short oblique modes on a flat 7 m basin grew from
        /// round-off by e every 15 s and filled the pool with 3-8 m chop
        /// after two minutes (2026-09-04). B = 1/15 keeps the force above
        /// 20% of hydrostatic and tracks Airy's celerity to kd ~ 3.</summary>
        public const float DefaultDispersionEnhancement = 1f / 15f;
        /// <summary>Shoreward rows damped by default: 5 m at the app's cell
        /// size, on the dry beach. A wet far end needs about a wavelength.</summary>
        public const int DefaultSpongeCells = 16;
        private const int LineThreads = 64;
        /// <summary>Blocks per grid line in the partitioned dispersion line
        /// solve. One thread per whole line left the GPU latency-bound: the
        /// 48 line sweeps a tick were three quarters of the iPad's 19 ms tick
        /// at 384x480 (2026-09-04). The result is the same solution up to
        /// round-off; on the Mac Studio at 384x480 the tick went 9.2 ms
        /// (whole lines) to 4.5 (8 blocks) and 4.1 (16 blocks), against 1.8
        /// with no dispersion at all (2026-09-05).</summary>
        public const int DefaultDispersionSegments = 16;
        /// <summary>Generalised-minmod limiter parameter of the second-order
        /// reconstruction: 1 is minmod (most diffusive), 2 monotonized central.</summary>
        public const float DefaultLimiterTheta = 1.3f;
        /// <summary>MAX_SEGMENTS in WaveSolver.compute.</summary>
        public const int MaxDispersionSegments = 16;
        private readonly int _dispersionInitializeKernel;
        private readonly int _dispersionBlockForwardZKernel;
        private readonly int _dispersionBlockBackwardZKernel;
        private readonly int _dispersionCombineZKernel;
        private readonly int _dispersionBlockForwardXKernel;
        private readonly int _dispersionBlockBackwardXKernel;
        private readonly int _dispersionCombineXKernel;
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
            BreakerParameters? breakerParameters = null,
            int spongeCells = DefaultSpongeCells,
            int sideSpongeCells = 0,
            Vector2Int sideSpongeStartRows = default,
            int dispersionCorrections = DefaultDispersionCorrections,
            bool dispersion = true,
            float dispersionEnhancement = DefaultDispersionEnhancement,
            int dispersionSegments = DefaultDispersionSegments,
            bool firstOrder = false,
            float limiterTheta = DefaultLimiterTheta,
            float filterStrength = 0f)
        {
            if (float.IsNaN(limiterTheta) || limiterTheta < 1f || limiterTheta > 2f)
            {
                throw new ArgumentOutOfRangeException(nameof(limiterTheta));
            }
            LimiterTheta = limiterTheta;
            if (float.IsNaN(filterStrength) || filterStrength < 0f || filterStrength > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(filterStrength));
            }
            FilterStrength = filterStrength;
            if (dispersionSegments < 1 || dispersionSegments > MaxDispersionSegments)
            {
                throw new ArgumentOutOfRangeException(nameof(dispersionSegments));
            }
            DispersionSegments = dispersionSegments;
            FirstOrder = firstOrder;
            if (float.IsNaN(dispersionEnhancement) || dispersionEnhancement < 0f || dispersionEnhancement > 0.5f)
            {
                throw new ArgumentOutOfRangeException(nameof(dispersionEnhancement));
            }
            DispersionEnhancement = dispersionEnhancement;
            if (dispersionCorrections < 0 || dispersionCorrections > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(dispersionCorrections));
            }
            DispersionCorrections = dispersionCorrections;
            Dispersion = dispersion;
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

            if (spongeCells < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(spongeCells));
            }

            SpongeCells = Mathf.Min(spongeCells, grid.Height - 1);
            if (sideSpongeCells < 0 || sideSpongeCells * 2 >= grid.Width)
            {
                throw new ArgumentOutOfRangeException(nameof(sideSpongeCells));
            }

            if (sideSpongeStartRows.x < 0 || sideSpongeStartRows.x >= grid.Height ||
                sideSpongeStartRows.y < 0 || sideSpongeStartRows.y >= grid.Height)
            {
                throw new ArgumentOutOfRangeException(nameof(sideSpongeStartRows));
            }

            SideSpongeCells = sideSpongeCells;
            SideSpongeStartRows = sideSpongeStartRows;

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
            _filterXKernel = _compute.FindKernel("FilterX");
            _filterZKernel = _compute.FindKernel("FilterZ");
            _dispersionInitializeKernel = _compute.FindKernel("DispersionInitialize");
            _dispersionBlockForwardZKernel = _compute.FindKernel("DispersionBlockForwardZ");
            _dispersionBlockBackwardZKernel = _compute.FindKernel("DispersionBlockBackwardZ");
            _dispersionCombineZKernel = _compute.FindKernel("DispersionCombineZ");
            _dispersionBlockForwardXKernel = _compute.FindKernel("DispersionBlockForwardX");
            _dispersionBlockBackwardXKernel = _compute.FindKernel("DispersionBlockBackwardX");
            _dispersionCombineXKernel = _compute.FindKernel("DispersionCombineX");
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
        /// <summary>Diagnostics: the limited slopes are dropped everywhere,
        /// giving the first-order fluxes the Sep 1-2 builds shipped.</summary>
        public bool FirstOrder { get; }
        /// <summary>See <see cref="DefaultLimiterTheta"/>.</summary>
        public float LimiterTheta { get; }
        /// <summary>Fourth-order Shapiro filter strength applied to eta and
        /// momentum after every substep (0 off, 1 removes the two-cell wave
        /// in one pass); conservative, see FilterLine in WaveSolver.compute.</summary>
        public float FilterStrength { get; }
        /// <summary>CPU milliseconds the last <see cref="Step"/> spent inside
        /// the synchronous fault readback: the GPU queue draining, which on a
        /// device includes whatever rendering was still in flight. Diagnostics.</summary>
        public float LastReadbackMilliseconds { get; private set; }

        /// <summary>Shoreward rows the sponge damps; see <see cref="DefaultSpongeCells"/>.</summary>
        public int SpongeCells { get; }

        /// <summary>Columns each side wall absorbs over; 0 keeps both walls
        /// reflective. The walls reflect everything a peeling ledge sends
        /// alongshore, and with nothing to absorb it the reef zone ran 25-30%
        /// of its kinetic energy alongshore with 2x the surface variance
        /// against the walls (2026-09-04).</summary>
        public int SideSpongeCells { get; }

        /// <summary>First absorbed row at the -x (x) and +x (y) walls. A band
        /// along the deep run absorbs the incident wave at the wall too, and
        /// the deficit diffracts inward; starting each band where its own
        /// wall shoals (<see cref="SideShoalingRows"/>) keeps the incident wave
        /// full width up to the reef.</summary>
        public Vector2Int SideSpongeStartRows { get; }
        /// <summary>Defect corrections per dispersion solve; see
        /// <see cref="DefaultDispersionCorrections"/>.</summary>
        public int DispersionCorrections { get; }
        /// <summary>False runs the non-dispersive shallow-water stage only.
        /// Diagnostics use it to separate the dispersion solve from the
        /// flux scheme; the app always keeps it on.</summary>
        public bool Dispersion { get; }
        /// <summary>See <see cref="DefaultDispersionEnhancement"/>.</summary>
        public float DispersionEnhancement { get; }
        /// <summary>See <see cref="DefaultDispersionSegments"/>.</summary>
        public int DispersionSegments { get; }

        /// <summary>Blocks a line of the given length is split into: the
        /// configured count, fewer on short lines so every block keeps at
        /// least two cells beside its interface.</summary>
        public static int SegmentsForLine(int cellCount, int segments)
        {
            return Mathf.Clamp((cellCount + 1) / 3, 1, segments);
        }

        public static float PredictedDispersivePhaseSpeed(float period, float depth)
        {
            var waveNumber = DispersionRelation.SolveWaveNumber(period, depth);
            return Mathf.Sqrt(
                DispersionRelation.Gravity * depth /
                (1f + waveNumber * waveNumber * depth * depth / 3f));
        }

        public static float SpongeWeightAtRow(int row, int height, int spongeCells = DefaultSpongeCells)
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

        /// <summary>Side-absorber weight of a column, 0 at the band's inner
        /// edge rising to 1 at the wall; the CPU mirror of the Sponge kernel.</summary>
        public static float SideSpongeWeightAtColumn(int column, int width, int sideSpongeCells)
        {
            if (width < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(width));
            }

            if ((uint)column >= (uint)width)
            {
                throw new ArgumentOutOfRangeException(nameof(column));
            }

            if (sideSpongeCells <= 0)
            {
                return 0f;
            }

            var distance = Mathf.Min(column, width - 1 - column);
            if (distance >= sideSpongeCells)
            {
                return 0f;
            }

            var normalized = (sideSpongeCells - distance) / (float)sideSpongeCells;
            return 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(normalized));
        }

        /// <summary>First row at each wall column whose still depth sits
        /// below the offshore depth: where the side absorbers can begin
        /// without eating into the plane incident wave. A wall that never
        /// shoals gets the last row, so its band is empty.</summary>
        public static Vector2Int SideShoalingRows(BathymetryField bathymetry, float offshoreDepth)
        {
            if (bathymetry == null)
            {
                throw new ArgumentNullException(nameof(bathymetry));
            }

            var grid = bathymetry.Grid;
            var threshold = offshoreDepth - 0.05f;
            var rows = new Vector2Int(grid.Height - 1, grid.Height - 1);
            for (var row = 0; row < grid.Height; row++)
            {
                if (rows.x == grid.Height - 1 && bathymetry.DepthAt(0, row) < threshold)
                {
                    rows.x = row;
                }

                if (rows.y == grid.Height - 1 && bathymetry.DepthAt(grid.Width - 1, row) < threshold)
                {
                    rows.y = row;
                }
            }

            return rows;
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
                DispatchFilter();
                _breakerSystem?.Step(_state.Next, substepDeltaTime);
                _state.Swap();
            }

            // One synchronous readback per public tick, not per substep: the
            // next tick's substep count only ever used the last substep's
            // maximum speed, and a fault anywhere in the tick still stops
            // before anything is published. Each GetData drains the GPU
            // queue, and three per tick cost 10% on the Mac (2026-09-03).
            if (!ReduceFaultAndMaximumSpeed())
            {
                return false;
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

        /// <summary>A snapshot sized for this solver's grid, empty until
        /// <see cref="Capture"/>.</summary>
        public GpuWaveStateSnapshot CreateSnapshot()
        {
            ThrowIfDisposed();
            return new GpuWaveStateSnapshot(_grid);
        }

        /// <summary>Copies the whole inter-tick state into
        /// <paramref name="snapshot"/>. Call between public ticks only.</summary>
        public void Capture(GpuWaveStateSnapshot snapshot)
        {
            ThrowIfDisposed();
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (snapshot.Grid.Width != _grid.Width || snapshot.Grid.Height != _grid.Height)
            {
                throw new ArgumentException("Snapshot grid does not match the solver grid.", nameof(snapshot));
            }

            snapshot.Capture(_state, Tick, _lastMaximumSpeed, LastSubstepCount);
        }

        /// <summary>Puts the solver back exactly where <paramref name="snapshot"/>
        /// was taken. Stepping on from here reproduces the original run tick
        /// for tick on the same device: the tick sets the wave maker's time,
        /// the stored CFL speed sets the substep count, and nothing else
        /// survives a tick. A fault is cleared — the snapshot predates it.</summary>
        public void Restore(GpuWaveStateSnapshot snapshot)
        {
            ThrowIfDisposed();
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (snapshot.Grid.Width != _grid.Width || snapshot.Grid.Height != _grid.Height)
            {
                throw new ArgumentException("Snapshot grid does not match the solver grid.", nameof(snapshot));
            }

            _state.SelectStateA();
            snapshot.RestoreInto(_state);
            Tick = snapshot.Tick;
            _lastMaximumSpeed = snapshot.MaximumSpeed;
            LastSubstepCount = snapshot.LastSubstepCount;
            Fault = SolverFault.None;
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
            _compute.SetInt("_SpongeCells", SpongeCells);
            _compute.SetInt("_FirstOrder", FirstOrder ? 1 : 0);
            _compute.SetFloat("_LimiterTheta", LimiterTheta);
            _compute.SetFloat("_FilterStrength", FilterStrength);
            _compute.SetFloat("_SpongeStrength", 2.5f);
            _compute.SetInt("_SideSpongeCells", SideSpongeCells);
            _compute.SetInts("_SideSpongeStartRows", SideSpongeStartRows.x, SideSpongeStartRows.y);
            _compute.SetFloat("_DispersionEnhancement", DispersionEnhancement);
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
            if (Dispersion)
            {
                DispatchDispersion(read, write, deltaTime);
            }
            DispatchSponge(write, deltaTime);
        }

        private void DispatchFilter()
        {
            if (FilterStrength <= 0f)
            {
                return;
            }

            DispatchFilterPass(_filterXKernel, _state.Next, _state.StateScratch);
            DispatchFilterPass(_filterZKernel, _state.StateScratch, _state.Next);
        }

        private void DispatchFilterPass(int kernel, RenderTexture read, RenderTexture write)
        {
            _compute.SetTexture(kernel, "_StateRead", read);
            _compute.SetTexture(kernel, "_StateWrite", write);
            _compute.SetTexture(kernel, "_Bathymetry", _state.Bathymetry);
            DispatchGrid(kernel, _grid.Width, _grid.Height);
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
            _compute.SetTexture(_dispersionInitializeKernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(_dispersionInitializeKernel, "_BreakerState", _state.BreakerState);
            _compute.SetTexture(_dispersionInitializeKernel, "_AccelerationRhs", _state.AccelerationRhs);
            _compute.SetTexture(_dispersionInitializeKernel, "_AccelerationRead", _state.AccelerationA);
            _compute.SetBuffer(_dispersionInitializeKernel, "_BoundarySamples", _boundaryBuffer);
            DispatchGrid(_dispersionInitializeKernel, _grid.Width, _grid.Height);

            // Factorised solve (exact along z, then along x), then defect
            // corrections against the full operator. Point Jacobi could not
            // converge here: alpha/dx^2 is O(100) on the production grid.
            var current = _state.AccelerationB;
            var scratch = _state.AccelerationA;
            SolveDispersionLines(_state.AccelerationRhs, null, scratch, current);
            for (var correction = 0; correction < DispersionCorrections; correction++)
            {
                _compute.SetTexture(_dispersionResidualKernel, "_Bathymetry", _state.Bathymetry);
                _compute.SetTexture(_dispersionResidualKernel, "_BreakerState", _state.BreakerState);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationRhs", _state.AccelerationRhs);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationBase", current);
                _compute.SetTexture(_dispersionResidualKernel, "_AccelerationWrite", scratch);
                DispatchGrid(_dispersionResidualKernel, _grid.Width, _grid.Height);
                SolveDispersionLines(scratch, current, scratch, scratch);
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
        /// Intermediate may alias source or destination: each pass is its own
        /// dispatch and only ever reads textures written by an earlier one.
        /// </summary>
        private void SolveDispersionLines(RenderTexture source, RenderTexture baseField, RenderTexture intermediate, RenderTexture destination)
        {
            DispatchLinePass(_dispersionBlockForwardZKernel, source, null, null, _grid.Width, _grid.Height);
            DispatchLinePass(_dispersionBlockBackwardZKernel, null, null, null, _grid.Width, _grid.Height);
            DispatchLinePass(_dispersionCombineZKernel, null, null, intermediate, _grid.Width, _grid.Height);
            DispatchLinePass(_dispersionBlockForwardXKernel, intermediate, null, null, _grid.Height, _grid.Width);
            DispatchLinePass(_dispersionBlockBackwardXKernel, null, null, null, _grid.Height, _grid.Width);
            DispatchLinePass(_dispersionCombineXKernel, null, baseField, destination, _grid.Height, _grid.Width);
        }

        private void DispatchLinePass(int kernel, RenderTexture read, RenderTexture baseField, RenderTexture write, int lineCount, int lineLength)
        {
            var segments = SegmentsForLine(lineLength, DispersionSegments);
            _compute.SetInt("_DispersionSegments", segments);
            _compute.SetTexture(kernel, "_Bathymetry", _state.Bathymetry);
            _compute.SetTexture(kernel, "_BreakerState", _state.BreakerState);
            _compute.SetTexture(kernel, "_AccelerationSweep", _state.AccelerationSweep);
            _compute.SetTexture(kernel, "_AccelerationSweep2", _state.AccelerationSweep2);
            _compute.SetTexture(kernel, "_AccelerationRead", read != null ? read : _state.AccelerationRhs);
            _compute.SetTexture(kernel, "_AccelerationWrite", write != null ? write : _state.AccelerationA);
            _compute.SetTexture(kernel, "_AccelerationBase", baseField != null ? baseField : _state.AccelerationRhs);
            _compute.SetFloat("_AccelerationBaseScale", baseField != null ? 1f : 0f);
            var threads = lineCount * segments;
            _compute.Dispatch(kernel, (threads + LineThreads - 1) / LineThreads, 1, 1);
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
            var readbackStopwatch = System.Diagnostics.Stopwatch.StartNew();
            _state.FaultBuffer.GetData(_faultReadback);
            LastReadbackMilliseconds = (float)readbackStopwatch.Elapsed.TotalMilliseconds;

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
