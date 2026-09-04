using NUnit.Framework;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurfAssistTests
    {
        [Test]
        public void SittingStopsTheStrokeEvenWithTheStickForward()
        {
            var assist = SurfAssist.Decide(
                sitting: true, paddle: 1f, speed: 0f, seawardWaveHeight: 1f);

            Assert.That(assist.Paddle, Is.EqualTo(0f));
            Assert.That(assist.Sprint, Is.False);
        }

        [Test]
        public void ReleasingTheStickMeansNoStrokeAtAll()
        {
            var assist = SurfAssist.Decide(
                sitting: false, paddle: 0f, speed: 1f, seawardWaveHeight: 1f);

            Assert.That(assist.Paddle, Is.EqualTo(0f),
                "an idle trim stroke would creep the board and hold the rider prone");
            Assert.That(assist.Sprint, Is.False);
        }

        [Test]
        public void PartialDeflectionPassesStraightThrough()
        {
            var assist = SurfAssist.Decide(
                sitting: false, paddle: 0.4f, speed: 0f, seawardWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.EqualTo(0.4f).Within(1e-4f));
        }

        [Test]
        public void OverDeflectionIsClampedToAFullStroke()
        {
            var assist = SurfAssist.Decide(
                sitting: false, paddle: 3f, speed: 0f, seawardWaveHeight: 0f);

            Assert.That(assist.Paddle, Is.EqualTo(1f));
        }

        [Test]
        public void SprintOnlyFiresWithASetAstern()
        {
            var flat = SurfAssist.Decide(
                sitting: false, paddle: 1f, speed: 0f, seawardWaveHeight: 0f);
            var set = SurfAssist.Decide(
                sitting: false, paddle: 1f, speed: 0f,
                seawardWaveHeight: SurfAssist.CatchWaveHeight + 0.05f);

            Assert.That(flat.Sprint, Is.False);
            Assert.That(set.Sprint, Is.True);
        }

        [Test]
        public void SprintStopsOnceTheBoardIsAlreadyAtCatchingSpeed()
        {
            var assist = SurfAssist.Decide(
                sitting: false, paddle: 1f, speed: SurfAssist.ReleaseSpeed + 0.1f,
                seawardWaveHeight: SurfAssist.CatchWaveHeight + 0.05f);

            Assert.That(assist.Sprint, Is.False,
                "an unbounded sprint outruns the pop-up threshold on flat water");
            Assert.That(assist.Paddle, Is.EqualTo(1f), "still stroking, just not digging");
        }

        [Test]
        public void SprintNeverFiresWithoutAStroke()
        {
            var assist = SurfAssist.Decide(
                sitting: false, paddle: 0f, speed: 0f,
                seawardWaveHeight: SurfAssist.CatchWaveHeight + 1f);

            Assert.That(assist.Sprint, Is.False, "the assist amplifies a stroke, it does not start one");
        }

        [Test]
        public void SprintCeilingMatchesThePopUpThreshold()
        {
            Assert.That(SurfAssist.ReleaseSpeed, Is.EqualTo(RiderPoseSolver.PopUpSpeed));
        }
    }
}
