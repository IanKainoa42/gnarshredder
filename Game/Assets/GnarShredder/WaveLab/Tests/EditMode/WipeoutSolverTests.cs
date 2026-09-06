using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// "Hard to fall, but you can still completely biff it." These tests are
    /// that sentence written as numbers: ordinary riding never drains the meter,
    /// a spike is survivable, and a genuine disaster empties it in well under a
    /// second.
    /// </summary>
    public sealed class WipeoutSolverTests
    {
        private static float Drain(float stress, float seconds, float steps = 60f)
        {
            var balance = 1f;
            var deltaTime = seconds / steps;
            for (var step = 0; step < steps; step++)
            {
                balance = WipeoutSolver.Step(balance, stress, deltaTime);
            }

            return balance;
        }

        [Test]
        public void ARideOnTheRailCostsNothing()
        {
            // Board banked 40 degrees off the face at 7 m/s with half lock on:
            // a committed turn, and a rider holds one of these all day.
            var stress = WipeoutSolver.Stress(
                Quaternion.Euler(0f, 0f, 40f) * Vector3.up, Vector3.up,
                submergedFraction: 0.4f, rollerEnergy: 0.01f, steer: 0.5f, speed: 7f);
            Assert.That(stress, Is.LessThanOrEqualTo(WipeoutSolver.Tolerance));
            Assert.That(WipeoutSolver.SecondsToFall(stress), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void ABriefSpikePastTheLimitIsSurvivable()
        {
            // A third past the limit, held for a full second. Over half the
            // meter is still there — you make this mistake and ride out of it.
            Assert.That(Drain(WipeoutSolver.Tolerance * 1.33f, 1f), Is.GreaterThan(0.5f));
            // And you would have to hold it for two full seconds to go down.
            Assert.That(WipeoutSolver.SecondsToFall(WipeoutSolver.Tolerance * 1.33f), Is.GreaterThan(2f));
        }

        [Test]
        public void CleanRidingBanksTheMeterBackInsideAFewSeconds()
        {
            var balance = 0f;
            for (var step = 0; step < 120; step++)
            {
                balance = WipeoutSolver.Step(balance, 0f, 1f / 60f);
            }

            Assert.That(balance, Is.EqualTo(1f).Within(1e-4f), "two seconds of clean riding must refill it");
        }

        [Test]
        public void RecoveryNeverOvershootsAFullMeter()
        {
            Assert.That(WipeoutSolver.Step(1f, 0f, 10f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(WipeoutSolver.Step(0.1f, 99f, 10f), Is.EqualTo(0f).Within(1e-6f));
        }

        [Test]
        public void GoingOverTheFallsEmptiesTheMeterFast()
        {
            // Board on its side, nose buried, in living whitewater: the biff.
            var stress = WipeoutSolver.Stress(
                Quaternion.Euler(0f, 0f, 95f) * Vector3.up, Vector3.up,
                submergedFraction: 0.95f, rollerEnergy: 0.09f, steer: 0.2f, speed: 6f);
            Assert.That(stress, Is.GreaterThan(2f));
            Assert.That(WipeoutSolver.SecondsToFall(stress), Is.LessThan(0.6f));
            Assert.That(Drain(stress, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void AFallInProgressOutlivesTheStanceThatStartedIt()
        {
            var grace = WipeoutSolver.StepGrace(0f, standing: true, deltaTime: 1f / 60f);
            Assert.That(grace, Is.EqualTo(WipeoutSolver.StandGraceSeconds));

            // Standing ends. The window has to still be open a moment later,
            // because a rider mid-fall is no longer in a standing pose.
            for (var step = 0; step < 12; step++)
            {
                grace = WipeoutSolver.StepGrace(grace, standing: false, deltaTime: 1f / 60f);
            }

            Assert.That(grace, Is.GreaterThan(0f), "0.2 s after letting go the fall is still live");

            for (var step = 0; step < 40; step++)
            {
                grace = WipeoutSolver.StepGrace(grace, standing: false, deltaTime: 1f / 60f);
            }

            Assert.That(grace, Is.EqualTo(0f), "and it closes, so a paddler never accrues stress");
        }

        [Test]
        public void ABoreThatStopsTheBoardStillTakesTheRider()
        {
            // The whole reason the window exists. Whitewater deep enough to
            // biff a rider is also deep enough to drag the board under
            // RiderPoseSolver.DropSpeed, which drops the pose to prone. Gate
            // the drain on this tick's pose alone and the bore cancels its own
            // stress on the frame it bites, handing back a full meter.
            var stress = WipeoutSolver.Stress(
                Quaternion.Euler(0f, 0f, 70f) * Vector3.up, Vector3.up,
                submergedFraction: 0.9f, rollerEnergy: 0.1f, steer: 0f, speed: 1f);
            Assert.That(stress, Is.GreaterThan(WipeoutSolver.Tolerance));

            var balance = 1f;
            var grace = WipeoutSolver.StandGraceSeconds;
            var deltaTime = 1f / 60f;
            var standing = true;
            var fellAfter = float.PositiveInfinity;
            for (var step = 0; step < 60 && balance > 0f; step++)
            {
                // The board bogs down a tenth of a second in.
                if (step == 6)
                {
                    standing = false;
                }

                grace = WipeoutSolver.StepGrace(grace, standing, deltaTime);
                var footed = standing || grace > 0f;
                balance = WipeoutSolver.Step(balance, footed ? stress : 0f, deltaTime);
                if (balance <= 0f)
                {
                    fellAfter = (step + 1) * deltaTime;
                }
            }

            Assert.That(balance, Is.EqualTo(0f), "the bore takes them, prone pose or not");
            Assert.That(fellAfter, Is.LessThan(WipeoutSolver.StandGraceSeconds),
                "and inside the window, so the fall never needs the pose back");
        }

        [Test]
        public void LeanIsMeasuredAgainstTheWaveNotTheSky()
        {
            // A board lying flat on a 40-degree face is not leaning at all. If
            // this were measured against gravity, every steep drop would be a
            // wipeout waiting on the clock.
            var face = Quaternion.Euler(40f, 0f, 0f) * Vector3.up;
            Assert.That(WipeoutSolver.LeanStress(face, face), Is.EqualTo(0f));
            Assert.That(WipeoutSolver.LeanStress(face, Vector3.up), Is.EqualTo(0f),
                "40 degrees is still inside what a rider holds");
            Assert.That(WipeoutSolver.LeanStress(Vector3.up, face), Is.EqualTo(0f));
        }

        [Test]
        public void EachCauseCanFellARiderOnItsOwn()
        {
            Assert.That(WipeoutSolver.LeanStress(Quaternion.Euler(0f, 0f, 90f) * Vector3.up, Vector3.up),
                Is.GreaterThan(WipeoutSolver.Tolerance), "on its ear");
            Assert.That(WipeoutSolver.PearlStress(1f), Is.GreaterThan(WipeoutSolver.Tolerance), "buried");
            Assert.That(WipeoutSolver.BoreStress(0.09f), Is.GreaterThan(WipeoutSolver.Tolerance), "run over");
            Assert.That(WipeoutSolver.CarveStress(1f, 13f), Is.GreaterThan(WipeoutSolver.Tolerance), "full lock at speed");
        }

        [Test]
        public void EverydayValuesOfEachCauseAreFree()
        {
            Assert.That(WipeoutSolver.LeanStress(Quaternion.Euler(0f, 0f, 44f) * Vector3.up, Vector3.up), Is.EqualTo(0f));
            Assert.That(WipeoutSolver.PearlStress(0.5f), Is.EqualTo(0f), "the board rests about a quarter under");
            Assert.That(WipeoutSolver.BoreStress(0.02f), Is.EqualTo(0f), "spray off a crest is not a bore");
            Assert.That(WipeoutSolver.CarveStress(1f, 6f), Is.EqualTo(0f), "full lock at pop-up speed");
            Assert.That(WipeoutSolver.CarveStress(0.3f, 12f), Is.EqualTo(0f), "trimming fast in a straight line");
        }

        [Test]
        public void TwoTroublesTogetherAreWorseThanEitherAlone()
        {
            var upright = Vector3.up;
            var onTheRail = Quaternion.Euler(0f, 0f, 72f) * Vector3.up;
            var leanOnly = WipeoutSolver.Stress(onTheRail, upright, 0.3f, 0f, 0f, 0f);
            var pearlOnly = WipeoutSolver.Stress(upright, upright, 0.94f, 0f, 0f, 0f);
            var both = WipeoutSolver.Stress(onTheRail, upright, 0.94f, 0f, 0f, 0f);
            Assert.That(both, Is.GreaterThan(Mathf.Max(leanOnly, pearlOnly)));
            Assert.That(both, Is.LessThan(leanOnly + pearlOnly), "one mistake at a time stays survivable");
        }

        [Test]
        public void OnlyPosesWithWeightOnTheFeetCanFall()
        {
            Assert.That(StickRider.StandsOnTheBoard(RiderPose.Riding), Is.True);
            Assert.That(StickRider.StandsOnTheBoard(RiderPose.Carving), Is.True);
            Assert.That(StickRider.StandsOnTheBoard(RiderPose.PopUp), Is.True);
            Assert.That(StickRider.StandsOnTheBoard(RiderPose.Prone), Is.False);
            Assert.That(StickRider.StandsOnTheBoard(RiderPose.Sitting), Is.False);
            Assert.That(WaveLabCamera.IsStanding(RiderPose.Riding), Is.True,
                "the camera and the wipeout must agree on what standing is");
            Assert.That(WaveLabCamera.IsStanding(RiderPose.Prone), Is.False);
        }
    }
}
