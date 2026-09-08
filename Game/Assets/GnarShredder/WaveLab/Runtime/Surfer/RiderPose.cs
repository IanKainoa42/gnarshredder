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
        public static float PopUpSpeed => ControlTuning.PopUpSpeed;
        /// <summary>Below this the ride is over and the rider goes back down.
        /// Well under <see cref="PopUpSpeed"/> on purpose: the gap between the
        /// two is the hysteresis that lets a rider ride a wave out instead of
        /// being dropped by one slow frame.</summary>
        public static float DropSpeed => ControlTuning.DropSpeed;

        public const float RideSpeed = 3.4f;
        public const float CarveSteer = 0.35f;

        /// <summary>How long the rider stays folded in the pop-up crouch before
        /// the solver will let them stand tall, however fast the board is going.
        /// Standing up is two movements — a crouch with the hands still on the
        /// rails, then the legs — and a fast takeoff used to skip straight past
        /// the first one because the crouch was selected by speed alone.</summary>
        public static float CrouchSeconds => ControlTuning.CrouchSeconds;

        /// <param name="ridingWave">True only when the board is moving with the wave's
        /// travel direction — paddling out fast must never pop the rider up.</param>
        /// <param name="sitting">Sit input wins over everything: the surfer chose
        /// to sit, so no speed may stand them up until they release it.</param>
        /// <param name="standing">The stand request — the button, the swipe, or
        /// last tick's own pose fed back. **Required** for the prone-to-feet
        /// transition. It used to only unblock standing mid-stroke, so speed
        /// plus a wave stood the rider up on their own and the rider popped up
        /// unbidden any time the board ran fast; committing to the wave is now
        /// an input the player makes, which is what the on-screen stand cue has
        /// always claimed. Once up it is last tick's pose, which is what lets
        /// the solver switch to its ride-it-out threshold — merging the two
        /// would let the button cheat past the wave check.</param>
        /// <param name="sinceStood">Seconds the rider has been on their feet.
        /// Under <see cref="CrouchSeconds"/> the pose is held at
        /// <see cref="RiderPose.PopUp"/>. The default says the crouch is long
        /// past, so a caller that does not track the stand keeps the old
        /// speed-only behaviour.</param>
        public static RiderPose Select(
            float speed,
            float steerMagnitude,
            bool ridingWave,
            bool sitting = false,
            bool standing = false,
            bool alreadyStanding = false,
            float sinceStood = float.MaxValue)
        {
            if (sitting)
            {
                return RiderPose.Sitting;
            }

            // Getting up is hard; staying up is not. Standing costs a stand
            // request, a confirmed wave and PopUpSpeed, but once on their feet only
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
            else if (!standing || !ridingWave || speed < PopUpSpeed)
            {
                return RiderPose.Prone;
            }

            // The crouch is a stage of standing up, not a slow speed. Holding it
            // for its own span is what makes the pop-up read as a pop-up rather
            // than the rider blinking upright.
            if (sinceStood < CrouchSeconds || speed < RideSpeed)
            {
                return RiderPose.PopUp;
            }

            return Mathf.Abs(steerMagnitude) > CarveSteer ? RiderPose.Carving : RiderPose.Riding;
        }
    }
}
