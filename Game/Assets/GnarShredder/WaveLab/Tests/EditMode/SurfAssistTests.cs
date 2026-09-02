using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurfAssistTests
    {
        [Test]
        public void SittingStopsPaddlingEntirely()
        {
            var assist = SurfAssist.Decide(
                sitting: true, released: false, speed: 0f, movingWithWave: false,
                seawardWaveHeight: 1f, localWaveHeight: 1f);

            Assert.That(assist.Paddle, Is.EqualTo(0f));
            Assert.That(assist.Sprint, Is.False);
        }

        [Test]
        public void FlatWaterKeepsOnlyEnoughWayOnToSteer()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: 0f, movingWithWave: false,
                seawardWaveHeight: 0f, localWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.EqualTo(SurfAssist.TrimPaddle));
            Assert.That(assist.Sprint, Is.False);
        }

        [Test]
        public void WaveAsternDrawsAFullSprintingStroke()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: 0.5f, movingWithWave: false,
                seawardWaveHeight: SurfAssist.CatchWaveHeight + 0.05f, localWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.EqualTo(1f));
            Assert.That(assist.Sprint, Is.True);
        }

        // Sprint thrust alone tops out above the pop-up threshold, so leaving it
        // on past catching speed would drive the board up to a stand under its
        // own power with no wave involved.
        [Test]
        public void SprintStopsOnceTheBoardIsAlreadyAtCatchingSpeed()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: SurfAssist.ReleaseSpeed + 0.1f,
                movingWithWave: false, seawardWaveHeight: SurfAssist.CatchWaveHeight + 0.05f,
                localWaveHeight: 0f);

            Assert.That(assist.Sprint, Is.False);
            Assert.That(assist.Paddle, Is.EqualTo(1f), "still worth stroking for the set");
        }

        // The pose solver holds the rider prone while the paddle is down, so an
        // assist that kept stroking once the wave had the board would make
        // standing up impossible.
        [Test]
        public void StopsStrokingOnceTheWaveIsCarryingTheBoard()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: SurfAssist.ReleaseSpeed + 0.1f,
                movingWithWave: true, seawardWaveHeight: 1f, localWaveHeight: 0.5f);

            Assert.That(assist.Paddle, Is.EqualTo(0f));
        }

        [Test]
        public void SpeedWithoutTheWaveIsNotAReasonToStopStroking()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: SurfAssist.ReleaseSpeed + 2f,
                movingWithWave: false, seawardWaveHeight: 0f, localWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.GreaterThan(0f));
        }

        // Heading shoreward fast is not the same as being on a wave — on flat
        // water the assist must keep stroking so the rider stays prone.
        [Test]
        public void FlatWaterUnderTheBoardNeverCountsAsACaughtWave()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: false, speed: SurfAssist.ReleaseSpeed + 1f,
                movingWithWave: true, seawardWaveHeight: 0f, localWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.GreaterThan(0f));
        }

        [Test]
        public void TapReleaseSuppressesTheStrokeEvenWithASetOnTop()
        {
            var assist = SurfAssist.Decide(
                sitting: false, released: true, speed: 1f, movingWithWave: false,
                seawardWaveHeight: 1f, localWaveHeight: 1f);

            Assert.That(assist.Paddle, Is.EqualTo(0f));
            Assert.That(assist.Sprint, Is.False);
        }
    }

    public sealed class PoseButtonTests
    {
        [Test]
        public void ShortPressIsATapAndFiresOnRelease()
        {
            var state = default(PoseButtonState);

            var down = PoseButton.Advance(ref state, pressed: true, time: 0f);
            Assert.That(down.Tapped, Is.False, "a tap must not fire until the finger lifts");
            Assert.That(down.Sitting, Is.False);

            var up = PoseButton.Advance(ref state, pressed: false, time: 0.1f);
            Assert.That(up.Tapped, Is.True);
            Assert.That(up.Sitting, Is.False);
        }

        // Sitting has to engage under the finger, not on release, or pivoting to
        // face a set would be impossible.
        [Test]
        public void HoldEngagesSittingWhileStillHeld()
        {
            var state = default(PoseButtonState);
            PoseButton.Advance(ref state, pressed: true, time: 0f);

            var early = PoseButton.Advance(ref state, pressed: true, time: PoseButton.HoldSeconds * 0.5f);
            Assert.That(early.Sitting, Is.False);

            var held = PoseButton.Advance(ref state, pressed: true, time: PoseButton.HoldSeconds);
            Assert.That(held.Sitting, Is.True);

            var stillHeld = PoseButton.Advance(ref state, pressed: true, time: PoseButton.HoldSeconds + 5f);
            Assert.That(stillHeld.Sitting, Is.True);
        }

        [Test]
        public void ReleasingAHoldStandsUpWithoutFiringATap()
        {
            var state = default(PoseButtonState);
            PoseButton.Advance(ref state, pressed: true, time: 0f);
            PoseButton.Advance(ref state, pressed: true, time: PoseButton.HoldSeconds);

            var released = PoseButton.Advance(ref state, pressed: false, time: PoseButton.HoldSeconds + 0.1f);
            Assert.That(released.Sitting, Is.False);
            Assert.That(released.Tapped, Is.False, "ending a sit is not a paddle release");
        }

        // A finger can vanish from activeTouches without ever reporting an
        // Ended phase, so the resolver must treat "no longer pressed" as the
        // release edge rather than waiting for an explicit up event.
        [Test]
        public void DisappearingTouchStillCountsAsARelease()
        {
            var state = default(PoseButtonState);
            PoseButton.Advance(ref state, pressed: true, time: 0f);

            var vanished = PoseButton.Advance(ref state, pressed: false, time: 0.05f);
            Assert.That(vanished.Tapped, Is.True);
            Assert.That(state.Down, Is.False);
        }

        [Test]
        public void IdleFramesNeverFireAnything()
        {
            var state = default(PoseButtonState);

            for (var i = 0; i < 5; i++)
            {
                var result = PoseButton.Advance(ref state, pressed: false, time: i * 0.1f);
                Assert.That(result.Tapped, Is.False);
                Assert.That(result.Sitting, Is.False);
            }
        }

        [Test]
        public void ASecondTapAfterAHoldStillReadsAsATap()
        {
            var state = default(PoseButtonState);
            PoseButton.Advance(ref state, pressed: true, time: 0f);
            PoseButton.Advance(ref state, pressed: true, time: PoseButton.HoldSeconds);
            PoseButton.Advance(ref state, pressed: false, time: 1f);

            PoseButton.Advance(ref state, pressed: true, time: 2f);
            var tap = PoseButton.Advance(ref state, pressed: false, time: 2.1f);

            Assert.That(tap.Tapped, Is.True, "the hold latch must not survive into the next press");
        }
    }
}
