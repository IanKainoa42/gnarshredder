using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveMakerVelocityTests
    {
        [Test]
        public void BoundaryVelocityIsTheDepthAveragedAiryVelocity()
        {
            const float depth = 7f;
            var settings = new WaveSimulationSettings(2.2f, 6.5f, 0f, 0f, 60f).Validated();
            var maker = new WaveMaker(settings, depth, 3);
            var waveNumber = DispersionRelation.SolveWaveNumber(settings.SwellPeriod, depth);
            var omega = 2f * Mathf.PI / settings.SwellPeriod;

            // Project a full cycle onto its fundamental. The paddle also
            // carries the bound Stokes second harmonic, so comparing each
            // instantaneous velocity directly with linear Airy theory would
            // incorrectly count that intentional harmonic as an error.
            var measuredFundamental = FundamentalVelocityAmplitude(maker, settings.SwellPeriod);
            var expectedFundamental = 0.5f * settings.SwellHeight * omega / (waveNumber * depth);
            Assert.That(measuredFundamental, Is.EqualTo(expectedFundamental).Within(1e-5f));
        }

        private static float FundamentalVelocityAmplitude(WaveMaker maker, float period)
        {
            const int count = 256;
            var cosine = 0f;
            var sine = 0f;
            for (var step = 0; step < count; step++)
            {
                var sample = maker.Sample(0f, period + step * period / count);
                cosine += sample.NormalVelocity * Mathf.Cos(sample.Phase);
                sine += sample.NormalVelocity * Mathf.Sin(sample.Phase);
            }

            return 2f / count * Mathf.Sqrt(cosine * cosine + sine * sine);
        }

        [Test]
        public void BoundaryVelocityReducesToShallowWaterTheoryInShallowDepth()
        {
            // k*d small: u = eta * c / d with c = sqrt(g d).
            const float depth = 0.5f;
            var settings = new WaveSimulationSettings(0.2f, 20f, 0f, 0f, 60f).Validated();
            var maker = new WaveMaker(settings, depth, 3);
            var measuredFundamental = FundamentalVelocityAmplitude(maker, settings.SwellPeriod);
            var shallow = 0.5f * settings.SwellHeight * Mathf.Sqrt(DispersionRelation.Gravity * depth) / depth;
            Assert.That(measuredFundamental, Is.EqualTo(shallow).Within(Mathf.Abs(shallow) * 0.02f + 1e-6f));
        }
    }
}
