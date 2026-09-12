using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// "Getting hit by barrels and staying standing up" was the complaint. These
    /// tests are the answer written as numbers: the lip on your chest takes you,
    /// the lip on your ankles does not, a bigger wave hits harder, and the deep
    /// seat inside the tube is the safe place on the whole wave.
    /// </summary>
    public sealed class LipImpactTests
    {
        [SetUp]
        public void Reset()
        {
            BarrelLipBuilder.ResetToDefaults();
            LipImpact.ResetToDefaults();
            WipeoutSolver.ResetToDefaults();
        }

        /// <summary>A lip thrown by a wave of this face height, rooted at z = 0
        /// and travelling shoreward. The trough it lands in is the zero height,
        /// so every body position below reads as metres above the flat.</summary>
        private static LipColumn Lip(float faceHeight, float faceLength, float curl = 1f)
        {
            return new LipColumn
            {
                HasLip = true,
                CrestZ = 0f,
                Eta = faceHeight,
                TroughEta = 0f,
                Radius = faceLength * BarrelLipBuilder.RadiusPerFace,
                Curl = curl,
                FaceLength = faceLength,
                Direction = new Vector2(0f, 1f)
            };
        }

        /// <summary>Where that lip lands, metres shoreward of the crest.</summary>
        private static float Plunge(in LipColumn column)
        {
            return BarrelLipBuilder.HorizontalRadius(column) *
                   BarrelLipBuilder.CentreForward * Mathf.Clamp01(column.Curl);
        }

        private static LipHit Hit(
            in LipColumn column, float along, float feet,
            float height = 1.5f, float riderSpeed = 2f, float celerity = 6f)
        {
            return LipImpact.Measure(
                column,
                Vector2.zero,
                new Vector3(0f, 0f, along),
                feet,
                feet + height,
                new Vector3(0f, 0f, riderSpeed),
                celerity);
        }

        [Test]
        public void AFullBarrelToTheChestTakesTheRiderOutright()
        {
            // Head-high-plus wave, rider standing in the trough exactly where
            // the lip comes down. This is the case that used to cost nothing.
            var lip = Lip(faceHeight: 2f, faceLength: 4f);
            var hit = Hit(lip, Plunge(lip), feet: 0f);
            Assert.That(hit.BodyFraction, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(WipeoutSolver.Knockdown(hit.Severity), Is.True,
                "the lip landing on a standing rider has to end the ride");
        }

        [Test]
        public void DeepInTheTubeIsTheSafestPlaceOnTheWave()
        {
            var lip = Lip(faceHeight: 2f, faceLength: 4f);
            var hit = Hit(lip, Plunge(lip) - 1.5f, feet: 0f);
            Assert.That(hit.Touches, Is.False,
                "getting deep has to be a reward, not a trap");
        }

        [Test]
        public void WaterComingDownSomewhereElseCostsNothing()
        {
            var lip = Lip(faceHeight: 2f, faceLength: 4f);
            var outFront = Hit(lip, Plunge(lip) + 6f, feet: 0f);
            Assert.That(outFront.Touches, Is.False);
            var outTheBack = Hit(lip, -5f, feet: 0f);
            Assert.That(outTheBack.Touches, Is.False);
        }

        [Test]
        public void ALipThatPassesOverheadWithoutTouchingYouCostsNothing()
        {
            // Small wave, rider standing high on the face: the curtain tops out
            // below their feet. "How much of it is hitting my body" is zero.
            var lip = Lip(faceHeight: 0.5f, faceLength: 1.2f);
            var hit = Hit(lip, Plunge(lip), feet: 1.4f);
            Assert.That(hit.BodyFraction, Is.EqualTo(0f));
            Assert.That(hit.Touches, Is.False);
        }

        [Test]
        public void ASmallWavesLipOnlyStaggersARider()
        {
            var lip = Lip(faceHeight: 0.5f, faceLength: 1.2f);
            var hit = Hit(lip, Plunge(lip), feet: 0f);
            Assert.That(WipeoutSolver.Knockdown(hit.Severity), Is.False);
            Assert.That(WipeoutSolver.Staggers(hit.Severity), Is.True,
                "a knee-high lip breaks the stance, it does not end the ride");
        }

        [Test]
        public void TheBiggerTheWaveTheHarderTheSameHitLands()
        {
            var small = Lip(faceHeight: 0.8f, faceLength: 1.8f);
            var big = Lip(faceHeight: 2.6f, faceLength: 5f);
            var smallHit = Hit(small, Plunge(small), feet: 0f);
            var bigHit = Hit(big, Plunge(big), feet: 0f);
            Assert.That(bigHit.Severity, Is.GreaterThan(smallHit.Severity));
            Assert.That(bigHit.WaveSize, Is.GreaterThan(smallHit.WaveSize));
        }

        [Test]
        public void TheMoreOfTheBodyItCoversTheHarderItHits()
        {
            // Same wave, same place in the throw: one rider standing in the
            // curtain to the chest, the other with it round their ankles.
            var lip = Lip(faceHeight: 0.8f, faceLength: 1.8f);
            var buried = Hit(lip, Plunge(lip), feet: 0f);
            var ankles = Hit(lip, Plunge(lip), feet: 0.72f);
            Assert.That(buried.BodyFraction, Is.GreaterThan(ankles.BodyFraction));
            Assert.That(buried.Severity, Is.GreaterThan(ankles.Severity));
        }

        [Test]
        public void RacingTheSectionTurnsAKnockdownIntoAClip()
        {
            var lip = Lip(faceHeight: 2f, faceLength: 4f);
            var stalled = Hit(lip, Plunge(lip), feet: 0f, riderSpeed: 0f);
            var flying = Hit(lip, Plunge(lip), feet: 0f, riderSpeed: 9f);
            Assert.That(WipeoutSolver.Knockdown(stalled.Severity), Is.True);
            Assert.That(WipeoutSolver.Knockdown(flying.Severity), Is.False);
            Assert.That(flying.Closing, Is.EqualTo(0f),
                "a rider outrunning the water is not being overtaken by it");
        }

        [Test]
        public void AnUnthrownCrestIsNotALip()
        {
            var flat = Lip(faceHeight: 2f, faceLength: 4f, curl: 0f);
            Assert.That(Hit(flat, 0.5f, feet: 0f).Touches, Is.False);
            var gone = Lip(faceHeight: 2f, faceLength: 4f);
            gone.HasLip = false;
            Assert.That(Hit(gone, Plunge(gone), feet: 0f).Touches, Is.False);
        }

        [Test]
        public void TheKnockdownNeverGoesThroughTheBalanceMeter()
        {
            // The square-law drain exists so no spike throws a rider. A barrel
            // is the one spike that must, so it bypasses the meter entirely
            // rather than fighting the curve that protects against it.
            var severity = WipeoutSolver.KnockdownSeverity + 0.01f;
            Assert.That(WipeoutSolver.StepLipHit(1f, severity, 1f / 60f), Is.EqualTo(0f));
        }

        [Test]
        public void OneClipIsSurvivableAndTwoInARowAreNot()
        {
            var severity = (WipeoutSolver.StaggerSeverity + WipeoutSolver.KnockdownSeverity) * 0.5f;
            var balance = Hold(1f, severity, seconds: 0.5f);
            Assert.That(balance, Is.GreaterThan(0f), "one clip has to be ridable");
            Assert.That(Hold(balance, severity, seconds: 0.5f), Is.EqualTo(0f),
                "taking a second one on a half-empty meter is a fall");
        }

        [Test]
        public void SprayOnTheBackCostsNothingAtAll()
        {
            var balance = Hold(1f, WipeoutSolver.StaggerSeverity * 0.5f, seconds: 3f);
            Assert.That(balance, Is.EqualTo(1f));
        }

        [Test]
        public void AHarderHitIsThrownFurtherSpunFasterAndHeldUnderLonger()
        {
            var clip = WipeoutSolver.Impact(WipeoutSolver.StaggerSeverity);
            var barrel = WipeoutSolver.Impact(WipeoutSolver.SeverityCeiling);
            Assert.That(WipeoutSolver.ThrowFor(barrel), Is.GreaterThan(WipeoutSolver.ThrowFor(clip) * 2f));
            Assert.That(WipeoutSolver.SpinFor(barrel), Is.GreaterThan(WipeoutSolver.SpinFor(clip) * 2f));
            Assert.That(WipeoutSolver.RecoveryFor(barrel), Is.GreaterThan(WipeoutSolver.RecoveryFor(clip) * 2f));
            Assert.That(WipeoutSolver.RecoveryFor(barrel),
                Is.EqualTo(WipeoutSolver.MaxRecoverySeconds).Within(1e-3f));
        }

        [Test]
        public void AFallOffTheMeterAloneStillCarriesTheWeightItAlwaysDid()
        {
            // Pearling or catching a rail is not a stumble. These used to be
            // fixed at 1.6 m/s, 320 deg/s and 2.5 s, and scaling the tumble by
            // impact must not quietly downgrade them.
            var impact = WipeoutSolver.BaseImpact;
            Assert.That(WipeoutSolver.ThrowFor(impact), Is.GreaterThanOrEqualTo(1.6f));
            Assert.That(WipeoutSolver.SpinFor(impact), Is.GreaterThanOrEqualTo(320f));
            Assert.That(WipeoutSolver.RecoveryFor(impact), Is.InRange(2f, 3f));
        }

        private static float Hold(float balance, float severity, float seconds, int steps = 30)
        {
            var deltaTime = seconds / steps;
            for (var step = 0; step < steps; step++)
            {
                balance = WipeoutSolver.StepLipHit(balance, severity, deltaTime);
            }

            return balance;
        }
    }
}
