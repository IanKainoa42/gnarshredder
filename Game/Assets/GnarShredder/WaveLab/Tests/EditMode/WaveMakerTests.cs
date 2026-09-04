using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveMakerTests
    {
        [Test]
        public void DispersionSolverSatisfiesGravityWaveEquation()
        {
            var waveNumber = DispersionRelation.SolveWaveNumber(8f, 7f);
            var omega = 2f * Mathf.PI / 8f;

            Assert.That(
                omega * omega,
                Is.EqualTo(DispersionRelation.Gravity * waveNumber * (float)System.Math.Tanh(waveNumber * 7f)).Within(1e-5f));
        }

        [Test]
        public void SameSeedAndTickProduceSameBoundary()
        {
            var settings = new WaveSimulationSettings(1.5f, 8f, 20f, 0f, 24f).Validated();

            var first = new WaveMaker(settings, 7f, 42).Sample(15f, 123.0);
            var second = new WaveMaker(settings, 7f, 42).Sample(15f, 123.0);

            Assert.That(second.SurfaceElevation, Is.EqualTo(first.SurfaceElevation));
            Assert.That(second.NormalVelocity, Is.EqualTo(first.NormalVelocity));
        }

        [Test]
        public void EnvelopeRampsAndNeverExceedsRequestedAmplitude()
        {
            var settings = new WaveSimulationSettings(2f, 4f, 0f, 0f, 12f).Validated();
            var maker = new WaveMaker(settings, 7f, 7);

            Assert.That(maker.EnvelopeAt(0.0), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(maker.EnvelopeAt(4.0), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(maker.EnvelopeAt(8.0), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(maker.EnvelopeAt(12.0), Is.EqualTo(0f).Within(1e-6f));

            // The crest carries the bound second harmonic above half the swell
            // height; nothing may exceed that.
            var crest = 1f + maker.SecondOrderAmplitude;
            Assert.That(maker.SecondOrderAmplitude, Is.GreaterThan(0f).And.LessThan(0.5f));
            for (var sample = 0; sample <= 1200; sample++)
            {
                Assert.That(Mathf.Abs(maker.Sample(0f, sample * 0.01).SurfaceElevation), Is.LessThanOrEqualTo(crest + 1e-6f));
            }
        }

        [Test]
        public void PaddleDrivesTheStokesBoundHarmonic()
        {
            // Deep water (k d = 3.1): Stokes gives eta2 = k a^2 / 2 and a crest
            // of a + eta2 whenever the fundamental peaks.
            var settings = new WaveSimulationSettings(2f, 3f, 0f, 0f, 24f).Validated();
            var maker = new WaveMaker(settings, 7f, 3, continuous: true);
            var waveNumber = DispersionRelation.SolveWaveNumber(3f, 7f);
            Assert.That(maker.SecondOrderAmplitude, Is.EqualTo(0.5f * waveNumber).Within(0.05f * waveNumber));

            var highest = float.NegativeInfinity;
            var lowest = float.PositiveInfinity;
            for (var sample = 0; sample <= 3000; sample++)
            {
                var elevation = maker.Sample(0f, 10.0 + sample * 0.001).SurfaceElevation;
                highest = Mathf.Max(highest, elevation);
                lowest = Mathf.Min(lowest, elevation);
            }

            Assert.That(highest, Is.EqualTo(1f + maker.SecondOrderAmplitude).Within(1e-3f));
            Assert.That(lowest, Is.EqualTo(-1f + maker.SecondOrderAmplitude).Within(1e-3f));
        }

        [Test]
        public void ShallowPaddleHarmonicMatchesTheShallowWaterLimit()
        {
            // k d = 0.29: eta2 -> 3 a^2 / (4 k^2 d^3) to within a tenth.
            var settings = new WaveSimulationSettings(0.1f, 10f, 0f, 0f, 60f).Validated();
            var maker = new WaveMaker(settings, 2f, 3, continuous: true);
            var waveNumber = DispersionRelation.SolveWaveNumber(10f, 2f);
            var shallow = 0.75f * 0.0025f / (waveNumber * waveNumber * 8f);
            Assert.That(maker.SecondOrderAmplitude, Is.EqualTo(shallow).Within(0.1f * shallow));

            // Past Stokes validity (Ursell ~200) the harmonic is capped at
            // half the fundamental instead of swamping it.
            var steep = new WaveMaker(new WaveSimulationSettings(0.2f, 20f, 0f, 0f, 60f).Validated(), 2f, 3, continuous: true);
            Assert.That(steep.SecondOrderAmplitude, Is.EqualTo(0.05f).Within(1e-6f));
        }

        [Test]
        public void ZeroDirectionHasNoAlongshorePhaseShift()
        {
            var settings = new WaveSimulationSettings(1f, 8f, 0f, 0f, 24f).Validated();
            var maker = new WaveMaker(settings, 7f, 42);

            Assert.That(maker.Sample(-50f, 5.0).SurfaceElevation, Is.EqualTo(maker.Sample(50f, 5.0).SurfaceElevation));
        }

        [Test]
        public void ContinuousPaddleRampsUpOnceAndHoldsFullAmplitude()
        {
            var settings = new WaveSimulationSettings(1f, 8f, 0f, 0f, 24f).Validated();
            var maker = new WaveMaker(settings, 7f, 42, continuous: true);

            Assert.That(maker.Continuous, Is.True);
            Assert.That(maker.EnvelopeAt(0.0), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(maker.EnvelopeAt(4.0), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(maker.EnvelopeAt(8.0), Is.EqualTo(1f).Within(1e-6f));
            // Where the grouped paddle would be ramping down (interval - period)
            // and restarting (interval), the continuous one never dips.
            Assert.That(maker.EnvelopeAt(20.0), Is.EqualTo(1f));
            Assert.That(maker.EnvelopeAt(24.0), Is.EqualTo(1f));
            Assert.That(maker.EnvelopeAt(600.0), Is.EqualTo(1f));
            Assert.That(new WaveMaker(settings, 7f, 42).EnvelopeAt(24.0), Is.LessThan(0.01f));
        }

        [Test]
        public void LedgerUsesInflowAndOutflowWithPhysicalSigns()
        {
            var ledger = new ConservationLedger(1000.0);
            ledger.RecordBoundaryInflow(100.0);
            ledger.RecordSpongeOutflow(25.0);
            ledger.RecordShorelineOutflow(5.0);

            Assert.That(ledger.RelativeError(1070.0), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(ledger.RelativeError(1071.0), Is.EqualTo(0.001).Within(1e-12));
        }
    }
}
