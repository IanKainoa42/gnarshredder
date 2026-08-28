using System;

namespace GnarShredder.WaveLab
{
    public sealed class SimulationClock
    {
        public const int MaximumCatchUpTicks = 8;

        private readonly double _fixedDeltaTime;
        private double _accumulator;

        public SimulationClock(float fixedDeltaTime)
        {
            if (!IsFinitePositive(fixedDeltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(fixedDeltaTime));
            }

            _fixedDeltaTime = fixedDeltaTime;
        }

        public long Tick { get; private set; }

        public float FixedDeltaTime => (float)_fixedDeltaTime;

        public float Remainder => (float)_accumulator;

        public double SimulationTime => Tick * _fixedDeltaTime;

        public int Advance(float realDeltaTime, float timeScale)
        {
            if (!IsFiniteNonNegative(realDeltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(realDeltaTime));
            }

            if (!IsFiniteNonNegative(timeScale))
            {
                throw new ArgumentOutOfRangeException(nameof(timeScale));
            }

            _accumulator += (double)realDeltaTime * timeScale;

            var tolerance = _fixedDeltaTime * 1e-6;
            var availableTicks = (long)Math.Floor((_accumulator + tolerance) / _fixedDeltaTime);
            var emittedTicks = (int)Math.Min(availableTicks, MaximumCatchUpTicks);

            if (emittedTicks == 0)
            {
                return 0;
            }

            _accumulator -= emittedTicks * _fixedDeltaTime;
            if (_accumulator < tolerance)
            {
                _accumulator = 0d;
            }

            Tick += emittedTicks;
            return emittedTicks;
        }

        public void Reset(long tick = 0)
        {
            if (tick < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tick));
            }

            Tick = tick;
            _accumulator = 0d;
        }

        private static bool IsFinitePositive(float value)
        {
            return value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);
        }

        private static bool IsFiniteNonNegative(float value)
        {
            return value >= 0f && !float.IsInfinity(value) && !float.IsNaN(value);
        }
    }
}
