using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BoardWaterSamplesTests
    {
        [Test]
        public void CompleteRecentSamplesAreFresh()
        {
            var samples = new BoardWaterSamples(new[]
            {
                ValidSample, ValidSample, ValidSample, ValidSample, ValidSample
            }, 1f);

            Assert.That(samples.Count, Is.EqualTo(5));
            Assert.That(samples.IsFresh(1.2f, 0.25f), Is.True);
        }

        [Test]
        public void StaleSamplesAreNotEligibleForBoardForces()
        {
            var samples = new BoardWaterSamples(new[]
            {
                ValidSample, ValidSample, ValidSample, ValidSample, ValidSample
            }, 1f);

            Assert.That(samples.IsFresh(1.3f, 0.25f), Is.False);
        }

        private static WaveSample ValidSample => new WaveSample(true, 1f, Vector3.up, Vector2.zero, 0f,
            Vector3.zero, 2f, Vector3.up, BreakerPhase.None, Vector2.up, 0f, false, Vector3.zero);
    }
}
