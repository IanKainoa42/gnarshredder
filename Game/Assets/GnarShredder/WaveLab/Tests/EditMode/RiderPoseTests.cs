using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class RiderPoseTests
    {
        [Test]
        public void SlowBoardKeepsRiderProne()
        {
            Assert.That(RiderPoseSolver.Select(0.5f, 0f, true), Is.EqualTo(RiderPose.Prone));
        }

        [Test]
        public void FastPaddleOutAgainstTheWaveStaysProne()
        {
            Assert.That(RiderPoseSolver.Select(5f, 0f, false), Is.EqualTo(RiderPose.Prone),
                "moving against the wave direction must never pop the rider up");
        }

        [Test]
        public void SprintPaddleSpeedStaysProne()
        {
            Assert.That(RiderPoseSolver.Select(1.9f, 0f, true), Is.EqualTo(RiderPose.Prone));
        }

        [Test]
        public void IntermediateSpeedPopsUp()
        {
            Assert.That(RiderPoseSolver.Select(3f, 0f, true), Is.EqualTo(RiderPose.PopUp));
        }

        [Test]
        public void FastStraightLineRides()
        {
            Assert.That(RiderPoseSolver.Select(3.6f, 0.1f, true), Is.EqualTo(RiderPose.Riding));
        }

        [Test]
        public void HardSteerCarvesInBothDirections()
        {
            Assert.That(RiderPoseSolver.Select(3.6f, 0.6f, true), Is.EqualTo(RiderPose.Carving));
            Assert.That(RiderPoseSolver.Select(3.6f, -0.6f, true), Is.EqualTo(RiderPose.Carving));
        }

        [Test]
        public void PaddlingHoldsTheRiderProneUntilReleased()
        {
            Assert.That(RiderPoseSolver.Select(5f, 0f, true, paddling: true), Is.EqualTo(RiderPose.Prone),
                "the last strokes down the face happen on the belly");
            Assert.That(RiderPoseSolver.Select(5f, 0f, true, paddling: false), Is.EqualTo(RiderPose.Riding),
                "releasing the paddle with the wave under the board is the pop-up");
        }

        [Test]
        public void AStrokeTakenMidRideDoesNotFlattenTheRider()
        {
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, true, paddling: true, standing: true),
                Is.EqualTo(RiderPose.Riding),
                "hold-to-paddle means the stick is forward often; that must not undo a pop-up");
        }

        [Test]
        public void BeingUpAlreadyStillDoesNotSurviveLosingTheWave()
        {
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, false, paddling: false, standing: true),
                Is.EqualTo(RiderPose.Prone),
                "the standing feedback only relaxes the paddle gate, nothing else");
            Assert.That(
                RiderPoseSolver.Select(1f, 0f, true, paddling: false, standing: true),
                Is.EqualTo(RiderPose.Prone),
                "and it never outranks the speed threshold");
        }

        [Test]
        public void HoldingStandBringsTheRiderUpMidStroke()
        {
            // The stand button feeds the same `standing` input the previous-pose
            // feedback does, which is what lets it beat the paddle gate without
            // making the player let go of the stick first.
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.RideSpeed + 1f, 0f, true,
                    paddling: true, standing: false),
                Is.EqualTo(RiderPose.Prone),
                "a stroke alone still keeps you down");
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.RideSpeed + 1f, 0f, true,
                    paddling: true, standing: true),
                Is.EqualTo(RiderPose.Riding));
        }

        [Test]
        public void StandNeverBeatsSitting()
        {
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, true, sitting: true, standing: true),
                Is.EqualTo(RiderPose.Sitting),
                "pulling the stick back wins over a button still held from before");
        }

        [Test]
        public void SittingWinsAtAnySpeed()
        {
            Assert.That(RiderPoseSolver.Select(0.2f, 0f, false, sitting: true), Is.EqualTo(RiderPose.Sitting));
            Assert.That(RiderPoseSolver.Select(5f, 0.6f, true, sitting: true), Is.EqualTo(RiderPose.Sitting),
                "the surfer chose to sit; no speed may stand them up");
        }

        [Test]
        public void RiderStaysUpThroughASlowFrameOnceStanding()
        {
            // The complaint this encodes: a caught wave dropped the rider the
            // first frame the face went soft. Below PopUpSpeed but above
            // DropSpeed is exactly that frame, and a standing rider rides it.
            var slow = (RiderPoseSolver.PopUpSpeed + RiderPoseSolver.DropSpeed) * 0.5f;
            Assert.That(
                RiderPoseSolver.Select(slow, 0f, false, alreadyStanding: true),
                Is.Not.EqualTo(RiderPose.Prone),
                "a standing rider must ride out a lull, not be dropped by it");
        }

        [Test]
        public void RiderStaysUpWhenTheWaveConfirmationLapses()
        {
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, false, alreadyStanding: true),
                Is.EqualTo(RiderPose.Riding),
                "losing the ride confirmation mid-ride must not knock a rider down");
        }

        [Test]
        public void RiderGoesDownWhenTheRideActuallyDies()
        {
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.DropSpeed - 0.1f, 0f, true, alreadyStanding: true),
                Is.EqualTo(RiderPose.Prone),
                "the ride still has to end once the water runs out from under it");
        }

        [Test]
        public void StandingHasHysteresis()
        {
            Assert.That(RiderPoseSolver.DropSpeed, Is.LessThan(RiderPoseSolver.PopUpSpeed),
                "the exit threshold must sit below the entry threshold or the pose flickers");
        }

        [Test]
        public void HoldingStandCannotStandARiderOnFlatWater()
        {
            Assert.That(
                RiderPoseSolver.Select(1.5f, 0f, false, standing: true),
                Is.EqualTo(RiderPose.Prone),
                "the stand request unblocks a stroke, it does not bypass the wave check");
        }

    }
}
