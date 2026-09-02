using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Semi-automatic paddling. Stroke rate is not something a touch player can
    /// meaningfully hold a button for — what matters is *when* you stop, because
    /// <see cref="RiderPoseSolver"/> keeps the rider prone for as long as the
    /// paddle is down. So the assist strokes on its own and the player's only
    /// paddle decision is the release (see <see cref="PoseButton"/>): let go too
    /// early and the wave hasn't got you, too late and you ride it out prone.
    ///
    /// Pure decision logic — EditMode tests exercise it without a board.
    /// </summary>
    public static class SurfAssist
    {
        /// <summary>Once the wave is carrying the board, the assist stops
        /// stroking so the pop-up can happen. Matched to the pose solver's own
        /// threshold — stroking past it would hold the rider on their belly.</summary>
        public const float ReleaseSpeed = RiderPoseSolver.PopUpSpeed;

        /// <summary>Seaward wave height that counts as a set worth going for.</summary>
        public const float CatchWaveHeight = AutoSurferLogic.CatchWaveHeight;

        /// <summary>Water under the board that counts as a wave actually having
        /// you. Lower than <see cref="CatchWaveHeight"/> — once you're on it
        /// you're riding the face, not sitting on the peak.</summary>
        public const float CaughtWaveHeight = CatchWaveHeight * 0.5f;

        /// <summary>Idle stroke with no wave around: not going anywhere fast,
        /// but enough way on the board for the steer torque to bite.</summary>
        public const float TrimPaddle = 0.25f;

        public struct Assist
        {
            public float Paddle;
            public bool Sprint;
        }

        /// <param name="sitting">Legs in the water — no stroke at all.</param>
        /// <param name="released">Player tapped to release the paddle; nothing
        /// strokes until the window expires, so the pop-up can land.</param>
        /// <param name="movingWithWave">Board is running with the wave rather
        /// than being shoved backward by whitewash.</param>
        /// <param name="seawardWaveHeight">Surface height one probe seaward —
        /// a wave behind you is the only reason to sprint.</param>
        /// <param name="localWaveHeight">Surface height under the board. Speed
        /// alone doesn't mean the wave has you: a sustained sprint tops out
        /// above <see cref="ReleaseSpeed"/> on its own, and without this the
        /// assist would cut the paddle and stand the rider up on flat water.</param>
        public static Assist Decide(
            bool sitting,
            bool released,
            float speed,
            bool movingWithWave,
            float seawardWaveHeight,
            float localWaveHeight)
        {
            if (sitting || released)
            {
                return default;
            }

            if (movingWithWave && speed >= ReleaseSpeed && localWaveHeight > CaughtWaveHeight)
            {
                return default;
            }

            // Sprint is the dig to get onto a wave, so it stops once the board
            // is already at catching speed — left running it would drive the
            // board past the pop-up threshold under its own power.
            if (seawardWaveHeight > CatchWaveHeight)
            {
                return new Assist { Paddle = 1f, Sprint = speed < ReleaseSpeed };
            }

            return new Assist { Paddle = TrimPaddle, Sprint = false };
        }
    }

    /// <summary>State for the single pose control: hold to sit, tap to release
    /// the paddle. Kept as a struct so the resolver stays pure.</summary>
    public struct PoseButtonState
    {
        public bool Down;
        public float DownTime;
        public bool HoldLatched;
    }

    /// <summary>
    /// One button, two gestures. Sit engages *at* the hold threshold while the
    /// finger is still down — waiting for the release would make the pivot
    /// unusable — and lifting before that threshold is a tap.
    /// </summary>
    public static class PoseButton
    {
        public const float HoldSeconds = 0.28f;

        /// <summary>How long a tap suppresses the paddle. Long enough for
        /// <see cref="StickRider"/> to confirm a ride (0.5 s of moving with the
        /// wave) and pop up; short enough that a mistimed tap costs you the
        /// wave rather than stalling you indefinitely.</summary>
        public const float ReleaseSeconds = 1.2f;

        public struct Result
        {
            public bool Sitting;
            public bool Tapped;
        }

        public static Result Advance(ref PoseButtonState state, bool pressed, float time)
        {
            var result = default(Result);

            if (pressed)
            {
                if (!state.Down)
                {
                    state.Down = true;
                    state.DownTime = time;
                    state.HoldLatched = false;
                }
                else if (!state.HoldLatched && time - state.DownTime >= HoldSeconds)
                {
                    state.HoldLatched = true;
                }
            }
            else if (state.Down)
            {
                state.Down = false;
                result.Tapped = !state.HoldLatched;
                state.HoldLatched = false;
            }

            result.Sitting = state.Down && state.HoldLatched;
            return result;
        }
    }
}
