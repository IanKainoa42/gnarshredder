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

        // The sheet is a fixed chrome (header + tab strip) wrapped around a
        // scrolling body. If the chrome plus a few rows does not fit, the tab
        // strip is off screen and the UI has no navigation at all — which is
        // exactly how the old hand-summed layout failed in portrait.
        [TestCase(2796f, 1290f, 460f, 180f, 63f)]
        [TestCase(1290f, 2796f, 460f, 0f, 180f)]
        [TestCase(2360f, 1640f, 264f, 0f, 40f)]
        [TestCase(1640f, 2360f, 264f, 0f, 40f)]
        [TestCase(1334f, 750f, 326f, 0f, 0f)]
        [TestCase(750f, 1334f, 326f, 0f, 0f)]
        public void SheetFitsItsChromeAndKeepsTheWaveVisible(float width, float height, float dpi, float insetX, float insetY)
        {
            var safe = new Rect(insetX, insetY, width - insetX * 2f, height - insetY * 2f);
            var scale = WaveLabHUD.MenuScale(dpi, true);
            var panel = WaveLabHUD.SafeMenuPanel(safe, height, scale);

            // Touch chrome: 48 header + 58 tab strip + three 52 pt rows + gaps.
            const float Chrome = 48f + 58f + 3f * 52f + 5f * 8f;
            Assert.That(panel.height, Is.GreaterThan(Chrome),
                "header, tab strip and three rows have to fit before anything scrolls");

            Assert.That(panel.width * scale / dpi, Is.GreaterThanOrEqualTo(1.4f),
                "a sheet narrower than 1.4 inches cannot hold a label and a slider");

            var safeTop = height - safe.yMax;
            var safeBottom = height - safe.yMin;
            Assert.That(panel.yMin * scale, Is.GreaterThanOrEqualTo(safeTop));
            Assert.That(panel.yMax * scale, Is.LessThanOrEqualTo(safeBottom));
            Assert.That(panel.xMin * scale, Is.GreaterThanOrEqualTo(safe.xMin));
            Assert.That(panel.xMax * scale, Is.LessThanOrEqualTo(safe.xMax));

            // Portrait keeps the bottom of the screen clear: that is where the
            // paddle band lives and where the wave has to stay visible.
            var safeWidth = safe.width / scale;
            var safeHeight = safe.height / scale;
            if (safeHeight > safeWidth)
            {
                Assert.That(panel.yMax * scale, Is.LessThan(safeBottom - safeHeight * 0.2f * scale),
                    "portrait must leave the lower fifth of the safe area to the wave and the oars");
            }
        }

        // PanelBlocks reports the closed HUD to SurferInput, which reads the raw
        // touch stream. A block smaller than what is drawn eats the tap; a block
        // larger than what is drawn eats a paddle stroke. Both are device-only
        // and silent, so the geometry is asserted rather than eyeballed.
        [TestCase(2796f, 1290f, 460f, 180f, 63f)]
        [TestCase(1290f, 2796f, 460f, 0f, 180f)]
        [TestCase(2360f, 1640f, 264f, 0f, 40f)]
        [TestCase(750f, 1334f, 326f, 0f, 0f)]
        public void ClosedHudBlockCoversTheDockAndTheChip(float width, float height, float dpi, float insetX, float insetY)
        {
            var safe = new Rect(insetX, insetY, width - insetX * 2f, height - insetY * 2f);
            var scale = WaveLabHUD.MenuScale(dpi, true);
            var sheet = WaveLabHUD.SafeMenuPanel(safe, height, scale);
            var dock = WaveLabHUD.DockIn(sheet, true);
            var chip = WaveLabHUD.ChipIn(dock, true);

            Assert.That(dock.xMin, Is.GreaterThanOrEqualTo(sheet.xMin), "the dock cannot hang off the sheet");
            Assert.That(dock.xMax, Is.EqualTo(sheet.xMax).Within(0.01f), "the sheet opens out from under the dock");
            Assert.That(dock.height, Is.EqualTo(WaveLabHUD.TapFor(true)));

            var withChip = WaveLabHUD.ClosedHudBlock(sheet, true, true);
            Assert.That(withChip.Contains(dock.center), Is.True);
            Assert.That(withChip.Contains(chip.center), Is.True);
            Assert.That(withChip.yMax, Is.EqualTo(chip.yMax).Within(0.01f));

            var withoutChip = WaveLabHUD.ClosedHudBlock(sheet, true, false);
            Assert.That(withoutChip, Is.EqualTo(dock),
                "with telemetry off the block must shrink back, or it swallows strokes over open water");

            // Whatever the block covers has to be inside the sheet the open
            // menu occupies, so opening and closing never moves the hit area
            // off the panel the finger is already on.
            Assert.That(withChip.yMax, Is.LessThanOrEqualTo(sheet.yMax));
        }

        // A synthetic MouseDown reads back as EventType.Ignore outside a live
        // OnGUI pass, so the gesture is driven directly: a test that pushed
        // Events through DragScroll would assert on a no-op.
        [TestCase(2f, -50f, 50f, true)]
        [TestCase(50f, -2f, 0f, false)]
        [TestCase(0f, -900f, 300f, true)]
        public void MenuDragScrollsVerticallyAndPreservesHorizontalSliders(float dx, float dy, float expected, bool claimed)
        {
            var viewport = new Rect(0f, 0f, 300f, 200f);
            var scroll = Vector2.zero;
            var gesture = new WaveLabHUD.DragScrollGesture();

            gesture.Down(new Vector2(50f, 100f), viewport);
            var took = gesture.Drag(new Vector2(50f + dx, 100f + dy), new Vector2(dx, dy),
                viewport, ref scroll, 500f);

            Assert.That(scroll.y, Is.EqualTo(expected));
            Assert.That(took, Is.EqualTo(claimed));

            Assert.That(gesture.Up(), Is.EqualTo(claimed), "the lift consumes the event only if a scroll ran");
            var afterLift = gesture.Drag(new Vector2(50f, 40f), new Vector2(0f, -50f),
                viewport, ref scroll, 500f);
            Assert.That(afterLift, Is.False, "lifting the finger ends scrolling");
            Assert.That(scroll.y, Is.EqualTo(expected));
        }

        // A press that starts outside the scrolling body belongs to whatever is
        // under it — the tab strip, the pinned tuning footer — not to the body.
        [Test]
        public void DragOutsideTheViewportNeverScrolls()
        {
            var viewport = new Rect(0f, 0f, 300f, 200f);
            var scroll = Vector2.zero;
            var gesture = new WaveLabHUD.DragScrollGesture();

            gesture.Down(new Vector2(150f, 260f), viewport);
            var took = gesture.Drag(new Vector2(150f, 160f), new Vector2(0f, -100f),
                viewport, ref scroll, 500f);

            Assert.That(took, Is.False);
            Assert.That(scroll.y, Is.EqualTo(0f));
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

        // A player holding the device with a few degrees of roll in their grip
        // used to get that roll forever: it was read raw against an assumed
        // zero, so it was a permanent rail lean and a permanent steer that no
        // amount of levelling could remove.
        [Test]
        public void HoldRollSurvivesUntilItIsLevelled()
        {
            var tilt = new DeviceTilt();
            // Held at the usual angle but rolled ~8 degrees right in the grip.
            var heldPosture = new Vector3(-0.59f, -0.14f, -0.79f);

            var before = tilt.Sample(heldPosture, ScreenOrientation.LandscapeLeft);
            Assert.That(before.x, Is.GreaterThan(0.1f),
                "an unlevelled hold roll has to show up, or there is nothing to level");

            Assert.That(tilt.Calibrate(heldPosture, ScreenOrientation.LandscapeLeft), Is.True);

            var after = tilt.Sample(heldPosture, ScreenOrientation.LandscapeLeft);
            Assert.That(after.x, Is.EqualTo(0f).Within(1e-4f), "levelling must zero the hold roll");
            Assert.That(after.y, Is.EqualTo(0f).Within(1e-4f));

            // And rolling away from that neutral still works in both directions.
            Assert.That(tilt.Sample(new Vector3(-0.59f, 0.15f, -0.79f), ScreenOrientation.LandscapeLeft).x,
                Is.LessThan(-0.1f));
            Assert.That(tilt.Sample(new Vector3(-0.59f, -0.45f, -0.75f), ScreenOrientation.LandscapeLeft).x,
                Is.GreaterThan(0.1f));
        }

        // The old clamp pinned any stored neutral to -0.95..-0.1, so a device
        // held flatter than about six degrees kept a forward bias levelling
        // could not reach.
        [Test]
        public void LevellingWorksAtANearlyFlatHoldAngle()
        {
            var tilt = new DeviceTilt();
            var flat = new Vector3(-0.05f, 0f, -1.0f);

            var before = tilt.Sample(flat, ScreenOrientation.LandscapeLeft);
            Assert.That(before.y, Is.GreaterThan(0.3f), "a flat hold is a big forward bias before levelling");

            Assert.That(tilt.Calibrate(flat, ScreenOrientation.LandscapeLeft), Is.True);
            Assert.That(tilt.Sample(flat, ScreenOrientation.LandscapeLeft).y, Is.EqualTo(0f).Within(1e-4f));
        }

        // Gravity in the plane of the glass is only sin(hold angle) long, so a
        // flat hold leaves almost no roll to spend. Without normalising by the
        // posture, a full bank at a flat hold barely moves the board.
        [Test]
        public void FullBankReachesFullLeanAtAnyHoldAngle()
        {
            var steep = new DeviceTilt();
            steep.Calibrate(new Vector3(-0.70f, 0f, -0.71f), ScreenOrientation.LandscapeLeft);
            // Banked hard left out of that posture: the roll axis takes the
            // whole in-plane stick.
            var steepBank = steep.Sample(new Vector3(0f, 0.70f, -0.71f), ScreenOrientation.LandscapeLeft);

            var flat = new DeviceTilt();
            flat.Calibrate(new Vector3(-0.26f, 0f, -0.97f), ScreenOrientation.LandscapeLeft);
            var flatBank = flat.Sample(new Vector3(0f, 0.26f, -0.97f), ScreenOrientation.LandscapeLeft);

            Assert.That(steepBank.x, Is.LessThan(-0.9f));
            Assert.That(flatBank.x, Is.LessThan(-0.9f),
                "a flat hold must still reach full lean, or the turn cannot be cancelled");
        }

        // Levelling during the pop-up swipe would bake the flick of the wrist
        // into the neutral for the whole ride.
        [Test]
        public void LevellingRejectsASampleThatIsNotQuasiStatic()
        {
            var tilt = new DeviceTilt();
            var shaken = new Vector3(-0.60f, -0.90f, -0.80f);

            Assert.That(tilt.Calibrate(shaken, ScreenOrientation.LandscapeLeft), Is.False);
            Assert.That(tilt.RestingPitch, Is.EqualTo(DeviceTilt.DefaultRestingPitch).Within(1e-4f),
                "a rejected sample must leave the neutral alone");
            Assert.That(tilt.RestingRoll, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ResetCalibrationClearsRollAndGainToo()
        {
            var tilt = new DeviceTilt();
            tilt.Calibrate(new Vector3(-0.30f, -0.20f, -0.93f), ScreenOrientation.LandscapeLeft);
            tilt.ResetCalibration();

            Assert.That(tilt.RestingRoll, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(tilt.RestingPitch, Is.EqualTo(DeviceTilt.DefaultRestingPitch).Within(1e-4f));
            Assert.That(tilt.RestingGain, Is.EqualTo(-DeviceTilt.DefaultRestingPitch).Within(1e-4f));
        }

        // The phone is the board: a small lean has to turn hard. At the old
        // 1:1 mapping a 20 degree lean was under half a turn and a full turn
        // needed enough lean to trip autorotation.
        [Test]
        public void SmallLeanTurnsHardAndTheFullTurnLeanIsFull()
        {
            ControlTuning.ResetToDefaults();
            var tilt = new DeviceTilt();
            var hold = HeldAt(37f, 0f);
            Assert.That(tilt.Calibrate(hold, ScreenOrientation.LandscapeLeft), Is.True);

            var twelve = tilt.Sample(HeldAt(37f, 12f), ScreenOrientation.LandscapeLeft);
            var full = tilt.Sample(HeldAt(37f, ControlTuning.DefaultTiltFullTurnDegrees), ScreenOrientation.LandscapeLeft);
            var left = tilt.Sample(HeldAt(37f, -ControlTuning.DefaultTiltFullTurnDegrees), ScreenOrientation.LandscapeLeft);

            Assert.That(twelve.x, Is.GreaterThan(0.4f), "a 12 degree lean must already be a real turn");
            Assert.That(full.x, Is.EqualTo(1f).Within(0.02f), "the full-turn lean must reach full turn");
            Assert.That(left.x, Is.EqualTo(-1f).Within(0.02f));
        }

        // Only roll is scaled up. The same gain on pitch would turn a small
        // nose-down wobble into a pearl.
        [Test]
        public void FullTurnLeanDoesNotSharpenPitch()
        {
            ControlTuning.ResetToDefaults();
            var sharp = new DeviceTilt();
            sharp.Calibrate(HeldAt(37f, 0f), ScreenOrientation.LandscapeLeft);
            var forward = HeldAt(30f, 0f);
            var before = sharp.Sample(forward, ScreenOrientation.LandscapeLeft).y;

            ControlTuning.TiltFullTurnDegrees = 10f;
            try
            {
                Assert.That(sharp.Sample(forward, ScreenOrientation.LandscapeLeft).y, Is.EqualTo(before).Within(1e-5f));
                Assert.That(sharp.Sample(forward, ScreenOrientation.LandscapeLeft).x, Is.EqualTo(0f).Within(1e-5f));
            }
            finally
            {
                ControlTuning.ResetToDefaults();
            }
        }

        // Raw gravity for a landscape-left device held pitchDegrees up from
        // flat and leaned rollDegrees about its own long axis, right edge down
        // for a positive roll. Screen x = -raw.y, screen y = raw.x.
        private static Vector3 HeldAt(float pitchDegrees, float rollDegrees)
        {
            var pitch = pitchDegrees * Mathf.Deg2Rad;
            var roll = rollDegrees * Mathf.Deg2Rad;
            var inPlane = Mathf.Sin(pitch);
            return new Vector3(
                -inPlane * Mathf.Cos(roll),
                -inPlane * Mathf.Sin(roll),
                -Mathf.Cos(pitch)).normalized;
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
