using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Where the hands and the feet end up. Every arm in the pose table was authored with
    /// its roll the wrong way round, which swung both hands across the chest
    /// and past the opposite hip — a rider with his arms folded into a
    /// straitjacket in all five poses. The reach is easy to get backwards by
    /// eye, because the roll that opens an arm is negative on the left and
    /// positive on the right, so this measures the hand instead of the angle.
    /// The sitting straddle had the same sign backwards and hung each leg down
    /// the opposite rail, so the legs are measured the same way.
    /// </summary>
    public sealed class RiderReachTests
    {
        private static readonly RiderPose[] AllPoses =
        {
            RiderPose.Prone, RiderPose.PopUp, RiderPose.Riding,
            RiderPose.Carving, RiderPose.Sitting,
        };

        private static readonly RiderStance[] BothStances =
        {
            RiderStance.Regular, RiderStance.Goofy,
        };

        private static void Hands(
            RiderPose pose, RiderStance stance, Vector2 shift, out Vector3 left, out Vector3 right)
        {
            StickRider.GetPoseTargets(
                pose, stance, out var pelvisPosition, out var pelvisEuler,
                out var armLeft, out var armRight, out var thigh, out var shin);
            var chest = Vector3.zero;
            StickRider.ApplyWeightShift(
                pose, shift, SurfboardTuning.Default.StanceOffset, ref pelvisPosition, ref pelvisEuler, ref chest,
                ref armLeft, ref armRight, ref thigh, ref shin);
            left = StickRider.HandOffset(armLeft, left: true);
            right = StickRider.HandOffset(armRight, left: false);
        }

        [Test]
        public void NeitherHandCrossesTheChest(
            [ValueSource(nameof(AllPoses))] RiderPose pose,
            [ValueSource(nameof(BothStances))] RiderStance stance)
        {
            // Swept over the whole weight shift, because the carve counterbalance
            // swings both arms the same way and it is the far end of that swing
            // that would fold one of them back across the body.
            for (var x = -1f; x <= 1.001f; x += 0.25f)
            {
                for (var y = -1f; y <= 1.001f; y += 0.5f)
                {
                    Hands(pose, stance, new Vector2(x, y), out var left, out var right);
                    Assert.That(left.x, Is.LessThan(0f), $"{pose} {stance} left hand crossed at shift ({x}, {y})");
                    Assert.That(right.x, Is.GreaterThan(0f), $"{pose} {stance} right hand crossed at shift ({x}, {y})");
                }
            }
        }

        [Test]
        public void TheArmsOpenOutsideTheShouldersInEveryPose(
            [ValueSource(nameof(AllPoses))] RiderPose pose)
        {
            // Not merely uncrossed: an arm that hangs dead straight down is
            // exactly at its shoulder, and a balancing surfer's hands are
            // outside that.
            Hands(pose, RiderStance.Regular, Vector2.zero, out var left, out var right);
            Assert.That(left.x, Is.LessThan(-StickRider.ShoulderHalfWidth), $"{pose} tucks the left arm in");
            Assert.That(right.x, Is.GreaterThan(StickRider.ShoulderHalfWidth), $"{pose} tucks the right arm in");
        }

        [Test]
        public void NeitherLegCrossesTheBoard(
            [ValueSource(nameof(AllPoses))] RiderPose pose,
            [ValueSource(nameof(BothStances))] RiderStance stance)
        {
            // A knee or a foot inboard of its own hip is a leg on its way to
            // the other rail. Measured in pelvis space, where the thigh euler
            // actually lives, so the stance yaw cannot launder a crossed leg
            // into a merely rotated one.
            for (var x = -1f; x <= 1.001f; x += 0.25f)
            {
                var shift = new Vector2(x, 0f);
                StickRider.GetPoseTargets(
                    pose, stance, out var pelvisPosition, out var pelvisEuler,
                    out var armLeft, out var armRight, out var thigh, out var shin);
                var chest = Vector3.zero;
                StickRider.ApplyWeightShift(
                    pose, shift, SurfboardTuning.Default.StanceOffset, ref pelvisPosition, ref pelvisEuler, ref chest,
                    ref armLeft, ref armRight, ref thigh, ref shin);

                StickRider.LegOffsets(thigh, shin, left: true, out var knee, out var foot);
                Assert.That(knee.x, Is.LessThanOrEqualTo(-StickRider.HipHalfWidth + 1e-4f),
                    $"{pose} {stance} pulls the left knee inboard at shift {x}");
                Assert.That(foot.x, Is.LessThanOrEqualTo(-StickRider.HipHalfWidth + 1e-4f),
                    $"{pose} {stance} pulls the left foot inboard at shift {x}");

                StickRider.LegOffsets(thigh, shin, left: false, out var kneeRight, out var footRight);
                Assert.That(kneeRight.x, Is.EqualTo(-knee.x).Within(1e-4f), "the legs are not mirror images");
                Assert.That(footRight.x, Is.EqualTo(-foot.x).Within(1e-4f), "the legs are not mirror images");
            }
        }

        [Test]
        public void SittingHangsBothLegsOverTheRails()
        {
            // The point of the pose: astride, with the legs in the water either
            // side rather than folded onto the deck or trailing off the tail.
            StickRider.GetPoseTargets(
                RiderPose.Sitting, RiderStance.Regular, out var pelvisPosition, out _,
                out _, out _, out var thigh, out var shin);
            StickRider.LegOffsets(thigh, shin, left: true, out var knee, out var foot);

            const float railHalfWidth = 0.275f;
            Assert.That(knee.x, Is.LessThan(-railHalfWidth), "the sitting knee is still over the deck");
            Assert.That(pelvisPosition.y + foot.y, Is.LessThan(0f), "the sitting foot never reaches the water");
            Assert.That(foot.z, Is.GreaterThan(-0.6f), "the sitting legs trail off the tail instead of hanging");
        }

        [Test]
        public void TheSittingRiderRestsOnTheDeckRatherThanHoveringOverIt()
        {
            // Sitting is the one pose GroundedPelvisHeight passes through
            // untouched, so its authored height is the final word and nothing
            // downstream catches a wrong one. A straddled hip is a hip resting
            // on the board, within a body's thickness of the deck the same way
            // the prone hip is.
            StickRider.GetPoseTargets(
                RiderPose.Sitting, RiderStance.Regular, out var sitting, out _, out _, out _, out _, out _);
            StickRider.GetPoseTargets(
                RiderPose.Prone, RiderStance.Regular, out var prone, out _, out _, out _, out _, out _);

            var seatAboveDeck = sitting.y - SurferRig.DeckTopAboveRider;
            Assert.That(seatAboveDeck, Is.GreaterThan(0f), "the sitting rider is inside his own board");
            Assert.That(seatAboveDeck, Is.LessThan(0.25f), $"the sitting hip floats {seatAboveDeck:F2} m over the deck");
            Assert.That(sitting.y, Is.LessThan(prone.y + 0.1f),
                "a straddled hip is no higher off the deck than a prone one");
        }

    }
}
