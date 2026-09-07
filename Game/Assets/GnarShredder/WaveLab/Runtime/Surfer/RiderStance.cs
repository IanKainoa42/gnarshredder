namespace GnarShredder.WaveLab
{
    /// <summary>Which foot the rider puts forward. Purely a mirror of the
    /// authored stance across the board's long axis — it never touches the
    /// board, the physics, or the peel direction the wave breaks in, so a
    /// goofy-footer on a right-hand point is riding backside exactly the way
    /// a real one would be.</summary>
    public enum RiderStance
    {
        /// <summary>Left foot forward: the pelvis yaws so the rider's back is
        /// to the board's left rail.</summary>
        Regular = 0,

        /// <summary>Right foot forward: the same stance mirrored.</summary>
        Goofy = 1
    }
}
