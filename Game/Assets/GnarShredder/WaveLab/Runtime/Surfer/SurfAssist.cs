using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// What the board does with a paddle request. The player owns the stroke —
    /// hold the stick forward and you paddle, ease off and you stop — so this
    /// no longer strokes on anyone's behalf. Its one remaining job is the
    /// sprint: when a set is stacking up astern, a paddling surfer digs harder
    /// without being asked, because "sprint" has no timing decision in it that
    /// the paddle hold doesn't already carry.
    ///
    /// Releasing means zero. An idle trim stroke used to run underneath
    /// everything, which both crept the board forward when nobody asked and
    /// kept <see cref="RiderPoseSolver"/> holding the rider prone.
    ///
    /// Pure decision logic — EditMode tests exercise it without a board.
    /// </summary>
    public static class SurfAssist
    {
        /// <summary>Where the sprint stops. Matched to the pose solver's own
        /// threshold: an unbounded sprint reaches 3.4 m/s on flat water, which
        /// would stand the rider up with no wave under them.</summary>
        public static float ReleaseSpeed => RiderPoseSolver.PopUpSpeed;

        /// <summary>Seaward wave height that counts as a set worth digging for.</summary>
        public const float CatchWaveHeight = AutoSurferLogic.CatchWaveHeight;

        public struct Assist
        {
            public float Paddle;
            public bool Sprint;
        }

        /// <param name="sitting">Legs in the water — no stroke at all.</param>
        /// <param name="paddle">What the player is asking for, 0 to 1. Zero is
        /// a real answer: it is how the rider gets to their feet.</param>
        /// <param name="speed">Board speed, which caps the sprint.</param>
        /// <param name="seawardWaveHeight">Surface height one probe seaward —
        /// a wave behind you is the only reason to sprint.</param>
        public static Assist Decide(bool sitting, float paddle, float speed, float seawardWaveHeight)
        {
            if (sitting || paddle <= 0f)
            {
                return default;
            }

            return new Assist
            {
                Paddle = Mathf.Clamp01(paddle),
                Sprint = seawardWaveHeight > CatchWaveHeight && speed < ReleaseSpeed
            };
        }
    }
}
