using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class DeviceTiltTests
    {
        [TestCase(2796f, 1290f, 460f, 180f, 63f)]
        [TestCase(1290f, 2796f, 460f, 0f, 180f)]
        [TestCase(2360f, 1640f, 264f, 0f, 40f)]
        [TestCase(1640f, 2360f, 264f, 0f, 40f)]
        public void TouchMenuFitsSafeAreaAtReadablePhysicalScale(float width, float height, float dpi, float insetX, float insetY)
        {
            var safe = new Rect(insetX, insetY, width - insetX * 2f, height - insetY * 2f);
            var scale = WaveLabHUD.MenuScale(dpi, true);
            var panel = WaveLabHUD.SafeMenuPanel(safe, height, scale);
            Assert.That(panel.xMin * scale, Is.GreaterThanOrEqualTo(safe.xMin));
            Assert.That(panel.xMax * scale, Is.LessThanOrEqualTo(safe.xMax));
            Assert.That(panel.yMin * scale, Is.GreaterThanOrEqualTo(height - safe.yMax));
            Assert.That(panel.yMax * scale, Is.LessThanOrEqualTo(height - safe.yMin));
            Assert.That(48f * scale / dpi, Is.GreaterThanOrEqualTo(0.29f), "buttons need a finger-sized physical target");
            Assert.That(panel.height - 76f, Is.GreaterThan(100f), "leave usable scroll space in landscape");
        }

        [Test]
        public void RestingPitchProducesZeroWeightShift()
        {
            var tilt = new DeviceTilt();
            // In LandscapeLeft: screenX = -accel.y, screenY = accel.x
            // For neutral held angle: screenX = 0 (accel.y = 0), screenY = -0.60f (accel.x = -0.60f)
            var rawAccel = new Vector3(DeviceTilt.DefaultRestingPitch, 0f, -0.8f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.x, Is.EqualTo(0f));
            Assert.That(shift.y, Is.EqualTo(0f));
        }

        [Test]
        public void PitchingForwardProducesPositiveLongitudinalShift()
        {
            var tilt = new DeviceTilt();
            // Tilting top of device forward flattens screen towards horizontal: screenY increases from -0.60 to -0.30
            var rawAccel = new Vector3(-0.30f, 0f, -0.95f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.y, Is.GreaterThan(0.2f), "forward pitch must produce positive longitudinal trim (glide)");
            Assert.That(shift.x, Is.EqualTo(0f));
        }

        [Test]
        public void PitchingBackProducesNegativeLongitudinalShift()
        {
            var tilt = new DeviceTilt();
            // Tilting top of device back toward chest steepens screen: screenY decreases from -0.60 to -0.85
            var rawAccel = new Vector3(-0.85f, 0f, -0.52f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.y, Is.LessThan(-0.2f), "backward pitch must produce negative longitudinal trim (tail brake)");
            Assert.That(shift.x, Is.EqualTo(0f));
        }

        [Test]
        public void RollingRightProducesPositiveLateralShift()
        {
            var tilt = new DeviceTilt();
            // Tilting right edge down in LandscapeLeft: gravity pulls along -Y, so screenX (-accel.y) is positive
            var rawAccel = new Vector3(DeviceTilt.DefaultRestingPitch, -0.25f, -0.7f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.x, Is.GreaterThan(0.15f), "right roll must produce positive lateral weight shift (right rail)");
        }

        [Test]
        public void RollingLeftProducesNegativeLateralShift()
        {
            var tilt = new DeviceTilt();
            // Tilting left edge down in LandscapeLeft: gravity pulls along +Y, so screenX (-accel.y) is negative
            var rawAccel = new Vector3(DeviceTilt.DefaultRestingPitch, 0.25f, -0.7f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.x, Is.LessThan(-0.15f), "left roll must produce negative lateral weight shift (left rail)");
        }

        [Test]
        public void DeadzonesFilterMicroJitters()
        {
            var tilt = new DeviceTilt();
            // Tiny roll jitter below DeadZone (0.04)
            var rawAccel = new Vector3(DeviceTilt.DefaultRestingPitch + 0.02f, -0.02f, -0.8f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeLeft);

            Assert.That(shift.x, Is.EqualTo(0f));
            Assert.That(shift.y, Is.EqualTo(0f));
        }

        [Test]
        public void OrientationMappingWorksInLandscapeRight()
        {
            var tilt = new DeviceTilt();
            // In LandscapeRight: screenX = accel.y, screenY = -accel.x
            // Tilting top of device forward: screenY increases from -0.60 to -0.30 -> accel.x = +0.30
            // Tilting right edge down: screenX > 0 -> accel.y > 0
            var rawAccel = new Vector3(0.30f, 0.25f, -0.8f);
            var shift = tilt.Sample(rawAccel, DeviceOrientation.LandscapeRight);

            Assert.That(shift.y, Is.GreaterThan(0.2f), "forward pitch in LandscapeRight must produce positive trim");
            Assert.That(shift.x, Is.GreaterThan(0.15f), "right roll in LandscapeRight must produce right rail shift");
        }

        [Test]
        public void CalibrationAdaptsToCustomHoldingAngle()
        {
            var tilt = new DeviceTilt();
            // Player is holding the phone flatter than normal (screenY = -0.40 instead of -0.60)
            var flatPosture = new Vector3(-0.40f, 0f, -0.9f);
            tilt.Calibrate(flatPosture, DeviceOrientation.LandscapeLeft);

            var neutralNow = tilt.Sample(flatPosture, DeviceOrientation.LandscapeLeft);
            Assert.That(neutralNow.y, Is.EqualTo(0f).Within(1e-4f), "calibrated angle must read as neutral");

            // From this new posture, tilting forward (screenY = -0.15) should still produce positive trim
            var forwardFromNewPosture = new Vector3(-0.15f, 0f, -0.98f);
            var shift = tilt.Sample(forwardFromNewPosture, DeviceOrientation.LandscapeLeft);
            Assert.That(shift.y, Is.GreaterThan(0.15f));
        }

        [Test]
        public void TiltFilterSmoothlyConverges()
        {
            var tilt = new DeviceTilt();
            var suddenTilt = new Vector3(-0.20f, -0.30f, -0.85f);

            // Step one physics tick (0.016s)
            var firstStep = tilt.Step(suddenTilt, DeviceOrientation.LandscapeLeft, 0.016f);
            Assert.That(firstStep.y, Is.LessThan(0.15f), "first tick must be filtered");

            // Step several ticks to converge smoothly
            for (int i = 0; i < 30; i++)
            {
                tilt.Step(suddenTilt, DeviceOrientation.LandscapeLeft, 0.016f);
            }
            Assert.That(tilt.FilteredShift.y, Is.GreaterThan(0.30f), "filter should smoothly converge toward 1:1 target");
        }

        [Test]
        public void ScreenOrientationLandscapeRightProducesCorrectRollAndPitch()
        {
            var tilt = new DeviceTilt();
            // In LandscapeRight: screenX = accel.y, screenY = -accel.x
            // Tilting right edge down: accel.y = +0.25f -> screenX = +0.25f (carve right)
            // Neutral pitch: accel.x = +0.60f -> screenY = -0.60f (neutral pitch)
            var rawAccel = new Vector3(0.60f, 0.25f, -0.8f);
            var shift = tilt.Sample(rawAccel, ScreenOrientation.LandscapeRight);

            Assert.That(shift.x, Is.GreaterThan(0.15f), "right roll in LandscapeRight must produce right rail shift");
            Assert.That(shift.y, Is.EqualTo(0f).Within(1e-4f), "resting pitch in LandscapeRight must produce zero trim");
        }
    }
}
