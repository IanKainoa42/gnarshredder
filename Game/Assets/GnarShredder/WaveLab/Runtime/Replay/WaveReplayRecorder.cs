using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Records lightweight per-frame telemetry during active wave rides.
    /// Allocates minimal memory so physics frame rate remains stable.
    /// </summary>
    public sealed class WaveReplayRecorder
    {
        public bool IsRecording { get; private set; }

        public WaveReplayData LastCompletedReplay { get; private set; }

        private WaveReplayData _activeReplay;
        private float _lastRecordTime;
        private const float MinFrameInterval = 1f / 60f; // 60 Hz capture

        public void BeginRecording(
            BathymetryPresetKind preset,
            float swellHeight,
            float swellPeriod,
            float direction,
            float tide,
            float groupInterval,
            float simTime,
            WaveLabCamera.ViewMode currentCamera)
        {
            IsRecording = true;
            _lastRecordTime = -1f;
            _activeReplay = new WaveReplayData
            {
                Preset = preset,
                SwellHeight = swellHeight,
                SwellPeriod = swellPeriod,
                DirectionDegrees = direction,
                Tide = tide,
                GroupInterval = groupInterval,
                StartTime = simTime,
                OriginalCameraMode = currentCamera,
                Frames = new List<ReplayFrame>(600) // Pre-allocate ~10 seconds of frames
            };
        }

        public void RecordFrame(
            float simTime,
            Vector3 position,
            Quaternion rotation,
            float steer,
            RiderPose pose,
            bool wiped,
            bool inTube)
        {
            if (!IsRecording || _activeReplay == null) return;

            if (simTime - _lastRecordTime < MinFrameInterval) return;

            _lastRecordTime = simTime;
            _activeReplay.Frames.Add(new ReplayFrame
            {
                SimTime = simTime,
                Position = position,
                Rotation = rotation,
                Steer = steer,
                Pose = pose,
                Wiped = wiped,
                InTube = inTube
            });
        }

        public WaveReplayData FinishRecording(RideTelemetry finalTelemetry)
        {
            if (!IsRecording || _activeReplay == null) return null;

            IsRecording = false;
            _activeReplay.Telemetry = finalTelemetry;
            _activeReplay.Duration = finalTelemetry.Duration;
            LastCompletedReplay = _activeReplay;
            _activeReplay = null;

            return LastCompletedReplay;
        }

        public void CancelRecording()
        {
            IsRecording = false;
            _activeReplay = null;
        }
    }
}
