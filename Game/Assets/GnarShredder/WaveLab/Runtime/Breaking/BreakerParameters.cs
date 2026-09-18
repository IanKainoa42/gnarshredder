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
        //
        // Because Froude and the ratio are one measurement scaled by 2, slope
        // is the only independent onset gate, and at 0.35 it was refusing 88.5%
        // of the cells that had already passed the other two (LipLatenessProbe,
        // 2026-09-07: 447852 onset candidates, 11.5% admitted; of the cells
        // failing exactly one gate, 61.7% failed slope). Slope here is a
        // one-cell eta difference over cell size, so a real face spread across
        // eight cells of a 0.375 m grid reads far flatter than it looks — 0.35
        // is 19 degrees measured per cell, not per face. 0.25 admits 22%.
        // Cells passing all three gates yet still unclassified: exactly 0, so
        // OnsetTicks/MinCellRun were never the holdout. Breaking cell-ticks
        // move +19.7/+10.6/+5.9/+2.6% across the four probe sea states — the
        // gain lands on the small waves that were standing up as skinny walls
        // and barely touches the big ones that already broke — with peak roller
        // energy flat (0.095/0.101/0.101/0.106), so foam does not blow out.
        public static BreakerParameters Default => new BreakerParameters(
            0.60f,
            0.18f,
            0.30f,
            2,
            0.50f,
            0.015f,
            12,
            0.65f,
            0.50f,
            1.8f);
    }
}
