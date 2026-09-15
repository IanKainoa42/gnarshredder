using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Central manager coordinating the live ride telemetry, scoring,
    /// deterministic wave replay recording, camera director mode, and quiver catalog.
    /// </summary>
    public sealed class RideSessionManager : MonoBehaviour
    {
        public static RideSessionManager Instance { get; private set; }

        public RideScorer Scorer { get; } = new RideScorer();
        public WaveReplayRecorder Recorder { get; } = new WaveReplayRecorder();
        public WaveReplayPlayer Player { get; } = new WaveReplayPlayer();
        public DirectorModeManager Director { get; } = new DirectorModeManager();
        public BoardCatalog Quiver { get; } = new BoardCatalog();

        public event Action<RideTelemetry> OnRideCompleted;

        private WaveLabController _controller;
        private bool _wasScorerActive;

        private void Awake()
        {
            Instance = this;
            _controller = GetComponent<WaveLabController>();
            Scorer.OnRideCompleted += HandleRideCompleted;

            // Authenticate Game Center at launch
            GameCenterBridge.AuthenticateLocalPlayer();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Scorer.OnRideCompleted -= HandleRideCompleted;
        }

        private void Update()
        {
            if (_controller == null || !_controller.IsReady) return;

            // 1. Live Ride Tracking
            var surfer = _controller.Surfer;
            var rider = _controller.Rider;

            if (surfer != null && rider != null && !Player.IsPlaying)
            {
                var simTime = _controller.Solver != null ? _controller.Solver.Tick * (1f / 60f) : Time.time;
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

                // Replay recorder state tracking
                if (Scorer.IsActive)
                {
                    if (!_wasScorerActive)
                    {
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
                    }

                    Recorder.RecordFrame(
                        simTime,
                        position,
                        surfer.transform.rotation,
                        steer,
                        pose,
                        wiped,
                        inTube);
                }

                _wasScorerActive = Scorer.IsActive;
            }

            // 2. Replay Playback Stepping
            if (Player.IsPlaying)
            {
                Player.Step(Time.unscaledDeltaTime);
                UpdateReplayCameraFraming();
            }
        }

        private void HandleRideCompleted(RideTelemetry telemetry)
        {
            var replay = Recorder.FinishRecording(telemetry);
            if (replay != null)
            {
                Player.LoadReplay(replay);
            }

            // Submit scores to the four approved leaderboards:
            // Peak: gnarshredder.best.ride, gnarshredder.best.barrel
            // Cumulative: gnarshredder.time.riding, gnarshredder.time.barreled
            GameCenterBridge.SubmitRideScores(telemetry);

            // Legacy submission for backward compatibility (deprecated boards)
            GameCenterBridge.SubmitRideTelemetry(telemetry);

            OnRideCompleted?.Invoke(telemetry);
        }

        private void UpdateReplayCameraFraming()
        {
            if (_controller.CameraRig == null || Player.ActiveReplay == null) return;

            var activeCamera = Director.ResolveCameraForTime(
                Player.NormalizedProgress,
                Player.ActiveReplay.OriginalCameraMode);

            if (_controller.CameraRig.View != activeCamera)
            {
                _controller.CameraRig.SetView(activeCamera);
            }
        }
    }
}
