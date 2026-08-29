namespace GnarShredder.WaveLab
{
    public enum SurfControlState
    {
        Paddling,
        Popping,
        Standing,
        Recovering
    }

    public static class SurfControlStateExtensions
    {
        public static SurfControlState Advance(this SurfControlState state, bool paddleHeld, bool popHeld)
        {
            if (popHeld)
            {
                return SurfControlState.Popping;
            }

            if (state == SurfControlState.Popping)
            {
                return SurfControlState.Standing;
            }

            if (state == SurfControlState.Standing)
            {
                return SurfControlState.Standing;
            }

            return paddleHeld ? SurfControlState.Paddling : state;
        }
    }
}
