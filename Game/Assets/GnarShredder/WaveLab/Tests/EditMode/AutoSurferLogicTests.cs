using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class AutoSurferLogicTests
    {
        [Test]
        public void WaitingHoldsOnFlatWater()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Waiting, Flat(0f), Flat(0.02f), speed: 0f, faceSign: 1f, offsetFromStart: Vector2.zero);
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Waiting));
            Assert.That(decision.Paddle, Is.EqualTo(0f));
        }

        [Test]
        public void ApproachingWaveTriggersPaddling()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Waiting, Flat(0f), Flat(0.3f), speed: 0f, faceSign: 1f, offsetFromStart: Vector2.zero);
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Paddling));
            Assert.That(decision.Paddle, Is.EqualTo(1f));
            Assert.That(decision.TargetHeading.y, Is.GreaterThan(0f), "paddling must head shoreward");
        }

        [Test]
        public void PaddleSpeedTransitionsToRiding()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Paddling, Flat(0.3f), Flat(0.3f), speed: 3f, faceSign: 1f, offsetFromStart: new Vector2(0f, 2f));
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Riding));
        }

        [Test]
        public void MissedWaveReturnsToWaiting()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Paddling, Flat(0.01f), Flat(0.01f), speed: 0.5f, faceSign: 1f, offsetFromStart: Vector2.zero);
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Waiting));
        }

        [Test]
        public void RidingAnglesAlongTheFacePerPreset()
        {
            var right = AutoSurferLogic.Decide(
                SurferPhase.Riding, Flat(0.4f), Flat(0.2f), speed: 4f, faceSign: 1f, offsetFromStart: new Vector2(0f, 5f));
            var left = AutoSurferLogic.Decide(
                SurferPhase.Riding, Flat(0.4f), Flat(0.2f), speed: 4f, faceSign: -1f, offsetFromStart: new Vector2(0f, 5f));
            var straight = AutoSurferLogic.Decide(
                SurferPhase.Riding, Flat(0.4f), Flat(0.2f), speed: 4f, faceSign: 0f, offsetFromStart: new Vector2(0f, 5f));

            Assert.That(right.TargetHeading.x, Is.GreaterThan(0.3f));
            Assert.That(left.TargetHeading.x, Is.LessThan(-0.3f));
            Assert.That(straight.TargetHeading.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(right.TargetHeading.y, Is.GreaterThan(0f), "riding still moves shoreward");
        }

        [Test]
        public void StallEndsTheRideAndPaddlesBackOut()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Riding, Flat(0.05f), Flat(0.02f), speed: 0.3f, faceSign: 1f, offsetFromStart: new Vector2(0f, 12f));
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Recovering));
            Assert.That(decision.TargetHeading.y, Is.LessThan(0f), "recovery must head seaward");
            Assert.That(decision.Paddle, Is.GreaterThan(0f));
        }

        [Test]
        public void WaitingFarFromHomePaddlesBackInBothAxes()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Waiting, Flat(0f), Flat(0f), speed: 0.2f, faceSign: 1f, offsetFromStart: new Vector2(-10f, 3f));
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Recovering));
            Assert.That(decision.TargetHeading.x, Is.GreaterThan(0f), "must paddle back toward +X after drifting -X");
            Assert.That(decision.TargetHeading.y, Is.LessThan(0f), "must also head back seaward");
        }

        [Test]
        public void RecoveryCompletesBackAtTheTakeOffSpot()
        {
            var decision = AutoSurferLogic.Decide(
                SurferPhase.Recovering, Flat(0f), Flat(0f), speed: 1f, faceSign: 1f, offsetFromStart: new Vector2(0f, 0.5f));
            Assert.That(decision.Phase, Is.EqualTo(SurferPhase.Waiting));
        }

        private static WaveSample Flat(float surfaceHeight)
        {
            return new WaveSample(
                true, surfaceHeight, Vector3.up, Vector2.zero, 0f, Vector3.zero, 2f, Vector3.up,
                BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
        }
    }
}
