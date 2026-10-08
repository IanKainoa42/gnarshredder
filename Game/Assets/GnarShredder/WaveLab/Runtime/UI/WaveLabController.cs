using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        /// <summary>Width of the absorbing band along each side wall of the reef zone.</summary>
        public const float SideAbsorberMetres = 7.5f;

        [SerializeField] private int gridWidth = 384;
        [SerializeField] private int gridHeight = 480;
        /// <summary>Grid on phones and tablets. Ian's iPad Air ran 384x480 at
        /// 18 fps with the sim at 0.6x real time (GPU 41 ms a frame, 6.3 ms a
        /// substep against 1.4 on the Mac Studio); 320x400 ran 30 fps in real
        /// time, and 288x360 and 256x320 were no faster because per-dispatch
        /// overhead floors a substep near 3 ms (measured 2026-09-05).</summary>
        [SerializeField] private int mobileGridWidth = 320;
        [SerializeField] private int mobileGridHeight = 400;
        [SerializeField] private Vector2 domainSize = new Vector2(120f, 150f);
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
        /// <summary>Neon wireframe look: the wave reads by its shape, not its
        /// shading. WAVELAB_NEON=0/1 overrides at launch.</summary>
        [SerializeField] private bool neonGrid = true;

        /// <summary>Which foot the rider puts forward. Mirrors the stance only
        /// — the wave still peels the way the bathymetry says it does, so on a
        /// right-hand point a goofy-footer rides it backside.
        /// WAVELAB_STANCE=regular/goofy overrides at launch.</summary>
        [SerializeField] private bool goofyStance;
        private static readonly int NeonProperty = Shader.PropertyToID("_WaveLabNeon");
        private static readonly int NeonTimeProperty = Shader.PropertyToID("_WaveLabNeonTime");
        private static readonly Color NeonBackground = new Color(0.01f, 0.015f, 0.04f, 1f);
        private Color _daylightBackground;
        private Color _daylightFog;
        private bool _daylightCaptured;

        /// <summary>Neon's key light and fill. A blacklight, near enough: a dim
        /// violet key and a violet ambient, so the only things that carry colour
        /// are the ones emitting it.</summary>
        private static readonly Color NeonAmbient = new Color(0.17f, 0.13f, 0.28f, 1f);
        private static readonly Color NeonSun = new Color(0.8f, 0.62f, 1f, 1f);

        /// <summary>Dim, but not off. The rider, board and gauge poles emit nothing
        /// of their own, so the key is the only thing keeping them from going to a
        /// flat black cutout — which is the same failure as the stripped URP Lit
        /// pass, just reached by lighting instead of by build target. 0.45 with a
        /// heavily blue key did exactly that: the rider's red suit reflects almost
        /// nothing of a violet light, so he rendered as a hole in the water. Note
        /// the neon itself costs nothing here — water, lip and sparks are all
        /// emissive and the sun never touches them — so this dial only ever trades
        /// against how well the rider reads.</summary>
        private const float NeonSunIntensity = 0.85f;
        private Light _sun;
        private AmbientMode _daylightAmbientMode;
        private Color _daylightAmbient;
        private bool _ambientCaptured;
        private Color _daylightSunColor;
        private float _daylightSunIntensity;
        private bool _sunCaptured;

        [Header("Surfer")]
        // On by default: the rideable wave is the milestone's whole point, and
        // booting into an empty lineup reads as "where's the surfer".
        [SerializeField] private bool surferEnabled = true;

        private GpuNearshoreSolver _solver;
        private WaterQueryService _query;
        private CrestSheetSystem _crestSheets;
        private CrestSheetRenderer _crestRenderer;
        private SplashParticleRenderer _splashRenderer;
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
        /// <summary>WAVELAB_WATCH=perf: once a second, where the frame goes
        /// on a device — solver loop, GPU drain inside it, post-tick CPU work,
        /// and Unity's main/render/GPU frame timings.</summary>
        private static readonly bool PerfWatchEnabled =
            System.Environment.GetEnvironmentVariable("WAVELAB_WATCH") == "perf";
        /// <summary>WAVELAB_SINGLE_DRAW: leave the water to the camera-bound
        /// DrawMesh only, to measure what the scene MeshRenderer's second pass costs.</summary>
        private static readonly bool SingleDrawRequested =
            !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("WAVELAB_SINGLE_DRAW"));
        /// <summary>WAVELAB_CAPTURE=&lt;dir&gt;: the app writes a frame there
        /// every two seconds as frame_0001.png, ..., so a build can be checked
        /// without a screen grab.</summary>
        private static readonly string CaptureDirectory =
            System.Environment.GetEnvironmentVariable("WAVELAB_CAPTURE");
        /// <summary>How fast the whole world runs against the wall clock:
        /// water, board physics, rider, camera easing, all on one clock so
        /// nothing desyncs. Default is the Froude rate for a rider drawn at
        /// <see cref="SurferRig.Scale"/>: a body two-thirds the size covers
        /// body lengths at √(2/3) the speed in the same water, so at 0.82 the
        /// small rider reads as a full-size one on a wave half again as big
        /// instead of a fast one on a normal wave. WAVELAB_SPEED=&lt;x&gt;
        /// overrides (1 = real time).</summary>
        public static readonly float WorldSpeed = ParseWorldSpeed();

        private static float ParseWorldSpeed()
        {
            var raw = System.Environment.GetEnvironmentVariable("WAVELAB_SPEED");
            if (float.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed) &&
                parsed > 0.05f && parsed <= 4f)
            {
                return parsed;
            }

            return Mathf.Sqrt(SurferRig.Scale);
        }
        private float _captureNext;
        private int _captureIndex;
        private int _perfFrames;
        private float _perfFrameMilliseconds;
        private float _perfSolverMilliseconds;
        private float _perfReadbackMilliseconds;
        private float _perfPostMilliseconds;
        private int _perfTicks;
        private int _perfSubsteps;
        private int _perfSubstepsMax;
        private int _perfTimingSamples;
        private double _perfGpuMilliseconds;
        private double _perfMainThreadMilliseconds;
        private double _perfRenderThreadMilliseconds;
        private float _perfLastLogTime;
        private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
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

        public bool NeonGrid => neonGrid;

        public RiderStance Stance => goofyStance ? RiderStance.Goofy : RiderStance.Regular;

        public bool GoofyStance => goofyStance;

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
            Time.timeScale = WorldSpeed;

            // Before anything spawns a board: the tuning a developer left on
            // the phone last session is the feel this session starts from, and
            // SurfboardBody reads the registry on its first tick.
            // WAVELAB_TUNING=stock ignores the saved set, which is the only way
            // a capture run or a bug report gets shipped behaviour back without
            // hunting the Reset button.
            if (System.Environment.GetEnvironmentVariable("WAVELAB_TUNING") == "stock")
            {
                ControlTuning.ResetToDefaults();
            }
            else
            {
                ControlTuning.Load();
            }

            Hud = GetComponent<WaveLabHUD>() ?? gameObject.AddComponent<WaveLabHUD>();
            Diagnostics = GetComponent<WaveDiagnostics>() ?? gameObject.AddComponent<WaveDiagnostics>();
            CameraRig = FindFirstObjectByType<WaveLabCamera>();
            CameraRig?.SetSurfaceSampler(SampleSurfaceHeight);
            var neonOverride = System.Environment.GetEnvironmentVariable("WAVELAB_NEON");
            if (neonOverride == "0" || neonOverride == "1")
            {
                neonGrid = neonOverride == "1";
            }

            var stanceOverride = System.Environment.GetEnvironmentVariable("WAVELAB_STANCE");
            if (stanceOverride == "regular" || stanceOverride == "goofy")
            {
                goofyStance = stanceOverride == "goofy";
            }

            ApplyNeon();
            WaveLabFrameCapture.AttachIfRequested(gameObject);

            if (Application.isMobilePlatform)
            {
                // Unity's mobile default is 30 fps. The public clock is 60 Hz,
                // so at 30 every frame owes two ticks before it starts.
                Application.targetFrameRate = 60;
            }

            InitializeSimulation();
        }

        // ------------------------------------------------------------- replay

        /// <summary>Ticks a frame may spend catching the water up to a replay
        /// target. Normal playback owes at most two; a rewind owes hundreds
        /// and takes them in slices so the app never stalls on one frame.</summary>
        public const int ReplayCatchUpTicksPerFrame = 45;

        private GpuWaveStateSnapshot _replayStart;
        private GpuWaveStateSnapshot _liveState;
        private Vector3 _livePosition;
        private Quaternion _liveRotation;
        private long _replayTargetTick;
        private ReplayFrame _replayFrame;
        private bool _replayHasFrame;

        /// <summary>True between <see cref="EnterReplay"/> and <see cref="ExitReplay"/>:
        /// the solver is re-running the recorded wave, and the board and
        /// rider are placed from the recording rather than simulated.</summary>
        public bool IsReplaying { get; private set; }

        /// <summary>True while the water is still behind the replay target —
        /// the frames after a rewind, before the wave has caught up.</summary>
        public bool ReplayCatchingUp => IsReplaying && _solver != null && _solver.Tick < _replayTargetTick;

        /// <summary>Simulation seconds the water is currently showing.</summary>
        public float ReplaySimTime => _solver == null ? 0f : _solver.Tick * fixedDeltaTime;

        /// <summary>
        /// Rewinds the live wave to <paramref name="start"/> and hands the
        /// board and rider to the recording. The live state is captured first
        /// so <see cref="ExitReplay"/> can put the pool back exactly as it
        /// was left, whitewater and all.
        /// </summary>
        public bool EnterReplay(GpuWaveStateSnapshot start)
        {
            if (!_initialized || _solver == null || start == null || !start.HasData || IsReplaying)
            {
                return false;
            }

            _liveState ??= _solver.CreateSnapshot();
            _solver.Capture(_liveState);
            if (Surfer != null)
            {
                _livePosition = Surfer.transform.position;
                _liveRotation = Surfer.transform.rotation;
            }

            _replayStart = start;
            IsReplaying = true;
            IsPaused = false;
            _stepRequested = false;
            Surfer?.SetReplayDriven(true);
            _rider?.SetReplayDriven(true);
            RewindReplay();
            return true;
        }

        /// <summary>Sets what the next frame should show: the water at
        /// <paramref name="simTime"/> and the rider on <paramref name="frame"/>.
        /// A target behind the water restores the start snapshot and steps
        /// forward again — the only way back through a chaotic solver.</summary>
        public void SetReplayTarget(float simTime, ReplayFrame frame, WaveLabCamera.ViewMode view)
        {
            if (!IsReplaying || _solver == null)
            {
                return;
            }

            var targetTick = System.Math.Max(_replayStart.Tick, (long)Mathf.RoundToInt(simTime / fixedDeltaTime));
            if (targetTick < _solver.Tick)
            {
                RewindReplay();
            }

            _replayTargetTick = targetTick;
            _replayFrame = frame;
            _replayHasFrame = true;
            if (CameraRig != null && CameraRig.View != view)
            {
                CameraRig.SetView(view);
            }
        }

        public void ExitReplay()
        {
            if (!IsReplaying)
            {
                return;
            }

            IsReplaying = false;
            _replayHasFrame = false;
            _replayStart = null;
            if (_solver != null && _liveState != null && _liveState.HasData)
            {
                _solver.Restore(_liveState);
                _clock.Reset(_liveState.Tick);
                ResetTransientVisuals();
            }

            _rider?.SetReplayDriven(false);
            if (Surfer != null)
            {
                Surfer.SetReplayDriven(false);
                Surfer.PlaceAt(_livePosition, _liveRotation);
            }

            IsPaused = false;
        }

        private void RewindReplay()
        {
            _solver.Restore(_replayStart);
            _clock.Reset(_replayStart.Tick);
            ResetTransientVisuals();
        }

        /// <summary>Particles and the lip carry their own history; after a
        /// jump in the water they would show the old wave for a moment.</summary>
        private void ResetTransientVisuals()
        {
            _crestSheets?.Reset();
            _query?.Refresh(_solver.Tick * fixedDeltaTime);
        }

        private int AdvanceReplay(out int substepTotal, out float readbackMilliseconds)
        {
            substepTotal = 0;
            readbackMilliseconds = 0f;
            var owed = (int)Mathf.Clamp(_replayTargetTick - _solver.Tick, 0, ReplayCatchUpTicksPerFrame);
            var run = 0;
            for (; run < owed; run++)
            {
                if (!_solver.Step())
                {
                    // A replay cannot fault on a wave that already ran; if it
                    // does, stop the water rather than the whole app.
                    Debug.LogWarning($"WaveLab replay solver fault at tick {_solver.Tick}: {_solver.Fault}");
                    _replayTargetTick = _solver.Tick;
                    break;
                }

                readbackMilliseconds += _solver.LastReadbackMilliseconds;
                substepTotal += _solver.LastSubstepCount;
            }

            if (run > 0)
            {
                _clock.Reset(_solver.Tick);
            }

            if (_replayHasFrame)
            {
                Surfer?.DriveTo(_replayFrame.Position, _replayFrame.Rotation);
                _rider?.SetReplayFrame(_replayFrame.Pose, _replayFrame.Wiped);
            }

            return run;
        }

        public void Update()
        {
            if (!_initialized || _solver == null)
            {
                return;
            }

            CaptureFrame();
            LogLipWatch();
            var frameStart = Time.realtimeSinceStartup;
            var tickCount = 0;
            var readbackMilliseconds = 0f;
            // Substeps actually run this frame, not the last tick's count. The
            // CFL picks the count off the previous tick's maximum speed, so a
            // breaking wave can spike it for a few ticks and be back to three
            // by the time the once-a-second log reads LastSubstepCount.
            var substepTotal = 0;
            if (IsReplaying)
            {
                tickCount = AdvanceReplay(out substepTotal, out readbackMilliseconds);
            }
            else if (_stepRequested)
            {
                tickCount = 1;
                _stepRequested = false;
                AdvanceOneTick();
                substepTotal += _solver.LastSubstepCount;
            }
            else if (!IsPaused)
            {
                // Unscaled so the frame cap on Time.deltaTime never starves the
                // solver, then slowed by the world speed so the water keeps
                // step with the rigidbody, which runs on Unity's scaled clock.
                tickCount = _clock.Advance(Time.unscaledDeltaTime * Time.timeScale, speed);
                for (var tick = 0; tick < tickCount; tick++)
                {
                    if (!AdvanceSolverTick())
                    {
                        IsPaused = true;
                        break;
                    }

                    readbackMilliseconds += _solver.LastReadbackMilliseconds;
                    substepTotal += _solver.LastSubstepCount;
                }
            }

            var solverEnd = Time.realtimeSinceStartup;
            Metrics.Record(_solver, _clock, (solverEnd - frameStart) * 1000f, tickCount, Time.unscaledDeltaTime * 1000f);
            var simNow = _solver.Tick * fixedDeltaTime;
            _query?.Refresh(simNow);
            if (tickCount > 0 && _crestSheets != null && _query != null && _query.Cache.HasData)
            {
                CrestSheetDriver.EmitFromCache(_crestSheets, _query.Cache, Grid);
                _crestSheets.Step(tickCount * fixedDeltaTime);
                _barrelRenderer?.UpdateFromCache(_query.Cache, tickCount * fixedDeltaTime, simNow - _query.Cache.SimTime);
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
            _splashRenderer?.Render(_solver.Snapshot, viewCamera, tickCount * fixedDeltaTime, _barrelRenderer);
            if (neonGrid)
            {
                Shader.SetGlobalFloat(NeonTimeProperty, Time.time);
            }
            if (PerfWatchEnabled)
            {
                RecordPerfWatch(
                    Time.unscaledDeltaTime * 1000f,
                    (solverEnd - frameStart) * 1000f,
                    readbackMilliseconds,
                    (Time.realtimeSinceStartup - solverEnd) * 1000f,
                    tickCount,
                    substepTotal);
            }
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
        public float SampleSurfaceHeight(Vector2 position)
        {
            if (_query != null && _query.TrySample(position, out var sample) && sample.IsValid)
            {
                return sample.SurfaceHeight;
            }

            return float.NegativeInfinity;
        }

        /// <summary>WAVELAB_SEGMENTS overrides the dispersion block count so
        /// the partitioned line solve can be timed against the whole-line
        /// solve on a device without a rebuild.</summary>
        private static int DispersionSegmentsFromEnvironment()
        {
            var value = System.Environment.GetEnvironmentVariable("WAVELAB_SEGMENTS");
            return int.TryParse(value, out var segments)
                ? Mathf.Clamp(segments, 1, GpuNearshoreSolver.MaxDispersionSegments)
                : GpuNearshoreSolver.DefaultDispersionSegments;
        }

        /// <summary>Desktop grid, or the mobile grid on phones and tablets;
        /// WAVELAB_GRID=WxH overrides either so device frame times can be
        /// measured at candidate resolutions without a rebuild.</summary>
        private void ResolveGrid(out int width, out int height, out Vector2 domain)
        {
            var mobile = Application.isMobilePlatform;
            width = Mathf.Max(8, mobile ? mobileGridWidth : gridWidth);
            height = Mathf.Max(8, mobile ? mobileGridHeight : gridHeight);
            domain = new Vector2(Mathf.Max(4f, domainSize.x), Mathf.Max(4f, domainSize.y));
            if (TryParsePair("WAVELAB_GRID", out var w, out var h))
            {
                width = Mathf.Max(8, Mathf.RoundToInt(w));
                height = Mathf.Max(8, Mathf.RoundToInt(h));
            }

            // WAVELAB_DOMAIN=WxH in metres, for A/B against the 60x120 pool.
            if (TryParsePair("WAVELAB_DOMAIN", out var dw, out var dh))
            {
                domain = new Vector2(Mathf.Max(4f, dw), Mathf.Max(4f, dh));
            }
        }

        private static bool TryParsePair(string variable, out float first, out float second)
        {
            first = 0f;
            second = 0f;
            var value = System.Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            var parts = value.Split('x');
            return parts.Length == 2
                && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out first)
                && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out second);
        }

        private static bool _presetOverrideApplied;

        /// <summary>WAVELAB_PRESET=Reef|RightPoint|LeftPoint|BeachBreak|Teahupoo|Mavericks|Nazare picks the
        /// boot preset once; the menu buttons still work afterwards.</summary>
        private void ApplyPresetOverride()
        {
            if (_presetOverrideApplied)
            {
                return;
            }

            _presetOverrideApplied = true;
            var value = System.Environment.GetEnvironmentVariable("WAVELAB_PRESET");
            if (!string.IsNullOrEmpty(value) && Enum.TryParse(value, true, out BathymetryPresetKind kind)
                && Enum.IsDefined(typeof(BathymetryPresetKind), kind))
            {
                preset = kind;
                ApplyLocationConditions();
            }
        }

        /// <summary>WAVELAB_DISPERSION_B overrides the Madsen-Sorensen B (0 is
        /// Peregrine, what the Sep 1-2 builds ran).</summary>
        private static float DispersionEnhancementFromEnvironment()
        {
            var value = System.Environment.GetEnvironmentVariable("WAVELAB_DISPERSION_B");
            return float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b)
                ? Mathf.Clamp(b, 0f, 0.5f)
                : GpuNearshoreSolver.DefaultDispersionEnhancement;
        }

        private static float FloatFromEnvironment(string variable, float fallback, float minimum, float maximum)
        {
            var value = System.Environment.GetEnvironmentVariable(variable);
            return float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                ? Mathf.Clamp(parsed, minimum, maximum)
                : fallback;
        }

        private static readonly bool FirstOrderRequested =
            System.Environment.GetEnvironmentVariable("WAVELAB_FIRST_ORDER") == "1";
        private static readonly bool SideAbsorbersDisabled =
            System.Environment.GetEnvironmentVariable("WAVELAB_SIDE_ABSORBER") == "0";

        private void RecordPerfWatch(float frameMilliseconds, float solverMilliseconds, float readbackMilliseconds, float postMilliseconds, int ticks, int substeps)
        {
            _perfFrames++;
            _perfSubsteps += substeps;
            _perfSubstepsMax = Mathf.Max(_perfSubstepsMax, substeps);
            _perfFrameMilliseconds += frameMilliseconds;
            _perfSolverMilliseconds += solverMilliseconds;
            _perfReadbackMilliseconds += readbackMilliseconds;
            _perfPostMilliseconds += postMilliseconds;
            _perfTicks += ticks;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _frameTimings) > 0)
            {
                _perfTimingSamples++;
                _perfGpuMilliseconds += _frameTimings[0].gpuFrameTime;
                _perfMainThreadMilliseconds += _frameTimings[0].cpuMainThreadFrameTime;
                _perfRenderThreadMilliseconds += _frameTimings[0].cpuRenderThreadFrameTime;
            }

            if (Time.realtimeSinceStartup - _perfLastLogTime < 1f)
            {
                return;
            }

            var frames = Mathf.Max(1, _perfFrames);
            var samples = Mathf.Max(1, _perfTimingSamples);
            Debug.Log(
                $"WaveLab perf frames={_perfFrames} frame={_perfFrameMilliseconds / frames:F1}ms " +
                $"solver={_perfSolverMilliseconds / frames:F1} readback={_perfReadbackMilliseconds / frames:F1} " +
                $"post={_perfPostMilliseconds / frames:F1} ticks/frame={_perfTicks / (float)frames:F2} " +
                $"substeps/frame={_perfSubsteps / (float)frames:F2} substepsMax={_perfSubstepsMax} gpu={_perfGpuMilliseconds / samples:F1} " +
                $"main={_perfMainThreadMilliseconds / samples:F1} render={_perfRenderThreadMilliseconds / samples:F1} " +
                $"timingSamples={_perfTimingSamples} segments={_solver.DispersionSegments} singleDraw={SingleDrawRequested} " +
                $"grid={Grid.Width}x{Grid.Height} screen={Screen.width}x{Screen.height} " +
                $"preset={preset} firstOrder={_solver.FirstOrder} B={_solver.DispersionEnhancement:F3} side={_solver.SideSpongeCells} " +
                $"theta={_solver.LimiterTheta:F2} filter={_solver.FilterStrength:F2}");
            _perfFrames = 0;
            _perfFrameMilliseconds = 0f;
            _perfSolverMilliseconds = 0f;
            _perfReadbackMilliseconds = 0f;
            _perfPostMilliseconds = 0f;
            _perfTicks = 0;
            _perfSubsteps = 0;
            _perfSubstepsMax = 0;
            _perfTimingSamples = 0;
            _perfGpuMilliseconds = 0d;
            _perfMainThreadMilliseconds = 0d;
            _perfRenderThreadMilliseconds = 0d;
            _perfLastLogTime = Time.realtimeSinceStartup;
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
                // The lip is measured off drawn geometry rather than the height
                // field, so "is it firing at all" cannot be answered by any
                // water probe. Printed here because a severity stuck at 0.00
                // through a barrel and a severity of 0.00 because there is no
                // barrel look identical from the outside.
                $"lip={(Rider == null ? 0f : Rider.LipSeverity):F2} " +
                $"lipbody={(Rider == null ? 0f : Rider.LipBodyFraction):F2} " +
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
            // A location button also restores its complete conditions after tuning.
            if (preset == value && !BathymetryGenerator.IsLocationPreset(value))
            {
                return;
            }

            if (!Enum.IsDefined(typeof(BathymetryPresetKind), value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            preset = value;
            ApplyLocationConditions();
            ResetSimulation();
        }

        private void ApplyLocationConditions()
        {
            if (!BathymetryGenerator.TryLocationConditions(preset, out var conditions)) { return; }
            swellHeight = conditions.SwellHeight;
            swellPeriod = conditions.SwellPeriod;
            directionDegrees = conditions.DirectionDegrees;
            tide = conditions.Tide;
            groupInterval = conditions.GroupInterval;
        }

        public void SetSwellHeight(float value)
        {
            var clamped = Mathf.Clamp(value, WaveSimulationSettings.MinimumSwellHeight, WaveSimulationSettings.MaximumSwellHeight);
            // A press that later promotes to a drag re-sends the value the
            // dial started on, so an unchanged set has to be free: without
            // this guard one scroll attempt rebuilds the swell twice.
            if (Mathf.Approximately(clamped, swellHeight)) { return; }

            swellHeight = clamped;
            ResetSimulation();
        }

        public void SetSwellPeriod(float value)
        {
            var clamped = Mathf.Clamp(value, WaveSimulationSettings.MinimumSwellPeriod, WaveSimulationSettings.MaximumSwellPeriod);
            if (Mathf.Approximately(clamped, swellPeriod)) { return; }

            swellPeriod = clamped;
            ResetSimulation();
        }

        public void SetDirection(float value)
        {
            var clamped = Mathf.Clamp(value, WaveSimulationSettings.MinimumDirectionDegrees, WaveSimulationSettings.MaximumDirectionDegrees);
            if (Mathf.Approximately(clamped, directionDegrees)) { return; }

            directionDegrees = clamped;
            ResetSimulation();
        }

        public void SetTide(float value)
        {
            var clamped = Mathf.Clamp(value, WaveSimulationSettings.MinimumTide, WaveSimulationSettings.MaximumTide);
            if (Mathf.Approximately(clamped, tide)) { return; }

            tide = clamped;
            ResetSimulation();
        }

        public void SetGroupInterval(float value)
        {
            var clamped = Mathf.Clamp(value, WaveSimulationSettings.MinimumGroupInterval, WaveSimulationSettings.MaximumGroupInterval);
            if (Mathf.Approximately(clamped, groupInterval)) { return; }

            groupInterval = clamped;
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

        public void SetNeonGrid(bool value)
        {
            neonGrid = value;
            ApplyNeon();
        }

        /// <summary>Switches the rider's stance live. The rig re-poses every
        /// frame from the authored targets, so setting it is the whole of the
        /// change — no respawn, and the board never moves.</summary>
        public void SetGoofyStance(bool value)
        {
            goofyStance = value;
            if (_rider != null)
            {
                _rider.Stance = Stance;
            }
        }

        /// <summary>The water shader reads the global; the camera, fog and lights
        /// follow so the sky goes dark with the water.</summary>
        private void ApplyNeon()
        {
            Shader.SetGlobalFloat(NeonProperty, neonGrid ? 1f : 0f);
            Shader.SetGlobalFloat(NeonTimeProperty, Time.time);
            // The lip mesh carries the throwing barrel profile in both daylight and neon grid modes.
            _barrelRenderer?.SetMeshVisible(true);
            ApplyNeonLighting();
            var camera = CameraRig == null ? null : CameraRig.Camera;
            if (camera == null)
            {
                return;
            }

            if (!_daylightCaptured)
            {
                _daylightBackground = camera.backgroundColor;
                _daylightFog = RenderSettings.fogColor;
                _daylightCaptured = true;
            }

            camera.backgroundColor = neonGrid ? NeonBackground : _daylightBackground;
            RenderSettings.fogColor = neonGrid ? NeonBackground : _daylightFog;
        }

        /// <summary>Drops the scene to a blacklight while neon is on. The grid, the
        /// lip and the sparks emit their own colour, so daylight was only ever
        /// washing them out; everything that does not emit — rider, board, gauge
        /// poles — falls into UV shadow, which is the point. Ambient has to be
        /// forced to <see cref="AmbientMode.Flat"/> to be worth setting at all:
        /// the scene ships in Skybox mode, where <see cref="RenderSettings.ambientLight"/>
        /// is ignored and the default skybox supplies the fill. Daylight values are
        /// captured on the first pass and put back verbatim, so toggling neon off
        /// restores exactly what <c>WaveLabSceneBuilder</c> built.</summary>
        private void ApplyNeonLighting()
        {
            if (_sun == null)
            {
                _sun = RenderSettings.sun != null ? RenderSettings.sun : FindFirstObjectByType<Light>();
            }

            if (!_ambientCaptured)
            {
                _daylightAmbientMode = RenderSettings.ambientMode;
                _daylightAmbient = RenderSettings.ambientLight;
                _ambientCaptured = true;
            }

            if (_sun != null && !_sunCaptured)
            {
                _daylightSunColor = _sun.color;
                _daylightSunIntensity = _sun.intensity;
                _sunCaptured = true;
            }

            RenderSettings.ambientMode = neonGrid ? AmbientMode.Flat : _daylightAmbientMode;
            RenderSettings.ambientLight = neonGrid ? NeonAmbient : _daylightAmbient;

            if (!_sunCaptured)
            {
                return;
            }

            _sun.color = neonGrid ? NeonSun : _daylightSunColor;
            _sun.intensity = neonGrid ? NeonSunIntensity : _daylightSunIntensity;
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
            ApplyPresetOverride();
            ResolveGrid(out var width, out var height, out var domain);
            Grid = new WaveGridDescriptor(width, height, domain);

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

            // The reef grows with the swell. Breaking is depth limited, so on a
            // fixed 7 m / 3 m reef a 5 m swell just breaks further out at the
            // same face height a 3 m swell throws; scaling the basin is what
            // turns a bigger swell into a bigger wave.
            var reefScale = (preset == BathymetryPresetKind.Reef || preset == BathymetryPresetKind.Teahupoo)
                ? BathymetryGenerator.ReefScaleFor(swellHeight)
                : 1f;
            var offshoreDepth = BathymetryGenerator.OffshoreDepthFor(preset, reefScale);
            BarrelLipBuilder.BreakingDepthScale = reefScale;
            BarrelLipBuilder.FaceSearchDistance = BarrelLipBuilder.DefaultFaceSearchDistance * reefScale;
            var generated = BathymetryGenerator.Generate(preset, Grid, reefScale);
            var depths = generated.CopyDepths();
            if (Mathf.Abs(tide) > 1e-5f)
            {
                for (var index = 0; index < depths.Length; index++)
                {
                    depths[index] = Mathf.Max(BathymetryGenerator.MinimumDepth, depths[index] + tide);
                }
                generated = new BathymetryField(Grid, depths);
            }

            var waveMaker = new WaveMaker(settings, Mathf.Max(BathymetryGenerator.MinimumDepth, offshoreDepth + tide), 1337);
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

            // Side absorbers from where each wall shoals: 7.5 m was the
            // narrowest band that left the walls quiet (surface variance at
            // the wall 0.02 of mid-pool; 3.75 m left 0.1-0.5), 2026-09-04.
            var isLocation = BathymetryGenerator.IsLocationPreset(preset);
            var sideSpongeWidth = isLocation ? 15f : SideAbsorberMetres;
            var sideSpongeCells = SideAbsorbersDisabled ? 0 : Mathf.Clamp(
                Mathf.RoundToInt(sideSpongeWidth / Grid.CellSize.x),
                0,
                (Grid.Width - 1) / 2);
            var shoreSpongeCells = isLocation ? 64 : GpuNearshoreSolver.DefaultSpongeCells;
            var sideSpongeStartRows = GpuNearshoreSolver.SideShoalingRows(
                generated,
                Mathf.Max(BathymetryGenerator.MinimumDepth, offshoreDepth + tide));
            if (preset == BathymetryPresetKind.Teahupoo)
            {
                // The pass along the -x wall remains 9 m deep, so SideShoalingRows
                // delays side absorption until deep into the basin. Starting at the
                // approach row (matching the +x wall) ensures waves in the pass
                // are absorbed rather than reflecting off the left wall.
                sideSpongeStartRows.x = Mathf.Min(sideSpongeStartRows.x, sideSpongeStartRows.y);
            }
            else if (preset == BathymetryPresetKind.Mavericks)
            {
                // Mavericks channel on +x flank: start absorption early along +x wall
                sideSpongeStartRows.y = Mathf.Min(sideSpongeStartRows.x, sideSpongeStartRows.y);
            }
            else if (preset == BathymetryPresetKind.Nazare)
            {
                // Canyon along +x: early absorption along both flanks
                var earlyRow = Mathf.Min(sideSpongeStartRows.x, sideSpongeStartRows.y);
                sideSpongeStartRows.x = earlyRow;
                sideSpongeStartRows.y = earlyRow;
            }
            _solver = new GpuNearshoreSolver(
                Grid,
                generated,
                settings,
                waveMaker,
                solverShader,
                fixedDeltaTime,
                resolvedBreakerShader,
                BreakerParameters.Default,
                spongeCells: shoreSpongeCells,
                sideSpongeCells: sideSpongeCells,
                sideSpongeStartRows: sideSpongeStartRows,
                dispersionEnhancement: DispersionEnhancementFromEnvironment(),
                dispersionSegments: DispersionSegmentsFromEnvironment(),
                firstOrder: FirstOrderRequested,
                limiterTheta: FloatFromEnvironment("WAVELAB_LIMITER_THETA", GpuNearshoreSolver.DefaultLimiterTheta, 1f, 2f),
                filterStrength: FloatFromEnvironment("WAVELAB_FILTER", 0f, 0f, 1f));
            var maxCatchUp = Application.isMobilePlatform ? 1 : SimulationClock.MaximumCatchUpTicks;
            _clock = new SimulationClock(fixedDeltaTime, maxCatchUp);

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
                surfaceRenderer.enabled = !SingleDrawRequested;
            }

            _query = new WaterQueryService(Grid, _solver.Snapshot);
            _crestSheets = new CrestSheetSystem();
            _crestRenderer = new CrestSheetRenderer(Grid);
            _splashRenderer = new SplashParticleRenderer(Grid);
            _barrelRenderer = new BarrelLipRenderer(Grid, transform);
            _barrelRenderer.SetMeshVisible(true);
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

        /// <summary>
        /// Picks the rider up and sets them back down outside the break, wave
        /// untouched. This is deliberately not <see cref="ResetSimulation"/>:
        /// paddling out is the part nobody wants to repeat, and rebuilding the
        /// swell to skip it throws away the wave that was already on its way in.
        /// </summary>
        public void PaddleOut()
        {
            if (Surfer == null)
            {
                return;
            }

            SurferRig.SpawnPose(preset, Grid, out var position, out var rotation, directionDegrees);
            Surfer.PlaceAt(position, rotation);
        }

        private void SpawnSurfer()
        {
            if (_surferObject != null || _query == null || !Application.isPlaying)
            {
                return;
            }

            Surfer = SurferRig.Build(transform, _query, preset, Grid, Stance, directionDegrees);
            _surferObject = Surfer.gameObject;
            _rider = Surfer.GetComponentInChildren<StickRider>();
            // The lip is the only thing that knows water is hanging over the
            // rider's head: the heightfield is single-valued, so at their own
            // position it reports the low face they are standing on.
            _rider?.BindLip(_barrelRenderer);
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
            // Snapshots belong to the solver they were cut from.
            IsReplaying = false;
            _replayHasFrame = false;
            _replayStart = null;
            _liveState?.Dispose();
            _liveState = null;
            DespawnSurfer();
            _query = null;
            _barrelRenderer?.Dispose();
            _barrelRenderer = null;
            _splashRenderer?.Dispose();
            _splashRenderer = null;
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

        /// <summary>WAVELAB_WATCH=lip: twice a second, the lip's along-crest
        /// structure — every drawn strip (column span, curl, crest z) and the
        /// gaps between them — for the raw field columns and for the columns
        /// the mesh was built from. Where the sheet tears, this says which
        /// stage tore it.</summary>
        private static readonly bool LipWatchEnabled =
            System.Environment.GetEnvironmentVariable("WAVELAB_WATCH") == "lip";

        private float _lipWatchNext;

        private void LogLipWatch()
        {
            if (!LipWatchEnabled || _barrelRenderer == null || Time.realtimeSinceStartup < _lipWatchNext)
            {
                return;
            }

            _lipWatchNext = Time.realtimeSinceStartup + 0.5f;
            var simNow = _solver == null ? 0f : _solver.Tick * fixedDeltaTime;
            Debug.Log($"lip t={simNow:F1} raw {DescribeRuns(_barrelRenderer.RawColumns)}");
            Debug.Log($"lip t={simNow:F1} drawn {DescribeRuns(_barrelRenderer.Columns)}");
        }

        /// <summary>Run-length view of a column array: [first-last n=count
        /// curl=min/mean/max z=min..max] per strip, split where the builder
        /// splits, and (gap n) between strips.</summary>
        internal static string DescribeRuns(IReadOnlyList<LipColumn> columns)
        {
            var text = new System.Text.StringBuilder();
            var start = -1;
            var lastLip = -1;
            var strips = 0;
            for (var x = 0; x <= columns.Count; x++)
            {
                var lip = x < columns.Count && columns[x].HasLip && columns[x].Curl >= BarrelLipBuilder.MinCurl;
                var splits = lip && start >= 0 &&
                             Mathf.Abs(columns[x].CrestZ - columns[x - 1].CrestZ) > BarrelLipBuilder.MaxNeighborZGap;
                if (lip && !splits)
                {
                    if (start < 0)
                    {
                        if (lastLip >= 0)
                        {
                            text.Append($" (gap {x - lastLip - 1})");
                        }

                        start = x;
                    }

                    continue;
                }

                if (start >= 0)
                {
                    var end = x - 1;
                    var minCurl = float.MaxValue;
                    var maxCurl = float.MinValue;
                    var sumCurl = 0f;
                    var minZ = float.MaxValue;
                    var maxZ = float.MinValue;
                    for (var i = start; i <= end; i++)
                    {
                        var c = columns[i];
                        minCurl = Mathf.Min(minCurl, c.Curl);
                        maxCurl = Mathf.Max(maxCurl, c.Curl);
                        sumCurl += c.Curl;
                        minZ = Mathf.Min(minZ, c.CrestZ);
                        maxZ = Mathf.Max(maxZ, c.CrestZ);
                    }

                    var count = end - start + 1;
                    text.Append($" [{start}-{end} n={count} curl={minCurl:F2}/{sumCurl / count:F2}/{maxCurl:F2} z={minZ:F1}..{maxZ:F1}]");
                    strips++;
                    lastLip = end;
                }

                start = splits ? x : -1;
                if (splits)
                {
                    text.Append($" (split dz={columns[x].CrestZ - columns[x - 1].CrestZ:F1})");
                }
            }

            return $"strips={strips}{text}";
        }

        private void CaptureFrame()
        {
            if (string.IsNullOrEmpty(CaptureDirectory) || Time.realtimeSinceStartup < _captureNext)
            {
                return;
            }

            _captureNext = Time.realtimeSinceStartup + 2f;
            System.IO.Directory.CreateDirectory(CaptureDirectory);
            ScreenCapture.CaptureScreenshot(
                System.IO.Path.Combine(CaptureDirectory, $"frame_{++_captureIndex:0000}.png"));
        }
    }
}
