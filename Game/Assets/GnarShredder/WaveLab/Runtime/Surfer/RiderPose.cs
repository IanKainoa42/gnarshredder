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
        /// <summary>Below this the ride is over and the rider goes back down.
        /// Well under <see cref="PopUpSpeed"/> on purpose: the gap between the
        /// two is the hysteresis that lets a rider ride a wave out instead of
        /// being dropped by one slow frame.</summary>
        public const float DropSpeed = 1.2f;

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
            bool standing = false,
            bool alreadyStanding = false)
        {
            if (sitting)
            {
                return RiderPose.Sitting;
            }

            // Getting up is hard; staying up is not. Standing costs a confirmed
            // wave and PopUpSpeed, but once the rider is on their feet only
            // DropSpeed puts them back down — the ride ends when the water runs
            // out from under it, not the first frame the face goes soft, the
            // roller lulls, or a hand touches the water. Re-deriving the pose
            // from scratch every frame is what made a caught wave flicker the
            // rider prone and then sit them down.
            if (alreadyStanding)
            {
                if (speed < DropSpeed)
                {
                    return RiderPose.Prone;
                }
            }
            else if ((paddling && !standing) || !ridingWave || speed < PopUpSpeed)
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
