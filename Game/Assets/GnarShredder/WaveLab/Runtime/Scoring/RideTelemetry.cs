using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Telemetry snapshot and summary for a single wave ride.
    /// Pure value object with no engine dependencies.
    /// </summary>
    [Serializable]
    public struct RideTelemetry
    {
        [Tooltip("Simulation timestamp when the rider took off / stood up (s).")]
        public float StartTime;

        [Tooltip("Simulation timestamp when the ride ended (s).")]
        public float EndTime;

        [Tooltip("Total duration of the ride from takeoff to exit/fall (s).")]
        public float Duration;

        [Tooltip("Peak velocity magnitude across the water (m/s).")]
        public float TopSpeed;

        [Tooltip("Peak velocity converted to knots for authentic marine telemetry.")]
        public float TopSpeedKnots => TopSpeed * 1.94384f;

        [Tooltip("Total distance covered along the water surface (m).")]
        public float TotalDistance;

        [Tooltip("Cumulative time spent inside the barrel envelope (s).")]
        public float TotalTubeTime;

        [Tooltip("Longest uninterrupted single tube ride (s).")]
        public float LongestTubeTime;

        [Tooltip("Total time spent deep in the critical pocket (s).")]
        public float PocketTime;

        [Tooltip("Number of distinct aggressive carves or cutbacks.")]
        public int TurnCount;

        [Tooltip("Peak lateral acceleration achieved during rail carves (g).")]
        public float PeakCarveGForce;

        [Tooltip("Official 0.00 to 10.00 wave grade evaluated on speed, power, flow, and barrel depth.")]
        public float WaveScore;

        [Tooltip("True if the surfer kicked out cleanly; false if ended in a wipeout.")]
        public bool CompletedClean;

        public static RideTelemetry Empty => new RideTelemetry
        {
            StartTime = 0f,
            EndTime = 0f,
            Duration = 0f,
            TopSpeed = 0f,
            TotalDistance = 0f,
            TotalTubeTime = 0f,
            LongestTubeTime = 0f,
            PocketTime = 0f,
            TurnCount = 0,
            PeakCarveGForce = 0f,
            WaveScore = 0f,
            CompletedClean = false
        };
    }
}
