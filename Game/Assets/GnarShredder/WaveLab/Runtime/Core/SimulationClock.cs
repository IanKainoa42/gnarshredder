using System;

namespace GnarShredder.WaveLab
{
    public sealed class SimulationClock
    {
        /// <summary>Ticks one frame may run. A device that cannot finish a
        /// tick inside a display frame must run slower than real time, not
        /// pile up work: at eight, an iPad that missed one frame ran every
        /// frame at the cap, 200 ms each (2026-09-03).</summary>
        public const int MaximumCatchUpTicks = 2;

        private readonly double _fixedDeltaTime;
        private readonly int _maxCatchUpTicks;
        private double _accumulator;

        public SimulationClock(float fixedDeltaTime, int maxCatchUpTicks = MaximumCatchUpTicks)
        {
            if (!IsFinitePositive(fixedDeltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(fixedDeltaTime));
            }

            if (maxCatchUpTicks < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCatchUpTicks));
            }

            _fixedDeltaTime = fixedDeltaTime;
            _maxCatchUpTicks = maxCatchUpTicks;
        }

        public long Tick { get; private set; }

        public float FixedDeltaTime => (float)_fixedDeltaTime;

        public int MaxCatchUpTicks => _maxCatchUpTicks;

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
            var emittedTicks = (int)Math.Min(availableTicks, _maxCatchUpTicks);

            if (emittedTicks == 0)
            {
                return 0;
            }

            _accumulator -= emittedTicks * _fixedDeltaTime;
            if (_accumulator < tolerance)
            {
                _accumulator = 0d;
            }
            else if (_accumulator > _fixedDeltaTime)
            {
                // Time beyond one more tick is dropped rather than owed, so a
                // hitch costs one heavy frame and a slow device settles at
                // one or two ticks per frame instead of always at the cap.
                _accumulator = _fixedDeltaTime;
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
