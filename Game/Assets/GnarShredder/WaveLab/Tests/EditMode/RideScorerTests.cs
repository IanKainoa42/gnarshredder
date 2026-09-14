using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class RideScorerTests
    {
        [Test]
        public void RideStartsWhenSurferStandsWithSufficientSpeed()
        {
            var scorer = new RideScorer();
            var pos = new Vector3(0, 0, 10);
            var vel = new Vector3(0, 0, 3f);

            // Prone paddling: should not trigger ride start
            scorer.Step(0.016f, 1.0f, pos, vel, 0f, RiderPose.Prone, false, false, false);
            Assert.That(scorer.IsActive, Is.False);

            // Pop to feet and stand up: should activate ride
            scorer.Step(0.016f, 1.02f, pos, vel, 0f, RiderPose.Riding, false, false, false);
            Assert.That(scorer.IsActive, Is.True);
            Assert.That(scorer.CurrentTelemetry.StartTime, Is.EqualTo(1.02f));
        }

        [Test]
        public void RideAccumulatesTubeTimeAndScoresBarrel()
        {
            var scorer = new RideScorer();
            var pos = new Vector3(0, 0, 10);
            var vel = new Vector3(0, 0, 4f);

            scorer.Step(0.1f, 1.0f, pos, vel, 0f, RiderPose.Riding, false, false, false);

            // 2 seconds in the tube
            for (var i = 0; i < 20; i++)
            {
                scorer.Step(0.1f, 1.1f + i * 0.1f, pos, vel, 0f, RiderPose.Riding, false, inTube: true, inPocket: true);
            }

            Assert.That(scorer.CurrentTelemetry.TotalTubeTime, Is.EqualTo(2.0f).Within(0.01f));
            Assert.That(scorer.CurrentTelemetry.LongestTubeTime, Is.EqualTo(2.0f).Within(0.01f));
            Assert.That(scorer.CurrentTelemetry.PocketTime, Is.EqualTo(2.0f).Within(0.01f));
        }

        [Test]
        public void WipeoutPenalizesScoreAndEndsRide()
        {
            var scorer = new RideScorer();
            var pos = new Vector3(0, 0, 10);
            var vel = new Vector3(0, 0, 4f);
            RideTelemetry completedTelemetry = default;
            var rideEnded = false;

            scorer.OnRideCompleted += telemetry =>
            {
                completedTelemetry = telemetry;
                rideEnded = true;
            };

            scorer.Step(0.1f, 1.0f, pos, vel, 0f, RiderPose.Riding, false, false, false);
            scorer.Step(0.1f, 1.1f, pos, vel, 0.5f, RiderPose.Carving, false, false, false);

            // Wipeout occurs
            scorer.Step(0.1f, 1.2f, pos, Vector3.zero, 0f, RiderPose.Prone, isWiped: true, false, false);

            Assert.That(rideEnded, Is.True);
            Assert.That(scorer.IsActive, Is.False);
            Assert.That(completedTelemetry.CompletedClean, Is.False);
            Assert.That(completedTelemetry.WaveScore, Is.LessThanOrEqualTo(4.5f));
        }

        [Test]
        public void CleanExitRewardsHighScoreForDeepTubeAndCarves()
        {
            var telemetry = new RideTelemetry
            {
                Duration = 12.0f,
                TotalDistance = 35.0f,
                TopSpeed = 8.5f,
                LongestTubeTime = 3.0f,
                PocketTime = 5.0f,
                TurnCount = 4,
                PeakCarveGForce = 1.8f,
                CompletedClean = true
            };

            var score = RideScorer.CalculateWaveScore(ref telemetry);

            // Should be an excellent ride (8.0+)
            Assert.That(score, Is.GreaterThan(8.0f));
            Assert.That(score, Is.LessThanOrEqualTo(10.0f));
        }
    }
}
