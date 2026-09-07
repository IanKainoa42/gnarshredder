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

        // Onset thresholds are read against depth-averaged quantities, so the
        // classical kinematic criterion (crest particle speed reaching the phase
        // speed, Froude ~1) can never trip: the depth-averaged crest velocity of
        // a long wave is c * eta / h, i.e. Froude ~ eta / h, which sits near 0.5
        // for a wave as tall as the water is deep. With 0.95 a 2.5 m swell
        // crossed the 1.5 m reef shelf unbroken and only broke in the swash.
        // Both onset quantities are read against the same total depth h, so
        // Froude = eta / h is exactly half the ratio proxy 2 eta / h. The two
        // thresholds have to be set as a pair or the stricter one silently
        // becomes the only gate: 0.40 demanded ratio 0.80 and made the 0.70
        // ratio threshold dead code. Measured 2026-09-06 on the shipped Reef
        // preset (LipLatenessProbeTests): every steep-faced cell that had not
        // yet broken sat at Froude 0.30-0.40, so the face went vertical 24 m
        // before onset would fire — about five seconds of standing wall, the
        // "breaks a beat later" report. 0.35 is the partner of ratio 0.70.
        // The ratio proxy reads 0.64 at McCowan's H/d = 0.78 with a 0.6 H
        // crest, so 0.70 still trips a little past it — plunging territory —
        // instead of the 0.78 that needed H/d above 1.
        public static BreakerParameters Default => new BreakerParameters(
            0.70f,
            0.35f,
            0.35f,
            2,
            0.55f,
            0.02f,
            12,
            0.25f,
            0.35f,
            1.5f);
    }
}
