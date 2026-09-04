namespace GnarShredder.WaveLab
{
    public enum BathymetryPresetKind
    {
        BeachBreak = 0,
        RightPoint = 1,
        LeftPoint = 2,
        /// <summary>Deep water onto a 1:4 ledge and a shallow shelf: the
        /// Iribarren number lands in the plunging band, so the wave pitches
        /// instead of crumbling. Peels toward +x like the right point.</summary>
        Reef = 3
    }
}
