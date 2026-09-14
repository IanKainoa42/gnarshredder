using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Lightweight sample recorded at 30/60 Hz during a ride.
    /// Stores the visual and spatial state of the board and rider.
    /// </summary>
    [Serializable]
    public struct ReplayFrame
    {
        public float SimTime;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Steer;
        public RiderPose Pose;
        public bool Wiped;
        public bool InTube;
    }

    /// <summary>
    /// Complete deterministic data payload for a single wave ride.
    /// Allows re-simulating and re-framing the ride from any camera angle.
    /// </summary>
    [Serializable]
    public sealed class WaveReplayData
    {
        public BathymetryPresetKind Preset;
        public float SwellHeight;
        public float SwellPeriod;
        public float DirectionDegrees;
        public float Tide;
        public float GroupInterval;
        public float StartTime;
        public float Duration;
        public RideTelemetry Telemetry;
        public WaveLabCamera.ViewMode OriginalCameraMode;
        public List<ReplayFrame> Frames = new List<ReplayFrame>();

        public bool IsValid => Frames != null && Frames.Count > 0;

        public ReplayFrame Sample(float time)
        {
            if (Frames.Count == 0) return default;
            if (time <= Frames[0].SimTime) return Frames[0];
            if (time >= Frames[Frames.Count - 1].SimTime) return Frames[Frames.Count - 1];

            // Binary search to find adjacent frames
            var low = 0;
            var high = Frames.Count - 1;
            while (low <= high)
            {
                var mid = (low + high) / 2;
                if (Frames[mid].SimTime < time)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            var indexA = Mathf.Clamp(high, 0, Frames.Count - 1);
            var indexB = Mathf.Clamp(low, 0, Frames.Count - 1);
            if (indexA == indexB) return Frames[indexA];

            var frameA = Frames[indexA];
            var frameB = Frames[indexB];
            var span = frameB.SimTime - frameA.SimTime;
            var t = span > 1e-5f ? Mathf.Clamp01((time - frameA.SimTime) / span) : 0f;

            return new ReplayFrame
            {
                SimTime = time,
                Position = Vector3.Lerp(frameA.Position, frameB.Position, t),
                Rotation = Quaternion.Slerp(frameA.Rotation, frameB.Rotation, t),
                Steer = Mathf.Lerp(frameA.Steer, frameB.Steer, t),
                Pose = t < 0.5f ? frameA.Pose : frameB.Pose,
                Wiped = t < 0.5f ? frameA.Wiped : frameB.Wiped,
                InTube = t < 0.5f ? frameA.InTube : frameB.InTube
            };
        }
    }
}
