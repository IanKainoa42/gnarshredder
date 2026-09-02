using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class VirtualStickTests
    {
        private const float Radius = 100f;

        [Test]
        public void PushingForwardPaddlesWithoutSteering()
        {
            // IMGUI counts y downward, so "up the screen" is a negative offset.
            var stick = VirtualStick.Resolve(new Vector2(0f, -Radius), Radius);

            Assert.That(VirtualStick.Paddle(stick), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(VirtualStick.Steer(stick), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void PushingSidewaysSteersWithoutPaddling()
        {
            var right = VirtualStick.Resolve(new Vector2(Radius, 0f), Radius);
            var left = VirtualStick.Resolve(new Vector2(-Radius, 0f), Radius);

            Assert.That(VirtualStick.Steer(right), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(VirtualStick.Steer(left), Is.EqualTo(-1f).Within(1e-4f));
            Assert.That(VirtualStick.Paddle(right), Is.EqualTo(0f));
        }

        [Test]
        public void ADiagonalStrokesAndTurnsAtOnce()
        {
            var stick = VirtualStick.Resolve(new Vector2(Radius, -Radius), Radius);

            Assert.That(VirtualStick.Paddle(stick), Is.GreaterThan(0f));
            Assert.That(VirtualStick.Steer(stick), Is.GreaterThan(0f));
        }

        [Test]
        public void PullingBackSitsRatherThanReversing()
        {
            var stick = VirtualStick.Resolve(new Vector2(0f, Radius), Radius);

            Assert.That(VirtualStick.Paddle(stick), Is.EqualTo(0f),
                "back is not reverse; it must never drive the board");
            Assert.That(VirtualStick.Sit(stick), Is.True,
                "full back is the sit hold, the same as holding S");
        }

        [Test]
        public void EasingOffTowardCentreDoesNotSitTheRiderDown()
        {
            // A thumb relaxing back through the lower half of the ring — the
            // pop-up gesture. Sitting here would drop a standing rider onto
            // their tail at exactly the wrong moment.
            var stick = VirtualStick.Resolve(new Vector2(0f, Radius * 0.4f), Radius);

            Assert.That(VirtualStick.Sit(stick), Is.False);
        }

        [Test]
        public void SittingBackAndSidewaysStillSteers()
        {
            // Sit + pivot is one gesture, the same as holding S with A or D:
            // spinning to face a set is the reason to sit in the first place.
            var stick = VirtualStick.Resolve(new Vector2(Radius, Radius), Radius);

            Assert.That(VirtualStick.Sit(stick), Is.True);
            Assert.That(VirtualStick.Steer(stick), Is.GreaterThan(0f));
        }

        [Test]
        public void AThumbRestingAtCentreAsksForNothing()
        {
            var stick = VirtualStick.Resolve(new Vector2(4f, -4f), Radius);

            Assert.That(VirtualStick.Paddle(stick), Is.EqualTo(0f));
            Assert.That(VirtualStick.Steer(stick), Is.EqualTo(0f));
        }

        [Test]
        public void DeflectionBeyondTheRingSaturatesRatherThanOverdriving()
        {
            var stick = VirtualStick.Resolve(new Vector2(0f, -Radius * 4f), Radius);

            Assert.That(stick.magnitude, Is.LessThanOrEqualTo(1f + 1e-4f));
            Assert.That(VirtualStick.Paddle(stick), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void AZeroRadiusStickIsInertRatherThanInfinite()
        {
            var stick = VirtualStick.Resolve(new Vector2(0f, -50f), 0f);

            Assert.That(VirtualStick.Paddle(stick), Is.EqualTo(0f));
            Assert.That(VirtualStick.Steer(stick), Is.EqualTo(0f));
        }
    }

    public sealed class ControlLayoutSettingsTests
    {
        // A tall phone-shaped safe area inset for the notch and the home bar.
        private static readonly Rect PhoneSafeArea = new Rect(0f, 34f, 1179f, 2478f);
        private const float PhoneHeight = 2556f;

        [Test]
        public void SafeAreaIsFlippedIntoTheOriginImguiDrawsIn()
        {
            var gui = ControlLayoutSettings.GuiSafeArea(PhoneSafeArea, PhoneHeight);

            Assert.That(gui.xMin, Is.EqualTo(PhoneSafeArea.xMin));
            Assert.That(gui.height, Is.EqualTo(PhoneSafeArea.height));
            Assert.That(gui.yMin, Is.EqualTo(PhoneHeight - PhoneSafeArea.yMax).Within(1e-3f),
                "Screen.safeArea counts up from the bottom and IMGUI counts down from the top");
        }

        [Test]
        public void NormalizingAndBackIsALosslessRoundTrip()
        {
            var gui = ControlLayoutSettings.GuiSafeArea(PhoneSafeArea, PhoneHeight);
            var point = new Vector2(gui.xMin + gui.width * 0.31f, gui.yMin + gui.height * 0.72f);

            var normalized = ControlLayoutSettings.ToNormalized(point, gui);
            var back = ControlLayoutSettings.ToGui(normalized, gui);

            Assert.That(back.x, Is.EqualTo(point.x).Within(0.01f));
            Assert.That(back.y, Is.EqualTo(point.y).Within(0.01f));
        }

        [Test]
        public void APointOutsideTheSafeAreaNormalizesOntoItsEdge()
        {
            var gui = ControlLayoutSettings.GuiSafeArea(PhoneSafeArea, PhoneHeight);
            var normalized = ControlLayoutSettings.ToNormalized(new Vector2(-500f, 99999f), gui);

            Assert.That(normalized.x, Is.EqualTo(0f));
            Assert.That(normalized.y, Is.EqualTo(1f));
        }

        [Test]
        public void ADegenerateSafeAreaFallsBackToTheMiddleInsteadOfDividingByZero()
        {
            var normalized = ControlLayoutSettings.ToNormalized(new Vector2(10f, 10f), Rect.zero);

            Assert.That(normalized, Is.EqualTo(new Vector2(0.5f, 0.5f)));
        }

        [Test]
        public void TheStickIsTheSamePhysicalSizeOnAPhoneAndATablet()
        {
            var phone = ControlLayoutSettings.DefaultRadius(1179f, 460f);
            var tablet = ControlLayoutSettings.DefaultRadius(2048f, 264f);

            Assert.That(phone / 460f, Is.EqualTo(tablet / 264f).Within(0.01f),
                "sizing by a fraction of the screen would make the iPad stick wider than a thumb sweeps");
        }

        [Test]
        public void RadiusNeverOutgrowsASmallScreen()
        {
            var radius = ControlLayoutSettings.DefaultRadius(320f, 460f);

            Assert.That(radius, Is.LessThanOrEqualTo(320f * ControlLayoutSettings.MaximumRadiusFraction + 1e-3f));
        }

        [Test]
        public void MissingScreenDpiStillProducesAUsableStick()
        {
            var radius = ControlLayoutSettings.DefaultRadius(1179f, 0f);

            Assert.That(radius, Is.GreaterThanOrEqualTo(ControlLayoutSettings.MinimumRadius));
            Assert.That(radius, Is.LessThanOrEqualTo(ControlLayoutSettings.MaximumRadius));
        }

        [Test]
        public void PortraitAndLandscapeGetDifferentDefaultAnchors()
        {
            var portrait = ControlLayoutSettings.Default(true, 1179f, 460f);
            var landscape = ControlLayoutSettings.Default(false, 1179f, 460f);

            Assert.That(portrait.Stick, Is.Not.EqualTo(landscape.Stick),
                "a thumb sits mid-edge upright and out in the corner turned");
        }

        [Test]
        public void DefaultsPutBothControlsInsideTheSafeArea()
        {
            foreach (var portrait in new[] { true, false })
            {
                var layout = ControlLayoutSettings.Default(portrait, 1179f, 460f);
                Assert.That(layout.Stick.x, Is.InRange(0f, 1f));
                Assert.That(layout.Stick.y, Is.InRange(0f, 1f));
                Assert.That(layout.Buttons.x, Is.InRange(0f, 1f));
                Assert.That(layout.Buttons.y, Is.InRange(0f, 1f));
            }
        }

        [Test]
        public void TheStickDefaultsToTheHalfOppositeTheButtons()
        {
            foreach (var portrait in new[] { true, false })
            {
                var layout = ControlLayoutSettings.Default(portrait, 1179f, 460f);
                Assert.That(layout.Stick.x, Is.LessThan(0.5f));
                Assert.That(layout.Buttons.x, Is.GreaterThan(0.5f),
                    "the two controls must not claim the same thumb");
            }
        }

        [Test]
        public void GarbageAnchorsAreClampedRatherThanTrusted()
        {
            var sanitized = ControlLayoutSettings.Sanitize(
                new ControlLayout
                {
                    Stick = new Vector2(-3f, 12f),
                    Buttons = new Vector2(4f, -9f),
                    StickRadius = float.NaN,
                    Mode = (StickMode)77
                },
                1179f,
                460f);

            Assert.That(sanitized.Stick, Is.EqualTo(new Vector2(0f, 1f)));
            Assert.That(sanitized.Buttons, Is.EqualTo(new Vector2(1f, 0f)));
            Assert.That(sanitized.StickRadius, Is.GreaterThanOrEqualTo(ControlLayoutSettings.MinimumRadius));
            Assert.That(sanitized.Mode, Is.EqualTo(StickMode.Floating));
        }

        [Test]
        public void AnOversizeRadiusIsClampedToTheScreen()
        {
            var layout = ControlLayoutSettings.Default(true, 1179f, 460f);
            layout.StickRadius = 99999f;

            var sanitized = ControlLayoutSettings.Sanitize(layout, 1179f, 460f);

            Assert.That(sanitized.StickRadius, Is.LessThanOrEqualTo(ControlLayoutSettings.MaximumRadius));
        }

        [Test]
        public void ASavedLayoutComesBackAndAClearReturnsTheDefaults()
        {
            ControlLayoutSettings.Clear();
            try
            {
                var custom = ControlLayoutSettings.Default(true, 1179f, 460f);
                // Ian's hunch: the stick belongs near the middle of the bottom edge.
                custom.Stick = new Vector2(0.5f, 0.88f);
                custom.Mode = StickMode.Fixed;
                ControlLayoutSettings.Save(true, custom);

                var loaded = ControlLayoutSettings.Load(true, 1179f, 460f);
                Assert.That(loaded.Stick.x, Is.EqualTo(0.5f).Within(1e-4f));
                Assert.That(loaded.Mode, Is.EqualTo(StickMode.Fixed));

                Assert.That(
                    ControlLayoutSettings.Load(false, 1179f, 460f).Mode,
                    Is.EqualTo(StickMode.Floating),
                    "the two orientations are stored apart");

                ControlLayoutSettings.Clear();
                var reset = ControlLayoutSettings.Load(true, 1179f, 460f);
                Assert.That(reset.Stick, Is.EqualTo(ControlLayoutSettings.Default(true, 1179f, 460f).Stick));
            }
            finally
            {
                ControlLayoutSettings.Clear();
            }
        }
    }
}
