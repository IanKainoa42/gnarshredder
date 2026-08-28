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

            for (var sample = 0; sample <= 1200; sample++)
            {
                Assert.That(Mathf.Abs(maker.Sample(0f, sample * 0.01).SurfaceElevation), Is.LessThanOrEqualTo(1f + 1e-6f));
            }
        }

        [Test]
        public void ZeroDirectionHasNoAlongshorePhaseShift()
        {
            var settings = new WaveSimulationSettings(1f, 8f, 0f, 0f, 24f).Validated();
            var maker = new WaveMaker(settings, 7f, 42);

            Assert.That(maker.Sample(-50f, 5.0).SurfaceElevation, Is.EqualTo(maker.Sample(50f, 5.0).SurfaceElevation));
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
