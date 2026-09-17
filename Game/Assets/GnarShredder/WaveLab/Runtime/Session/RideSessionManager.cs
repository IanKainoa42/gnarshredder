using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Central manager coordinating the live ride telemetry, scoring,
    /// deterministic wave replay recording, the replay edit session, camera
    /// director mode, video export and the quiver catalog.
    ///
    /// Runs before the controller so a replay target set here is what the
    /// controller steps the water toward in the same frame — the export
    /// depends on the frame it reads back being the frame it asked for.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class RideSessionManager : MonoBehaviour
    {
        public static RideSessionManager Instance { get; private set; }

        // Built in Awake, not as field initializers: the catalog and the
        // director read PlayerPrefs when constructed, and Unity refuses that
        // from a MonoBehaviour initializer — the scene build and the iOS
        // export both failed on it.
        public RideScorer Scorer { get; private set; }
        public WaveReplayRecorder Recorder { get; private set; }
        public WaveReplayPlayer Player { get; private set; }
        public DirectorModeManager Director { get; private set; }
        public BoardCatalog Quiver { get; private set; }
        public ReplayExporter Exporter { get; private set; }

        public event Action<RideTelemetry> OnRideCompleted;

        /// <summary>Seconds of sim between rolling wave snapshots. Two slots
        /// alternate, so the one pinned at take-off is 5-10 s old: enough to
        /// replay the paddle-in without holding much GPU memory.</summary>
        public const float SnapshotIntervalSeconds = 5f;

        /// <summary>Seconds kept after the ride ends: the wipeout or the
        /// kick-out is the shot.</summary>
        public const float TailSeconds = 1.5f;

        /// <summary>Where the default in-point sits ahead of the take-off.</summary>
        public const float DefaultLeadSeconds = 3f;

        /// <summary>Cameras a cut can jump to, in the order the Cam button
        /// cycles them.</summary>
        public static readonly WaveLabCamera.ViewMode[] CutCameras =
        {
            WaveLabCamera.ViewMode.Chase,
            WaveLabCamera.ViewMode.Behind,
            WaveLabCamera.ViewMode.Shoulder,
            WaveLabCamera.ViewMode.Wide,
            WaveLabCamera.ViewMode.TailCam,
            WaveLabCamera.ViewMode.NoseCam,
            WaveLabCamera.ViewMode.FollowCrest,
            WaveLabCamera.ViewMode.Shoreline,
            WaveLabCamera.ViewMode.Overhead
        };

        private const float FrameInterval = 1f / 60f;
        private const int PreRollCapacity = 60 * 20;

        private WaveLabController _controller;
        private bool _wasScorerActive;

        private GpuNearshoreSolver _snapshotSolver;
        private GpuWaveStateSnapshot _slotA;
        private GpuWaveStateSnapshot _slotB;
        private GpuWaveStateSnapshot _pinned;
        private bool _lastCaptureWasA;
        private float _nextSnapshotTime;
        private readonly List<ReplayFrame> _preRoll = new List<ReplayFrame>(PreRollCapacity);
        private float _tailUntil = -1f;
        private RideTelemetry _pendingTelemetry;

        /// <summary>The last finished take, with the wave snapshot it starts from.</summary>
        public WaveReplayData LastReplay { get; private set; }

        public bool HasReplay => LastReplay != null && LastReplay.IsValid && _pinned != null && _pinned.HasData;

        public bool IsEditing => _controller != null && _controller.IsReplaying;

        public bool HalfSpeed => Player.PlaybackSpeed < 0.75f;

        private void Awake()
        {
            Instance = this;
            _controller = GetComponent<WaveLabController>();
            Scorer = new RideScorer();
            Recorder = new WaveReplayRecorder();
            Player = new WaveReplayPlayer();
            Director = new DirectorModeManager();
            Quiver = new BoardCatalog();
            Exporter = new ReplayExporter();
            Scorer.OnRideCompleted += HandleRideCompleted;
            // No purchase path yet; see DirectorModeManager.FreeCameras.
            Director.FreeCameras = true;

            // Authenticate Game Center at launch
            GameCenterBridge.AuthenticateLocalPlayer();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (Scorer != null) Scorer.OnRideCompleted -= HandleRideCompleted;
            Exporter?.Cancel();
            DisposeSnapshots();
        }

        private void Update()
        {
            if (_controller == null || !_controller.IsReady) return;

            SyncSolver();

            if (_controller.IsReplaying)
            {
                UpdateEdit();
                return;
            }

            var solver = _controller.Solver;
            var simTime = solver.Tick * FrameInterval;

            if (!Recorder.IsRecording && simTime >= _nextSnapshotTime)
            {
                CaptureRolling(simTime);
            }

            // 1. Live Ride Tracking
            var surfer = _controller.Surfer;
            var rider = _controller.Rider;

            if (surfer != null && rider != null)
            {
                var velocity = surfer.Body != null ? surfer.Body.linearVelocity : Vector3.zero;
                var position = surfer.transform.position;
                var steer = surfer.Steer;
                var pose = rider.Pose;
                var wiped = rider.Wiped;

                // Tube detection: rider under barrel lip or in high lip severity
                var inTube = rider.LipSeverity > 0.05f || (surfer.CenterSample.IsValid && surfer.CenterSample.HasCrestSheet);
                var inPocket = surfer.CenterSample.IsValid && surfer.CenterSample.RollerEnergy > 0.02f;

                Scorer.Step(
                    Time.deltaTime,
                    simTime,
                    position,
                    velocity,
                    steer,
                    pose,
                    wiped,
                    inTube,
                    inPocket);

                if (Scorer.IsActive)
                {
                    if (!_wasScorerActive)
                    {
                        if (Recorder.IsRecording)
                        {
                            // Stood back up inside the tail: one take covers both.
                            _tailUntil = -1f;
                        }
                        else
                        {
                            BeginTake(simTime);
                        }
                    }

                    Recorder.RecordFrame(simTime, position, surfer.transform.rotation, steer, pose, wiped, inTube);
                }
                else if (Recorder.IsRecording)
                {
                    Recorder.RecordFrame(simTime, position, surfer.transform.rotation, steer, pose, wiped, inTube);
                    if (_tailUntil >= 0f && simTime >= _tailUntil)
                    {
                        FinishTake();
                    }
                }
                else
                {
                    BufferPreRoll(new ReplayFrame
                    {
                        SimTime = simTime,
                        Position = position,
                        Rotation = surfer.transform.rotation,
                        Steer = steer,
                        Pose = pose,
                        Wiped = wiped,
                        InTube = inTube
                    });
                }

                _wasScorerActive = Scorer.IsActive;
            }
        }

        // ---------------------------------------------------------- snapshots

        /// <summary>Snapshots are cut from one solver; a reset or a preset
        /// change builds a new one and everything recorded against the old
        /// wave goes with it.</summary>
        private void SyncSolver()
        {
            var solver = _controller.Solver;
            if (ReferenceEquals(solver, _snapshotSolver)) return;

            Exporter.Cancel();
            DisposeSnapshots();
            LastReplay = null;
            Recorder.CancelRecording();
            Scorer.Reset();
            _wasScorerActive = false;
            _preRoll.Clear();
            _tailUntil = -1f;
            _snapshotSolver = solver;
            _nextSnapshotTime = 0f;
        }

        private void DisposeSnapshots()
        {
            _slotA?.Dispose();
            _slotB?.Dispose();
            _pinned?.Dispose();
            _slotA = null;
            _slotB = null;
            _pinned = null;
            _snapshotSolver = null;
        }

        private void CaptureRolling(float simTime)
        {
            var solver = _controller.Solver;
            _slotA ??= solver.CreateSnapshot();
            _slotB ??= solver.CreateSnapshot();
            var target = _lastCaptureWasA ? _slotB : _slotA;
            solver.Capture(target);
            _lastCaptureWasA = !_lastCaptureWasA;
            _nextSnapshotTime = simTime + SnapshotIntervalSeconds;
        }

        private void BufferPreRoll(ReplayFrame frame)
        {
            if (_preRoll.Count > 0 && frame.SimTime - _preRoll[_preRoll.Count - 1].SimTime < FrameInterval * 0.999f)
            {
                return;
            }

            if (_preRoll.Count >= PreRollCapacity)
            {
                _preRoll.RemoveRange(0, _preRoll.Count - PreRollCapacity + 1);
            }

            _preRoll.Add(frame);
        }

        /// <summary>Pins the wave state the replay will start from and opens
        /// the recording with the buffered paddle-in in front of it.</summary>
        private void BeginTake(float simTime)
        {
            var solver = _controller.Solver;
            var older = _lastCaptureWasA ? _slotB : _slotA;
            var newer = _lastCaptureWasA ? _slotA : _slotB;
            GpuWaveStateSnapshot chosen = null;
            if (older != null && older.HasData) chosen = older;
            else if (newer != null && newer.HasData) chosen = newer;

            if (chosen == null)
            {
                _slotA ??= solver.CreateSnapshot();
                solver.Capture(_slotA);
                chosen = _slotA;
            }

            // One take is kept, the latest: the pinned wave is about to move
            // to this ride, so the previous take's frames no longer have a
            // wave to play against.
            LastReplay = null;

            // Swap references rather than copy: the pinned buffer becomes the
            // free slot the ring writes next.
            _pinned ??= solver.CreateSnapshot();
            if (ReferenceEquals(chosen, _slotA)) (_pinned, _slotA) = (_slotA, _pinned);
            else if (ReferenceEquals(chosen, _slotB)) (_pinned, _slotB) = (_slotB, _pinned);
            _nextSnapshotTime = simTime + SnapshotIntervalSeconds;

            var cameraMode = _controller.CameraRig != null ? _controller.CameraRig.View : WaveLabCamera.ViewMode.Chase;
            Recorder.BeginRecording(
                _controller.Preset,
                _controller.SwellHeight,
                _controller.SwellPeriod,
                _controller.DirectionDegrees,
                _controller.Tide,
                _controller.GroupInterval,
                simTime,
                cameraMode);

            var snapshotTime = _pinned.Tick * FrameInterval;
            var lead = new List<ReplayFrame>(_preRoll.Count);
            for (var i = 0; i < _preRoll.Count; i++)
            {
                if (_preRoll[i].SimTime >= snapshotTime - FrameInterval * 0.5f) lead.Add(_preRoll[i]);
            }

            Recorder.PrependFrames(lead);
            _preRoll.Clear();
            _tailUntil = -1f;
        }

        private void HandleRideCompleted(RideTelemetry telemetry)
        {
            _pendingTelemetry = telemetry;
            _tailUntil = telemetry.EndTime + TailSeconds;

            // Submit scores to the four approved leaderboards:
            // Peak: gnarshredder.best.ride, gnarshredder.best.barrel
            // Cumulative: gnarshredder.time.riding, gnarshredder.time.barreled
            GameCenterBridge.SubmitRideScores(telemetry);

            // Legacy submission for backward compatibility (deprecated boards)
            GameCenterBridge.SubmitRideTelemetry(telemetry);

            OnRideCompleted?.Invoke(telemetry);
        }

        private void FinishTake()
        {
            var replay = Recorder.FinishRecording(_pendingTelemetry);
            _tailUntil = -1f;
            if (replay == null || !replay.IsValid) return;

            // The wave is only reproducible from the snapshot on; frames the
            // pre-roll buffer held from before it are dropped by BeginTake,
            // and the start must never sit ahead of the snapshot either.
            var snapshotTime = _pinned.Tick * FrameInterval;
            if (replay.StartTime < snapshotTime)
            {
                replay.Duration = Mathf.Max(0f, replay.Duration - (snapshotTime - replay.StartTime));
                replay.StartTime = snapshotTime;
            }

            LastReplay = replay;
            Player.LoadReplay(replay);
            Director.Reset();
            if (replay.Duration > 0.01f)
            {
                var lead = (replay.Telemetry.StartTime - DefaultLeadSeconds - replay.StartTime) / replay.Duration;
                Director.SetTrimIn(Mathf.Clamp01(lead));
            }
        }

        // --------------------------------------------------------------- edit

        public bool EnterEdit()
        {
            if (!HasReplay || IsEditing) return false;
            if (!_controller.EnterReplay(_pinned)) return false;

            Player.LoadReplay(LastReplay);
            Player.PlaybackSpeed = 1f;
            Player.SeekNormalized(Director.TrimIn);
            Player.Play();
            PushTarget();
            return true;
        }

        public void ExitEdit()
        {
            if (!IsEditing) return;
            Exporter.Cancel();
            Player.Pause();
            _controller.ExitReplay();
        }

        public void TogglePlay()
        {
            if (Exporter.IsRunning) return;
            if (Player.IsPlaying)
            {
                Player.Pause();
                return;
            }

            if (Player.NormalizedProgress >= Director.TrimOut - 1e-4f)
            {
                Player.SeekNormalized(Director.TrimIn);
            }

            Player.Play();
        }

        public void Seek(float normalized)
        {
            if (Exporter.IsRunning) return;
            Player.SeekNormalized(normalized);
            PushTarget();
        }

        public void SetHalfSpeed(bool half)
        {
            Player.PlaybackSpeed = half ? 0.5f : 1f;
        }

        public void MarkIn() => Director.SetTrimIn(Player.NormalizedProgress);

        public void MarkOut() => Director.SetTrimOut(Player.NormalizedProgress);

        public WaveLabCamera.ViewMode CurrentCamera =>
            LastReplay == null
                ? WaveLabCamera.ViewMode.Chase
                : Director.ResolveCameraForTime(Player.NormalizedProgress, LastReplay.OriginalCameraMode);

        /// <summary>Cuts to the next camera in <see cref="CutCameras"/> at the
        /// playhead. A cut already sitting on the playhead is replaced, so
        /// tapping again cycles rather than stacks.</summary>
        public bool CutToNextCamera()
        {
            if (LastReplay == null || Exporter.IsRunning) return false;

            var at = Player.NormalizedProgress;
            var current = CurrentCamera;
            var index = Array.IndexOf(CutCameras, current);
            var next = CutCameras[(index + 1 + CutCameras.Length) % CutCameras.Length];
            for (var i = Director.Cuts.Count - 1; i >= 0; i--)
            {
                if (Mathf.Abs(Director.Cuts[i].NormalizedTime - at) < 0.01f) Director.Cuts.RemoveAt(i);
            }

            var added = Director.TryAddCut(at, next);
            if (added) PushTarget();
            return added;
        }

        public void ClearCuts()
        {
            Director.ClearCuts();
            PushTarget();
        }

        public void Export()
        {
            if (!IsEditing || Exporter.IsRunning) return;
            Player.Pause();
            StartCoroutine(Exporter.Run(this, _controller, LastReplay, Director, Player));
        }

        private void UpdateEdit()
        {
            if (Exporter.IsRunning)
            {
                // The exporter owns the playhead while it runs.
                return;
            }

            if (Player.IsPlaying && !_controller.ReplayCatchingUp)
            {
                Player.Step(Time.unscaledDeltaTime);
                if (Player.NormalizedProgress >= Director.TrimOut)
                {
                    // Loop the trimmed clip; the rewind is what the user is
                    // trimming against. Step pauses at the very end, so
                    // play again after the seek.
                    Player.SeekNormalized(Director.TrimIn);
                    Player.Play();
                }
            }

            PushTarget();
        }

        internal void PushTarget()
        {
            if (LastReplay == null) return;
            _controller.SetReplayTarget(Player.CurrentTime, Player.CurrentFrame, CurrentCamera);
        }
    }
}
