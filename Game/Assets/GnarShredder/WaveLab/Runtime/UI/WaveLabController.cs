using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaveLabController : MonoBehaviour
    {
        [Header("Simulation assets")]
        [SerializeField] private ComputeShader waveSolverShader;
        [SerializeField] private ComputeShader breakerShader;
        [SerializeField] private Material waterSurfaceMaterial;

        [Header("Grid")]
        [SerializeField] private int gridWidth = 96;
        [SerializeField] private int gridHeight = 192;
        [SerializeField] private Vector2 domainSize = new Vector2(30f, 60f);
        [SerializeField] private float fixedDeltaTime = 1f / 60f;

        [Header("Wave controls")]
        [SerializeField] private BathymetryPresetKind preset = BathymetryPresetKind.BeachBreak;
        [SerializeField] private float swellHeight = 0.8f;
        [SerializeField] private float swellPeriod = 8f;
        [SerializeField] private float directionDegrees;
        [SerializeField] private float tide;
        [SerializeField] private float groupInterval = 12f;
        [SerializeField] private float speed = 1f;

        private GpuNearshoreSolver _solver;
        private WaterSurfaceRenderer _renderer;
        private Material _runtimeMaterial;
        private GameObject _surfaceObject;
        private SimulationClock _clock;
        private bool _stepRequested;
        private bool _initialized;
        private SurfboardController _surfboard;

        public WaveLabController()
        {
            Metrics = new WaveMetrics();
        }

        public WaveMetrics Metrics { get; }

        public WaveLabHUD Hud { get; private set; }

        public WaveDiagnostics Diagnostics { get; private set; }

        public WaveLabCamera CameraRig { get; private set; }

        public GpuNearshoreSolver Solver => _solver;

        public WaveGridDescriptor Grid { get; private set; }

        public BathymetryPresetKind Preset => preset;

        public float SwellHeight => swellHeight;

        public float SwellPeriod => swellPeriod;

        public float DirectionDegrees => directionDegrees;

        public float Tide => tide;

        public float GroupInterval => groupInterval;

        public float Speed => speed;

        public bool IsPaused { get; private set; }

        public bool IsReady => _initialized && _solver != null;

        public SurfboardController Surfboard => _surfboard;

        public WaterQueryService CreateWaterQueryService()
        {
            return IsReady ? new WaterQueryService(Grid, _solver.Snapshot) : null;
        }

        public void Awake()
        {
            Hud = GetComponent<WaveLabHUD>() ?? gameObject.AddComponent<WaveLabHUD>();
            Diagnostics = GetComponent<WaveDiagnostics>() ?? gameObject.AddComponent<WaveDiagnostics>();
            CameraRig = FindFirstObjectByType<WaveLabCamera>();
            InitializeSimulation();
        }

        public void Update()
        {
            if (!_initialized || _solver == null)
            {
                return;
            }

            var frameStart = Time.realtimeSinceStartup;
            var tickCount = 0;
            if (_stepRequested)
            {
                tickCount = 1;
                _stepRequested = false;
                AdvanceOneTick();
            }
            else if (!IsPaused)
            {
                tickCount = _clock.Advance(Time.unscaledDeltaTime, speed);
                for (var tick = 0; tick < tickCount; tick++)
                {
                    if (!AdvanceSolverTick())
                    {
                        IsPaused = true;
                        break;
                    }
                }
            }

            Metrics.Record(_solver, _clock, (Time.realtimeSinceStartup - frameStart) * 1000f);
            _renderer?.Render(_solver.Snapshot, CameraRig == null ? null : CameraRig.Camera);
        }

        public void OnDestroy()
        {
            DisposeSimulation();
        }

        public void SetPreset(BathymetryPresetKind value)
        {
            if (preset == value)
            {
                return;
            }

            preset = value;
            ResetSimulation();
        }

        public void SetSwellHeight(float value)
        {
            swellHeight = Mathf.Clamp(value, WaveSimulationSettings.MinimumSwellHeight, WaveSimulationSettings.MaximumSwellHeight);
            ResetSimulation();
        }

        public void SetSwellPeriod(float value)
        {
            swellPeriod = Mathf.Clamp(value, WaveSimulationSettings.MinimumSwellPeriod, WaveSimulationSettings.MaximumSwellPeriod);
            ResetSimulation();
        }

        public void SetDirection(float value)
        {
            directionDegrees = Mathf.Clamp(value, WaveSimulationSettings.MinimumDirectionDegrees, WaveSimulationSettings.MaximumDirectionDegrees);
            ResetSimulation();
        }

        public void SetTide(float value)
        {
            tide = Mathf.Clamp(value, WaveSimulationSettings.MinimumTide, WaveSimulationSettings.MaximumTide);
            ResetSimulation();
        }

        public void SetGroupInterval(float value)
        {
            groupInterval = Mathf.Clamp(value, WaveSimulationSettings.MinimumGroupInterval, WaveSimulationSettings.MaximumGroupInterval);
            ResetSimulation();
        }

        public void TogglePause()
        {
            IsPaused = !IsPaused;
        }

        public void StepOnce()
        {
            IsPaused = true;
            _stepRequested = true;
        }

        public void ResetSimulation()
        {
            if (!_initialized)
            {
                return;
            }

            InitializeSimulation();
        }

        public void Replay()
        {
            ResetSimulation();
            IsPaused = false;
        }

        public void SetSpeed(float value)
        {
            speed = Mathf.Clamp(value, 0f, 4f);
        }

        public void SetView(WaveLabCamera.ViewMode view)
        {
            CameraRig?.SetView(view);
        }

        public void ConfigureAssets(ComputeShader solver, ComputeShader breaker, Material surfaceMaterial)
        {
            waveSolverShader = solver;
            breakerShader = breaker;
            waterSurfaceMaterial = surfaceMaterial;
        }

        private void InitializeSimulation()
        {
            DisposeSimulation();
            Grid = new WaveGridDescriptor(
                Mathf.Max(8, gridWidth),
                Mathf.Max(8, gridHeight),
                new Vector2(Mathf.Max(4f, domainSize.x), Mathf.Max(4f, domainSize.y)));

            var settings = new WaveSimulationSettings(
                swellHeight,
                swellPeriod,
                directionDegrees,
                tide,
                groupInterval).Validated();
            swellHeight = settings.SwellHeight;
            swellPeriod = settings.SwellPeriod;
            directionDegrees = settings.DirectionDegrees;
            tide = settings.Tide;
            groupInterval = settings.GroupInterval;

            var generated = BathymetryGenerator.Generate(preset, Grid);
            var depths = generated.CopyDepths();
            if (Mathf.Abs(tide) > 1e-5f)
            {
                for (var index = 0; index < depths.Length; index++)
                {
                    depths[index] = Mathf.Max(BathymetryGenerator.MinimumDepth, depths[index] + tide);
                }
                generated = new BathymetryField(Grid, depths);
            }

            var waveMaker = new WaveMaker(settings, 7f + Mathf.Max(0f, tide), 1337);
            var solverShader = waveSolverShader != null
                ? waveSolverShader
                : Resources.Load<ComputeShader>("WaveSolver");
            var resolvedBreakerShader = breakerShader != null
                ? breakerShader
                : Resources.Load<ComputeShader>("Breaker");
            if (solverShader == null)
            {
                Debug.LogError("Wave Lab is missing the WaveSolver compute shader.");
                return;
            }

            _solver = new GpuNearshoreSolver(
                Grid,
                generated,
                settings,
                waveMaker,
                solverShader,
                fixedDeltaTime,
                resolvedBreakerShader,
                BreakerParameters.Default);
            _clock = new SimulationClock(fixedDeltaTime);

            var shader = waterSurfaceMaterial == null
                ? Shader.Find("GnarShredder/WaveLab/WaterSurface")
                : waterSurfaceMaterial.shader;
            if (shader != null)
            {
                _runtimeMaterial = waterSurfaceMaterial == null
                    ? new Material(shader)
                    : new Material(waterSurfaceMaterial);
                _renderer = new WaterSurfaceRenderer(Grid, _runtimeMaterial);
                _surfaceObject = new GameObject("Water Surface");
                _surfaceObject.transform.SetParent(transform, false);
                var filter = _surfaceObject.AddComponent<MeshFilter>();
                filter.sharedMesh = _renderer.Mesh;
                var surfaceRenderer = _surfaceObject.AddComponent<MeshRenderer>();
                surfaceRenderer.sharedMaterial = _runtimeMaterial;
            }

            Metrics.Reset();
            IsPaused = false;
            _stepRequested = false;
            _initialized = true;
            EnsureSurfboard();
        }

        private bool AdvanceSolverTick()
        {
            return _solver.Step();
        }

        private void AdvanceOneTick()
        {
            var emitted = _clock.Advance(fixedDeltaTime, 1f);
            if (emitted == 0)
            {
                _clock.Advance(fixedDeltaTime * 1.001f, 1f);
            }

            if (!AdvanceSolverTick())
            {
                IsPaused = true;
            }
        }

        private void DisposeSimulation()
        {
            _renderer?.Dispose();
            _renderer = null;
            if (_surfaceObject != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_surfaceObject);
                }
                else
                {
                    DestroyImmediate(_surfaceObject);
                }
                _surfaceObject = null;
            }
            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeMaterial);
                }
                else
                {
                    DestroyImmediate(_runtimeMaterial);
                }
                _runtimeMaterial = null;
            }

            _solver?.Dispose();
            _solver = null;
            _clock = null;
            _initialized = false;
        }

        private void EnsureSurfboard()
        {
            if (_surfboard == null)
            {
                var boardObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                boardObject.name = "Surfboard";
                boardObject.transform.localScale = new Vector3(0.45f, 0.12f, 1.8f);
                var boardRenderer = boardObject.GetComponent<Renderer>();
                if (boardRenderer != null)
                {
                    boardRenderer.material.color = new Color(0.96f, 0.8f, 0.2f);
                }
                var body = boardObject.AddComponent<Rigidbody>();
                body.mass = SurfboardTuning.Default.Validated().Mass;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _surfboard = boardObject.AddComponent<SurfboardController>();
                _surfboard.Setup(this);
            }
            _surfboard.ResetTo(new Vector3(0f, 1.4f, -12f));
            CameraRig?.SetFollowTarget(_surfboard.transform);
        }
    }
}
