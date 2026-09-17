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

        /// <summary>Seeds the recording with frames captured before it began —
        /// the paddle-in and the take-off, buffered by the session — so the
        /// replay starts where the wave snapshot does rather than at the
        /// moment the rider stood up. The recording start moves back to the
        /// first of them.</summary>
        public void PrependFrames(IReadOnlyList<ReplayFrame> frames)
        {
            if (!IsRecording || _activeReplay == null || frames == null || frames.Count == 0) return;

            _activeReplay.Frames.InsertRange(0, frames);
            _activeReplay.StartTime = Mathf.Min(_activeReplay.StartTime, frames[0].SimTime);
        }

        public WaveReplayData FinishRecording(RideTelemetry finalTelemetry)
        {
            if (!IsRecording || _activeReplay == null) return null;

            IsRecording = false;
            _activeReplay.Telemetry = finalTelemetry;
            // The replay may run past the ride at both ends; its length is
            // the frames', not the score's.
            var frames = _activeReplay.Frames;
            _activeReplay.Duration = frames.Count > 0
                ? Mathf.Max(finalTelemetry.Duration, frames[frames.Count - 1].SimTime - _activeReplay.StartTime)
                : finalTelemetry.Duration;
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
