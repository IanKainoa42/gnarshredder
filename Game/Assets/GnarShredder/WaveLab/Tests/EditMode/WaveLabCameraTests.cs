using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveLabCameraTests
    {
        [Test]
        public void SeawardLookIsUntouched()
        {
            var direction = new Vector3(0.3f, -0.2f, -1f);
            Assert.That(WaveLabCamera.ClampFacingTheWave(direction), Is.EqualTo(direction));
        }

        [Test]
        public void ShorewardLookIsClampedBackTowardTheWave()
        {
            var clamped = WaveLabCamera.ClampFacingTheWave(new Vector3(0f, -0.2f, 1f));
            Assert.That(clamped.z, Is.LessThan(0f), "the camera must never face the shore");
            Assert.That(clamped.y, Is.EqualTo(-0.2f).Within(1e-4f), "pitch is preserved");
        }

        [Test]
        public void AlongShoreLookKeepsTrackingWithinTheLimit()
        {
            var clamped = WaveLabCamera.ClampFacingTheWave(new Vector3(1f, 0f, 0f)).normalized;
            var yaw = Vector3.SignedAngle(Vector3.back, clamped, Vector3.up);
            Assert.That(Mathf.Abs(yaw), Is.LessThanOrEqualTo(75.01f));
            Assert.That(clamped.x, Is.GreaterThan(0.5f), "still leans toward the target side");
        }
    }
}
