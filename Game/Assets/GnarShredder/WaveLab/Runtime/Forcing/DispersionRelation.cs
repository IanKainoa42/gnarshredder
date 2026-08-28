using System;

namespace GnarShredder.WaveLab
{
    public static class DispersionRelation
    {
        public const float Gravity = 9.80665f;

        public static float SolveWaveNumber(float period, float depth)
        {
            if (!IsFinitePositive(period))
            {
                throw new ArgumentOutOfRangeException(nameof(period));
            }

            if (!IsFinitePositive(depth))
            {
                throw new ArgumentOutOfRangeException(nameof(depth));
            }

            var omega = 2d * Math.PI / period;
            var omegaSquared = omega * omega;
            var waveNumber = omegaSquared / Gravity;

            for (var iteration = 0; iteration < 8; iteration++)
            {
                var kd = waveNumber * depth;
                var tanh = Math.Tanh(kd);
                var cosh = Math.Cosh(kd);
                var sechSquared = 1d / (cosh * cosh);
                var residual = Gravity * waveNumber * tanh - omegaSquared;
                var derivative = Gravity * (tanh + kd * sechSquared);

                waveNumber = Math.Max(1e-8, waveNumber - residual / derivative);
            }

            return (float)waveNumber;
        }

        private static bool IsFinitePositive(float value)
        {
            return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
