using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// The rider's soles must sit on the deck, never inside it. Every standing
    /// pose was authored by eye and three of them put the feet through the
    /// board; this is the guard that keeps them out.
    /// </summary>
    public sealed class RiderFootPlantTests
    {
        private const float Deck = SurferRig.DeckTopAboveRider;

        private static readonly RiderPose[] Standing =
        {
            RiderPose.Prone, RiderPose.PopUp, RiderPose.Riding, RiderPose.Carving,
        };

        private static float SoleHeight(RiderPose pose, float weightShiftDip = 0f)
        {
            StickRider.GetPoseTargets(pose, out var position, out var pelvisEuler, out _, out _, out var thigh, out var shin);
            var height = StickRider.GroundedPelvisHeight(
                pose, position.y - weightShiftDip, pelvisEuler.x, thigh.x, shin.x);
            return height - StickRider.FootDrop(pelvisEuler.x, thigh.x, shin.x);
        }

        [Test]
        public void TheDeckSurfaceIsDerivedFromTheBoardItBuilds()
        {
            Assert.That(SurferRig.DeckTopAboveRider, Is.EqualTo(0.03f).Within(1e-5f),
                "slab centre 0.05 + half of 0.08 thickness, minus the 0.06 rider root");
        }

        [Test]
        public void EveryStandingPoseKeepsItsSolesOnTheDeck([ValueSource(nameof(Standing))] RiderPose pose)
        {
            Assert.That(SoleHeight(pose), Is.GreaterThanOrEqualTo(Deck - 1e-4f),
                $"{pose} plants its feet below the deck");
        }

        [Test]
        public void LeaningAllTheWayForwardStillKeepsTheSolesOnTheDeck([ValueSource(nameof(Standing))] RiderPose pose)
        {
            // ApplyPose drops the hips 4 cm at full forward weight shift.
            Assert.That(SoleHeight(pose, 0.04f), Is.GreaterThanOrEqualTo(Deck - 1e-4f),
                $"{pose} sinks through the deck under a full forward lean");
        }

        // A pump stroke has to read as a crouch: the hips really go down once
        // the feet are stood back on the deck, and the soles stay on it.
        [Test]
        public void APumpStrokeSinksTheHipsWithTheFeetOnTheDeck(
            [Values(RiderPose.PopUp, RiderPose.Riding, RiderPose.Carving)] RiderPose pose)
        {
            StickRider.GetPoseTargets(pose, out var position, out var pelvis, out _, out _, out var thigh, out var shin);
            var upright = StickRider.GroundedPelvisHeight(pose, position.y, pelvis.x, thigh.x, shin.x);

            StickRider.ApplyPump(pose, 1f, ref position, ref thigh, ref shin);
            var crouched = StickRider.GroundedPelvisHeight(pose, position.y, pelvis.x, thigh.x, shin.x);
            var sole = crouched - StickRider.FootDrop(pelvis.x, thigh.x, shin.x);

            Assert.That(crouched, Is.LessThan(upright - 0.03f), $"{pose} does not visibly sink into a pump");
            Assert.That(sole, Is.GreaterThanOrEqualTo(Deck - 1e-4f), $"{pose} pumps its feet through the deck");
        }

        [Test]
        public void PumpingLeavesLyingAndSittingAlone(
            [Values(RiderPose.Prone, RiderPose.Sitting)] RiderPose pose)
        {
            StickRider.GetPoseTargets(pose, out var position, out _, out _, out _, out var thigh, out var shin);
            var before = (position, thigh, shin);
            StickRider.ApplyPump(pose, 1f, ref position, ref thigh, ref shin);
            Assert.That((position, thigh, shin), Is.EqualTo(before));
        }

        [Test]
        public void TheAuthoredRidingStanceWouldHaveClipped()
        {
            // Documents the bug this guard exists for: the art's own numbers put
            // the soles 19 cm inside the board. If this ever stops being true the
            // pose was re-authored and the clamp is no longer doing the work.
            StickRider.GetPoseTargets(RiderPose.Riding, out var position, out var pelvis, out _, out _, out var thigh, out var shin);
            var authoredSole = position.y - StickRider.FootDrop(pelvis.x, thigh.x, shin.x);
            Assert.That(authoredSole, Is.LessThan(Deck));
        }

        [Test]
        public void SittingIsLeftToDangle()
        {
            Assert.That(StickRider.PlantsItsFeet(RiderPose.Sitting), Is.False,
                "the straddle hangs a leg over each rail on purpose");
            StickRider.GetPoseTargets(RiderPose.Sitting, out var position, out var pelvis, out _, out _, out var thigh, out var shin);
            Assert.That(
                StickRider.GroundedPelvisHeight(RiderPose.Sitting, position.y, pelvis.x, thigh.x, shin.x),
                Is.EqualTo(position.y).Within(1e-6f));
        }

        [Test]
        public void FootDropIsTheSummedPitchOfTheLegChain()
        {
            // A straight leg hanging from an upright pelvis drops its full length.
            Assert.That(StickRider.FootDrop(0f, 0f, 0f),
                Is.EqualTo(StickRider.ThighLength + StickRider.ShinLength).Within(1e-5f));
            // Folded flat at the knee, the shin comes back up the thigh.
            Assert.That(StickRider.FootDrop(0f, 0f, 180f),
                Is.EqualTo(StickRider.ThighLength - StickRider.ShinLength).Within(1e-5f));
            // Pelvis pitch and thigh pitch are interchangeable: only the sum turns
            // the chain, which is what lets the surf stance's yaw drop out.
            Assert.That(StickRider.FootDrop(20f, -50f, 30f),
                Is.EqualTo(StickRider.FootDrop(0f, -30f, 30f)).Within(1e-5f));
        }

        /// <summary>The visual lift raises the board and the rider by the same
        /// amount, so the plane the feet stand on is unmoved in rider-local
        /// space. If the two ever drift apart the rider walks through the deck
        /// or hovers over it, and neither shows up in a lift constant read on
        /// its own.</summary>
        [Test]
        public void VisualLiftMovesTheBoardAndTheRiderTogether()
        {
            var deck = SurferRig.DeckCentreHeight + SurferRig.VisualLift;
            var rider = SurferRig.RiderRootHeight + SurferRig.VisualLift;
            Assert.That(
                deck + SurferRig.DeckThickness * 0.5f - rider,
                Is.EqualTo(SurferRig.DeckTopAboveRider).Within(1e-5f),
                "the lift moved the deck out from under the rider's feet");
        }
    }
}
