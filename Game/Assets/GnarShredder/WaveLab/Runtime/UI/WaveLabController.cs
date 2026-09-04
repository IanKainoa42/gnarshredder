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
        // 60×120 m at the same ~0.31 m cell the solver was tuned on. The
        // normalized bathymetry stretches with the domain, so the beach slope
        // halves — a longer shoaling runway and a longer peel to actually ride.
        [SerializeField] private int gridWidth = 192;
        [SerializeField] private int gridHeight = 384;
        [SerializeField] private Vector2 domainSize = new Vector2(60f, 120f);
        [SerializeField] private float fixedDeltaTime = 1f / 60f;

        [Header("Wave controls")]
        // Reef is the boot preset: it peels like the point, and its ledge puts
        // the break in the plunging Iribarren band so the lip actually throws.
        // The 1:10 point beach sits on the spilling boundary and crumbles.
        [SerializeField] private BathymetryPresetKind preset = BathymetryPresetKind.Reef;
        // Default swell sized so the break actually pitches: a 9 s swell in this
        // pool is a 45 m-long mound that never steepens; 2.2 m at 6.5 s shoals
        // into a genuinely steep front that throws a lip.
        [SerializeField] private float swellHeight = 2.2f;
        [SerializeField] private float swellPeriod = 6.5f;
        [SerializeField] private float directionDegrees;
        [SerializeField] private float tide;
        [SerializeField] private float groupInterval = 12f;
        [SerializeField] private float speed = 1f;

        [Header("Surfer")]
        // On by default: the rideable wave is the milestone's whole point, and
        // booting into an empty lineup reads as "where's the surfer".
        [SerializeField] private bool surferEnabled = true;

        private GpuNearshoreSolver _solver;
        private WaterQueryService _query;
        private CrestSheetSystem _crestSheets;
        private CrestSheetRenderer _crestRenderer;
        private BarrelLipRenderer _barrelRenderer;
        private GaugePoleRig _gaugePoles;
        private GameObject _surferObject;
        private MeshRenderer _watchRenderer;
        private int _watchFrames;
        private static readonly bool SurferWatchEnabled =
            !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("WAVELAB_WATCH"));
        private static readonly bool RideWatchEnabled =
            System.Environment.GetEnvironmentVariable("WAVELAB_WATCH") == "ride";
        private static readonly bool GaugeWatchEnabled =
            System.Environment.GetEnvironmentVariable("WAVELAB_WATCH") == "gauge";
        private StickRider _rider;
        private WaterSurfaceRenderer _renderer;
        private Material _runtimeMaterial;
        private GameObject _surfaceObject;
        private SimulationClock _clock;
        private bool _stepRequested;
        private bool _initialized;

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

        public bool SurferEnabled => surferEnabled;

        public SurfboardBody Surfer { get; private set; }

        /// <summary>The rider riding <see cref="Surfer"/>, so the HUD can read
        /// the pose and whether a pop-up would be accepted. Null whenever the
        /// surfer is off.</summary>
        public StickRider Rider => _rider;

        public WaterQueryService Query => _query;

        public CrestSheetSystem CrestSheets => _crestSheets;

        public BarrelLipRenderer BarrelLip => _barrelRenderer;

        public void Awake()
        {
            Hud = GetComponent<WaveLabHUD>() ?? gameObject.AddComponent<WaveLabHUD>();
            Diagnostics = GetComponent<WaveDiagnostics>() ?? gameObject.AddComponent<WaveDiagnostics>();
            CameraRig = FindFirstObjectByType<WaveLabCamera>();
            CameraRig?.SetSurfaceSampler(SampleSurfaceHeight);
            WaveLabFrameCapture.AttachIfRequested(gameObject);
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
            _query?.Refresh(_solver.Tick * fixedDeltaTime);
            if (tickCount > 0 && _crestSheets != null && _query != null && _query.Cache.HasData)
            {
                CrestSheetDriver.EmitFromCache(_crestSheets, _query.Cache, Grid);
                _crestSheets.Step(tickCount * fixedDeltaTime);
                _barrelRenderer?.UpdateFromCache(_query.Cache, tickCount * fixedDeltaTime);
                if (CameraRig != null && _barrelRenderer != null)
                {
                    CameraRig.SetCrestTarget(
                        _barrelRenderer.StrongestLipPosition,
                        _barrelRenderer.StrongestLipDirection,
                        _barrelRenderer.StrongestLipRadius,
                        _barrelRenderer.StrongestLipCurl);
                }
            }

            var viewCamera = CameraRig == null ? null : CameraRig.Camera;
            _renderer?.Render(_solver.Snapshot, viewCamera, _barrelRenderer?.FaceColumns);
            // Mesh view: crest droplets deliberately not drawn — the sheets still
            // step (their state couples back into the bore) but nothing may
            // obscure the wave geometry itself.
            LogSurferWatch();
        }

        /// <summary>
        /// Once-a-second breadcrumb answering the only question that matters
        /// when the surfer vanishes: is the board under the water, or gone?
        /// Opt-in via WAVELAB_WATCH so a normal run stays quiet.
        /// </summary>
        /// <summary>
        /// Surface height for the camera to see over. Negative infinity where
        /// the field has nothing to say, so an unsampled cell never lifts the
        /// shot.
        /// </summary>
        private float SampleSurfaceHeight(Vector2 position)
        {
            if (_query != null && _query.TrySample(position, out var sample) && sample.IsValid)
            {
                return sample.SurfaceHeight;
            }

            return float.NegativeInfinity;
        }

        /// <summary>
        /// Ten-a-second take-off breadcrumb (WAVELAB_WATCH=ride): what the
        /// water under the board is doing against what the board is doing,
        /// so "no lift, stands up after the lip" can be read off a log.
        /// </summary>
        private void LogRideWatch()
        {
            var board = Surfer.transform.position;
            var centre = Surfer.CenterSample;
            var velocity = Surfer.Body != null ? Surfer.Body.linearVelocity : Vector3.zero;
            var slope = centre.IsValid && centre.SurfaceNormal.y > 1e-4f
                ? -centre.SurfaceNormal.z / centre.SurfaceNormal.y
                : 0f;
            var profile = new System.Text.StringBuilder();
            for (var dz = -6; dz <= 6; dz += 3)
            {
                var point = WaveSample.Invalid;
                var ok = _query != null && _query.TrySample(new Vector2(board.x, board.z + dz), out point) && point.IsValid;
                profile.Append(ok ? point.SurfaceHeight.ToString("F2") : "nan").Append(dz < 6 ? "," : "");
            }

            var brain = Surfer.GetComponent<AutoSurfer>();
            Debug.Log(
                $"WaveLab ride t={_clock.SimulationTime:F1} phase={(brain == null ? "-" : brain.Phase.ToString())} " +
                $"pose={(Rider == null ? "-" : Rider.Pose.ToString())} ready={(Rider != null && Rider.RideReady)} " +
                $"speed={Surfer.Speed:F2} vz={velocity.z:F2} vy={velocity.y:F2} wz={centre.HorizontalVelocity.y:F2} " +
                $"eta={centre.SurfaceHeight:F2} slope={slope:F3} depth={centre.Depth:F2} " +
                $"brk={centre.BreakerPhase} roller={centre.RollerEnergy:F3} sub={Surfer.SubmergedFraction:F2} " +
                $"paddle={Surfer.PaddleEffort:F2} sprint={Surfer.Sprinting} z={board.z:F1} " +
                $"profile=[{profile}]");
        }

        /// <summary>
        /// Wave-shape breadcrumb (WAVELAB_WATCH=gauge): the surface profile
        /// down the surfer's lane every few frames, so the face length,
        /// celerity and steepness a take-off has to work with can be measured
        /// rather than guessed at.
        /// </summary>
        private void LogGaugeWatch()
        {
            var x = Surfer.transform.position.x;
            var profile = new System.Text.StringBuilder();
            for (var z = -20; z <= 50; z += 1)
            {
                var point = WaveSample.Invalid;
                var ok = _query != null && _query.TrySample(new Vector2(x, z), out point) && point.IsValid;
                profile.Append(ok ? point.SurfaceHeight.ToString("F2") : "nan").Append(z < 50 ? "," : "");
            }

            Debug.Log($"WaveLab gauge t={_clock.SimulationTime:F2} x={x:F1} z0=-20 dz=1 eta=[{profile}]");
        }

        private void LogSurferWatch()
        {
            if (!SurferWatchEnabled || Surfer == null)
            {
                return;
            }

            _watchFrames++;
            if (GaugeWatchEnabled)
            {
                if (_watchFrames % 3 == 0)
                {
                    LogGaugeWatch();
                }

                return;
            }

            if (RideWatchEnabled)
            {
                if (_watchFrames % 6 == 0)
                {
                    LogRideWatch();
                }

                return;
            }

            if (_watchFrames < 60)
            {
                return;
            }

            _watchFrames = 0;
            var board = Surfer.transform.position;
            var surfaceY = float.NaN;
            if (_query != null && _query.TrySample(new Vector2(board.x, board.z), out var sample) && sample.IsValid)
            {
                surfaceY = sample.SurfaceHeight;
            }

            if (_watchRenderer == null)
            {
                _watchRenderer = Surfer.GetComponentInChildren<MeshRenderer>();
            }

            var camera = CameraRig == null ? null : CameraRig.Camera;
            // How much water stands between the eye and the rider, and whether
            // the eye itself is under it. Either one hides the surfer while
            // every other field still reads healthy.
            var camY = float.NaN;
            var camSubmersion = float.NaN;
            var occlusion = float.NaN;
            if (camera != null && _query != null)
            {
                var eye = camera.transform.position;
                camY = eye.y;
                if (_query.TrySample(new Vector2(eye.x, eye.z), out var eyeSample) && eyeSample.IsValid)
                {
                    camSubmersion = eyeSample.SurfaceHeight - eye.y;
                }

                occlusion = float.NegativeInfinity;
                for (var step = 1; step < 12; step++)
                {
                    var t = step / 12f;
                    var point = Vector3.Lerp(eye, board + Vector3.up * 0.6f, t);
                    if (_query.TrySample(new Vector2(point.x, point.z), out var ray) && ray.IsValid)
                    {
                        occlusion = Mathf.Max(occlusion, ray.SurfaceHeight - point.y);
                    }
                }
            }

            // Where the rider lands on screen and what it is drawn with. The
            // health fields above all read fine on a phone that showed no
            // surfer at all, so the log has to say where the pixels should be
            // and whether the material can produce any.
            var viewport = camera == null ? Vector3.zero : camera.WorldToViewportPoint(board + Vector3.up * 0.3f);
            var riderRenderer = Rider == null ? null : Rider.GetComponentInChildren<MeshRenderer>();
            var boardShader = DescribeShader(_watchRenderer);
            var riderShader = DescribeShader(riderRenderer);
            var cameraFacts = camera == null
                ? "cam=none"
                : $"cull={camera.cullingMask:X} rect={camera.rect} display={camera.targetDisplay} " +
                  $"enabled={camera.enabled} main={(Camera.main == camera)} cams={Camera.allCamerasCount} " +
                  $"near={camera.nearClipPlane:F2} far={camera.farClipPlane:F0}";
            var riderLayer = Rider == null ? -1 : Rider.gameObject.layer;

            Debug.Log(
                $"WaveLab watch t={_clock.SimulationTime:F1} boardY={board.y:F2} surfaceY={surfaceY:F2} " +
                $"view=({viewport.x:F2}, {viewport.y:F2}, {viewport.z:F1}) boardShader={boardShader} riderShader={riderShader} " +
                $"layer={Surfer.gameObject.layer}/{riderLayer} {cameraFacts} " +
                $"delta={surfaceY - board.y:F2} sub={Surfer.SubmergedFraction:F2} " +
                $"visible={(_watchRenderer == null ? "none" : _watchRenderer.isVisible.ToString())} " +
                $"active={Surfer.gameObject.activeInHierarchy} missing={_surferObject == null} " +
                $"camDist={(camera == null ? -1f : Vector3.Distance(camera.transform.position, board)):F1} " +
                $"camY={camY:F2} camSub={camSubmersion:F2} occl={occlusion:F2} " +
                $"pose={(Rider == null ? "none" : Rider.Pose.ToString())} " +
                $"xz=({board.x:F1}, {board.z:F1}) paused={IsPaused}");
        }

        /// <summary>Where the surfer falls in the camera's viewport (x, y in
        /// 0..1 from bottom-left, z = metres in front of the eye). False when
        /// there is no surfer or no camera to see it with.</summary>
        public bool TryGetSurferViewport(out Vector3 viewport)
        {
            viewport = Vector3.zero;
            var camera = CameraRig == null ? null : CameraRig.Camera;
            if (camera == null || Surfer == null)
            {
                return false;
            }

            viewport = camera.WorldToViewportPoint(Surfer.transform.position + Vector3.up * 0.3f);
            return true;
        }

        /// <summary>Shader name of the material a renderer draws with, and
        /// whether this device can run it — the two things a "no surfer"
        /// report on a phone cannot otherwise answer.</summary>
        public static string DescribeShader(Renderer renderer)
        {
            if (renderer == null)
            {
                return "none";
            }

            var material = renderer.sharedMaterial;
            if (material == null || material.shader == null)
            {
                return "no-material";
            }

            var shader = material.shader;
            return $"{shader.name}({(shader.isSupported ? "ok" : "UNSUPPORTED")},passes={material.passCount},q={material.renderQueue},on={renderer.enabled})";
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

        public void SetSurferEnabled(bool value)
        {
            if (surferEnabled == value)
            {
                return;
            }

            surferEnabled = value;
            if (surferEnabled)
            {
                SpawnSurfer();
            }
            else
            {
                DespawnSurfer();
            }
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

            _query = new WaterQueryService(Grid, _solver.Snapshot);
            _crestSheets = new CrestSheetSystem();
            _crestRenderer = new CrestSheetRenderer(Grid);
            _barrelRenderer = new BarrelLipRenderer(Grid, transform);
            if (Application.isPlaying && _gaugePoles == null)
            {
                _gaugePoles = GaugePoleRig.Build(transform, Grid);
            }

            Metrics.Reset();
            IsPaused = false;
            _stepRequested = false;
            _initialized = true;

            // After _initialized: a surfer spawn failure must not brick the sim loop.
            if (surferEnabled && Application.isPlaying)
            {
                SpawnSurfer();
            }
        }

        private void SpawnSurfer()
        {
            if (_surferObject != null || _query == null || !Application.isPlaying)
            {
                return;
            }

            Surfer = SurferRig.Build(transform, _query, preset, Grid);
            _surferObject = Surfer.gameObject;
            _rider = Surfer.GetComponentInChildren<StickRider>();
            CameraRig?.SetFollowTarget(Surfer.transform);

            // "There's no surfer" has been reported five times and has never
            // once reproduced in the editor, so the player log has to be able
            // to answer it without a debugger: where the rig landed, and
            // whether a camera is actually pointed at it.
            Debug.Log(
                $"WaveLab surfer spawned at {Surfer.transform.position} " +
                $"camera={(CameraRig == null ? "none" : CameraRig.View.ToString())} " +
                $"camPos={(CameraRig == null || CameraRig.Camera == null ? Vector3.zero : CameraRig.Camera.transform.position)} " +
                $"fov={(CameraRig == null || CameraRig.Camera == null ? 0f : CameraRig.Camera.fieldOfView)} " +
                $"screen={Screen.width}x{Screen.height}");
        }

        private void DespawnSurfer()
        {
            if (_surferObject == null)
            {
                return;
            }

            _rider = null;
            CameraRig?.SetFollowTarget(null);
            if (Application.isPlaying)
            {
                Destroy(_surferObject);
            }
            else
            {
                DestroyImmediate(_surferObject);
            }

            _surferObject = null;
            Surfer = null;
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
            DespawnSurfer();
            _query = null;
            _barrelRenderer?.Dispose();
            _barrelRenderer = null;
            _crestRenderer?.Dispose();
            _crestRenderer = null;
            _crestSheets?.Dispose();
            _crestSheets = null;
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
    }
}
