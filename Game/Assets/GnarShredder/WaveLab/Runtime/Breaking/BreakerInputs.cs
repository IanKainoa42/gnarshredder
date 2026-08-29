using UnityEngine;

namespace GnarShredder.WaveLab
{
    public readonly struct BreakerInputs
    {
        public BreakerInputs(
            float waveHeightDepthRatio,
            float frontFaceSlope,
            float froudeNumber,
            Vector2 direction = default)
        {
            WaveHeightDepthRatio = waveHeightDepthRatio;
            FrontFaceSlope = frontFaceSlope;
            FroudeNumber = froudeNumber;
            Direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.up;
        }

        public float WaveHeightDepthRatio { get; }

        public float FrontFaceSlope { get; }

        public float FroudeNumber { get; }

        public Vector2 Direction { get; }
    }
}
