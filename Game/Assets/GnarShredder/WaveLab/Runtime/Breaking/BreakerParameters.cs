namespace GnarShredder.WaveLab
{
    public readonly struct BreakerParameters
    {
        public BreakerParameters(
            float onsetRatio,
            float onsetSlope,
            float onsetFroude,
            int onsetTicks,
            float exitRatio,
            float exitRollerEnergy,
            int exitTicks,
            float activeDuration,
            float collapsingDuration,
            float rollerHalfLife)
        {
            OnsetRatio = onsetRatio;
            OnsetSlope = onsetSlope;
            OnsetFroude = onsetFroude;
            OnsetTicks = onsetTicks;
            ExitRatio = exitRatio;
            ExitRollerEnergy = exitRollerEnergy;
            ExitTicks = exitTicks;
            ActiveDuration = activeDuration;
            CollapsingDuration = collapsingDuration;
            RollerHalfLife = rollerHalfLife;
        }

        public float OnsetRatio { get; }

        public float OnsetSlope { get; }

        public float OnsetFroude { get; }

        public int OnsetTicks { get; }

        public float ExitRatio { get; }

        public float ExitRollerEnergy { get; }

        public int ExitTicks { get; }

        public float ActiveDuration { get; }

        public float CollapsingDuration { get; }

        public float RollerHalfLife { get; }

        public static BreakerParameters Default => new BreakerParameters(
            0.78f,
            0.35f,
            0.95f,
            2,
            0.55f,
            0.02f,
            12,
            0.25f,
            0.35f,
            1.5f);
    }
}
