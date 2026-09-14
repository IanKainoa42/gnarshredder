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

        // Past the cap the bound harmonic's elevation stops at half the
        // fundamental, and its velocity has to stop with it. Left at the
        // uncapped Stokes value, 5 m at 20 s drove 11 m/s of second harmonic on
        // a 3 m/s wave, and that one paddle row set the substep count for the
        // whole basin: six instead of three, nine frames a second on a phone.
        [Test]
        public void CappedHarmonicKeepsItsVelocityInProportionToItsElevation()
        {
            const float depth = 7f;
            const float period = 20f;
            var capped = new WaveMaker(new WaveSimulationSettings(5f, period, 0f, 0f, 60f), depth, 3, continuous: true);
            var small = new WaveMaker(new WaveSimulationSettings(0.1f, period, 0f, 0f, 60f), depth, 3, continuous: true);
            Assert.That(capped.SecondOrderAmplitude, Is.EqualTo(1.25f).Within(1e-4f), "the cap binds at 5 m");
            Assert.That(small.SecondOrderAmplitude, Is.LessThan(0.025f), "and not at 0.1 m");

            var (cappedElevation, cappedVelocity) = SecondHarmonicAmplitudes(capped, period);
            var (smallElevation, smallVelocity) = SecondHarmonicAmplitudes(small, period);
            var expected = smallVelocity / smallElevation;
            Assert.That(cappedVelocity / cappedElevation, Is.EqualTo(expected).Within(expected * 0.01f),
                "the capped harmonic's velocity is out of proportion to its elevation");
        }

        private static (float Elevation, float Velocity) SecondHarmonicAmplitudes(WaveMaker maker, float period)
        {
            const int count = 256;
            var elevationCosine = 0f;
            var elevationSine = 0f;
            var velocityCosine = 0f;
            var velocitySine = 0f;
            for (var step = 0; step < count; step++)
            {
                var sample = maker.Sample(0f, period + step * period / count);
                var cosine = Mathf.Cos(2f * sample.Phase);
                var sine = Mathf.Sin(2f * sample.Phase);
                elevationCosine += sample.SurfaceElevation * cosine;
                elevationSine += sample.SurfaceElevation * sine;
                velocityCosine += sample.NormalVelocity * cosine;
                velocitySine += sample.NormalVelocity * sine;
            }

            return (
                2f / count * Mathf.Sqrt(elevationCosine * elevationCosine + elevationSine * elevationSine),
                2f / count * Mathf.Sqrt(velocityCosine * velocityCosine + velocitySine * velocitySine));
        }
    }
}
