using UnityEngine;

namespace GnarShredder.WaveLab
{
    public readonly struct BreakerCellState
    {
        public BreakerCellState(
            BreakerPhase phase,
            float phaseAge,
            float rollerEnergy,
            int onsetTicks,
            int exitTicks,
            Vector2 direction = default)
        {
            Phase = phase;
            PhaseAge = phaseAge;
            RollerEnergy = Mathf.Max(0f, rollerEnergy);
            OnsetTicks = Mathf.Max(0, onsetTicks);
            ExitTicks = Mathf.Max(0, exitTicks);
            Direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.up;
        }

        public BreakerPhase Phase { get; }

        public float PhaseAge { get; }

        public float RollerEnergy { get; }

        public int OnsetTicks { get; }

        public int ExitTicks { get; }

        public Vector2 Direction { get; }

        public static BreakerCellState None => new BreakerCellState(BreakerPhase.None, 0f, 0f, 0, 0);
    }
}
