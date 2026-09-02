using UnityEngine;

namespace GnarShredder.WaveLab
{
    public enum RiderPose
    {
        Prone = 0,
        PopUp = 1,
        Riding = 2,
        Carving = 3,
        Sitting = 4
    }

    /// <summary>Pure pose selection from board state; EditMode tests exercise the thresholds.</summary>
    public static class RiderPoseSolver
    {
        // Above what a released board keeps after paddling — a wave has taken over.
        public const float PopUpSpeed = 2.6f;
        public const float RideSpeed = 3.4f;
        public const float CarveSteer = 0.35f;

        /// <param name="ridingWave">True only when the board is moving with the wave's
        /// travel direction — paddling out fast must never pop the rider up.</param>
        /// <param name="sitting">Sit input wins over everything: the surfer chose
        /// to sit, so no speed may stand them up until they release it.</param>
        /// <param name="paddling">You can't stand mid-stroke, so an active
        /// paddle blocks the pop-up and easing off is what lands it. It only
        /// blocks the *transition*: a rider already on their feet who digs a
        /// stroke to hold their line stays up.</param>
        /// <param name="standing">The pose from the previous tick, which is
        /// what makes the paddle gate one-way. Without it the solver has no
        /// memory, and every stroke taken mid-ride would flatten the rider
        /// back onto the deck.</param>
        public static RiderPose Select(
            float speed,
            float steerMagnitude,
            bool ridingWave,
            bool sitting = false,
            bool paddling = false,
            bool standing = false)
        {
            if (sitting)
            {
                return RiderPose.Sitting;
            }

            if ((paddling && !standing) || !ridingWave || speed < PopUpSpeed)
            {
                return RiderPose.Prone;
            }

            if (speed < RideSpeed)
            {
                return RiderPose.PopUp;
            }

            return Mathf.Abs(steerMagnitude) > CarveSteer ? RiderPose.Carving : RiderPose.Riding;
        }
    }
}
