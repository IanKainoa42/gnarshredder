using UnityEngine;

namespace GnarShredder.WaveLab
{
    [System.Serializable]
    public readonly struct WaveSimulationSettings
    {
        public const float MinimumSwellHeight = 0.1f;
        /// <summary>
        /// Offshore swell, not face height. Past roughly 0.78 of the depth over
        /// the shelf the wave breaks regardless of how much swell is fed in, so
        /// the last of this range buys a heavier, earlier break rather than a
        /// taller face — a bigger face needs Tide as well, to give the shelf
        /// deeper water to break in.
        /// </summary>
        public const float MaximumSwellHeight = 5f;
        public const float MinimumSwellPeriod = 2f;
        public const float MaximumSwellPeriod = 20f;
        public const float MinimumDirectionDegrees = -45f;
        public const float MaximumDirectionDegrees = 45f;
        public const float MinimumTide = -1f;
        public const float MaximumTide = 3f;
        public const float MinimumGroupInterval = 1f;
        public const float MaximumGroupInterval = 60f;

        public readonly float SwellHeight;
        public readonly float SwellPeriod;
        public readonly float DirectionDegrees;
        public readonly float Tide;
        public readonly float GroupInterval;

        public WaveSimulationSettings(float height, float period, float direction, float tide, float interval)
        {
            SwellHeight = height;
            SwellPeriod = period;
            DirectionDegrees = direction;
            Tide = tide;
            GroupInterval = interval;
        }

        public WaveSimulationSettings Validated()
        {
            return new WaveSimulationSettings(
                ClampFinite(SwellHeight, MinimumSwellHeight, MaximumSwellHeight, MinimumSwellHeight),
                ClampFinite(SwellPeriod, MinimumSwellPeriod, MaximumSwellPeriod, 8f),
                ClampFinite(DirectionDegrees, MinimumDirectionDegrees, MaximumDirectionDegrees, 0f),
                ClampFinite(Tide, MinimumTide, MaximumTide, 0f),
                ClampFinite(GroupInterval, MinimumGroupInterval, MaximumGroupInterval, 12f));
        }

        private static float ClampFinite(float value, float minimum, float maximum, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value)
                ? fallback
                : Mathf.Clamp(value, minimum, maximum);
        }
    }
}
