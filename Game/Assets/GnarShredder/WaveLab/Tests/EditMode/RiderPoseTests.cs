using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class RiderPoseTests
    {
        // Standing is an input, not a consequence of going fast, so every case
        // that expects the rider on their feet has to ask for it.
        private const bool Asked = true;

        [Test]
        public void SlowBoardKeepsRiderProne()
        {
            Assert.That(RiderPoseSolver.Select(0.5f, 0f, true, standing: Asked),
                Is.EqualTo(RiderPose.Prone));
        }

        [Test]
        public void FastPaddleOutAgainstTheWaveStaysProne()
        {
            Assert.That(RiderPoseSolver.Select(5f, 0f, false, standing: Asked),
                Is.EqualTo(RiderPose.Prone),
                "moving against the wave direction must never pop the rider up");
        }

        [Test]
        public void SprintPaddleSpeedStaysProne()
        {
            Assert.That(RiderPoseSolver.Select(1.9f, 0f, true, standing: Asked),
                Is.EqualTo(RiderPose.Prone));
        }

        [Test]
        public void GoingFastOnAWaveIsNotEnoughOnItsOwn()
        {
            // The complaint this encodes: "this guy just pops up any time we're
            // going fast, even if we're paddling out." Speed and a wave used to
            // be the whole test, so the rider stood themselves up and the stand
            // cue on the HUD was prompting for an input nothing required.
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.RideSpeed + 2f, 0f, true, standing: false),
                Is.EqualTo(RiderPose.Prone),
                "the rider may not leave the deck without being asked to");
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.RideSpeed + 2f, 0f, true, standing: Asked),
                Is.Not.EqualTo(RiderPose.Prone),
                "and asking, on a wave, with the speed, has to work");
        }

        [Test]
        public void TheStandRequestIsOnlyNeededToGetUp()
        {
            // Releasing the button mid-ride must not drop the rider: once up,
            // last tick's pose carries them and only DropSpeed ends it.
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, true, standing: false, alreadyStanding: true),
                Is.EqualTo(RiderPose.Riding),
                "a tap stands you up; you do not have to hold it for the whole wave");
        }

        [Test]
        public void IntermediateSpeedPopsUp()
        {
            Assert.That(RiderPoseSolver.Select(3f, 0f, true, standing: Asked),
                Is.EqualTo(RiderPose.PopUp));
        }

        [Test]
        public void FastStraightLineRides()
        {
            Assert.That(RiderPoseSolver.Select(3.6f, 0.1f, true, standing: Asked),
                Is.EqualTo(RiderPose.Riding));
        }

        [Test]
        public void HardSteerCarvesInBothDirections()
        {
            Assert.That(RiderPoseSolver.Select(3.6f, 0.6f, true, standing: Asked),
                Is.EqualTo(RiderPose.Carving));
            Assert.That(RiderPoseSolver.Select(3.6f, -0.6f, true, standing: Asked),
                Is.EqualTo(RiderPose.Carving));
        }

        [Test]
        public void EveryTakeOffPassesThroughTheCrouch()
        {
            // Ian asked for "an intermediate position — like a squat, duck, or
            // kind of grabbing the rails" instead of standing all the way up in
            // one go. The crouch pose was always authored; it was selected by
            // speed alone, so a fast take-off skipped it entirely.
            var fast = RiderPoseSolver.RideSpeed + 3f;
            Assert.That(
                RiderPoseSolver.Select(fast, 0f, true, standing: Asked,
                    alreadyStanding: true, sinceStood: 0f),
                Is.EqualTo(RiderPose.PopUp),
                "the first instant on your feet is a crouch however fast the board is");
            Assert.That(
                RiderPoseSolver.Select(fast, 0.9f, true, standing: Asked,
                    alreadyStanding: true, sinceStood: RiderPoseSolver.CrouchSeconds * 0.5f),
                Is.EqualTo(RiderPose.PopUp),
                "and a hard carve inside the crouch window does not cut it short");
            Assert.That(
                RiderPoseSolver.Select(fast, 0f, true, standing: Asked,
                    alreadyStanding: true, sinceStood: RiderPoseSolver.CrouchSeconds + 0.01f),
                Is.EqualTo(RiderPose.Riding),
                "and it does end — the crouch is a stage, not a stance");
        }

        [Test]
        public void TheCrouchIsLongEnoughToSeeAndShortEnoughToRideOut()
        {
            Assert.That(RiderPoseSolver.CrouchSeconds, Is.GreaterThan(0.25f),
                "shorter than a few frames and the stage may as well not exist");
            Assert.That(RiderPoseSolver.CrouchSeconds, Is.LessThan(1.5f),
                "longer and the rider is stuck in a squat down the whole face");
        }

        [Test]
        public void TheCrouchNeverOutranksLosingTheWave()
        {
            Assert.That(
                RiderPoseSolver.Select(RiderPoseSolver.DropSpeed - 0.1f, 0f, true,
                    standing: Asked, alreadyStanding: true, sinceStood: 0f),
                Is.EqualTo(RiderPose.Prone),
                "a crouch you are holding when the water runs out is still a wipe");
        }

        [Test]
        public void StandNeverBeatsSitting()
        {
            Assert.That(
                RiderPoseSolver.Select(5f, 0f, true, sitting: true, standing: Asked),
                Is.EqualTo(RiderPose.Sitting),
                "pulling the stick back wins over a button still held from before");
        }

        [Test]
        public void SittingWinsAtAnySpeed()
        {
            Assert.That(RiderPoseSolver.Select(0.2f, 0f, false, sitting: true),
                Is.EqualTo(RiderPose.Sitting));
            Assert.That(RiderPoseSolver.Select(5f, 0.6f, true, sitting: true, standing: Asked),
                Is.EqualTo(RiderPose.Sitting),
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
                RiderPoseSolver.Select(RiderPoseSolver.DropSpeed - 0.1f, 0f, true,
                    alreadyStanding: true),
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
                RiderPoseSolver.Select(1.5f, 0f, false, standing: Asked),
                Is.EqualTo(RiderPose.Prone),
                "the stand request is a commitment to a wave, not a levitation button");
        }
    }
}
