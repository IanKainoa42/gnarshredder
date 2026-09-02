using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// The gesture rules, exercised directly. This is the only lane that can
    /// verify them: the scheme is two thumbs at once and the iOS Simulator
    /// offers a single mouse pointer, so nothing about cadence, a two-hand
    /// hold, or a swipe on one thumb while the other works can be reproduced
    /// by driving the app.
    /// </summary>
    public sealed class OarPaddleTests
    {
        private static OarPaddle Fresh()
        {
            var oars = new OarPaddle();
            oars.Reset(0f);
            return oars;
        }

        // A tap: down and up well inside the hold threshold.
        private static void Stroke(OarPaddle oars, OarSide side, float at)
        {
            oars.Press(side, at);
            oars.Release(side, at + 0.08f);
        }

        // Reads the state without advancing it, so a pulse can be measured
        // before any decay touches it.
        private static OarCommand Peek(OarPaddle oars, float time, float speed = 0f) =>
            oars.Step(time, 0f, speed);

        [Test]
        public void AlternatingStrokesPaddleForward()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, 0.3f);

            Assert.That(Peek(oars, 0.38f).Paddle, Is.GreaterThan(0f));
        }

        [Test]
        public void FasterCadencePaddlesHarder()
        {
            var fast = Fresh();
            Stroke(fast, OarSide.Left, 0f);
            Stroke(fast, OarSide.Right, 0.2f);

            var slow = Fresh();
            Stroke(slow, OarSide.Left, 0f);
            Stroke(slow, OarSide.Right, 0.6f);

            Assert.That(
                Peek(fast, 0.28f).Paddle,
                Is.GreaterThan(Peek(slow, 0.68f).Paddle),
                "how fast you alternate is the throttle");
        }

        [Test]
        public void TopCadenceAsksForASprint()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, OarPaddle.FastStrokeSeconds);

            var command = Peek(oars, OarPaddle.FastStrokeSeconds + 0.08f);

            Assert.That(command.Paddle, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(command.Sprint, Is.True);
        }

        [Test]
        public void ALoneStrokeIsWorthLessThanARhythm()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);

            Assert.That(
                Peek(oars, 0.08f).Paddle,
                Is.EqualTo(OarPaddle.MinStrokeThrust).Within(1e-4f));
        }

        [Test]
        public void StoppingBleedsTheThrustAway()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, 0.2f);

            var end = 0.28f + OarPaddle.StrokeDecaySeconds;

            Assert.That(oars.Step(end, OarPaddle.StrokeDecaySeconds, 0f).Paddle, Is.EqualTo(0f),
                "letting go is what lets the pose solver stand the rider up");
        }

        [Test]
        public void HoldingLeftPivotsLeftAndRightPivotsRight()
        {
            var left = Fresh();
            left.Press(OarSide.Left, 0f);

            var right = Fresh();
            right.Press(OarSide.Right, 0f);

            Assert.That(left.Step(0.4f, 0.4f, 0f).Steer, Is.LessThan(0f));
            Assert.That(right.Step(0.4f, 0.4f, 0f).Steer, Is.GreaterThan(0f));
        }

        [Test]
        public void AlternatingStrokesTrackStraight()
        {
            var oars = Fresh();
            for (var i = 0; i < 6; i++)
            {
                Stroke(oars, (i % 2) == 0 ? OarSide.Left : OarSide.Right, i * 0.3f);
            }

            Assert.That(oars.Step(1.6f, 0.1f, 0f).Steer, Is.EqualTo(0f).Within(0.05f),
                "left and right push opposite ways, so a normal cadence cancels itself out");
        }

        [Test]
        public void PaddlingOnOneArmArcsAwayFromIt()
        {
            var right = Fresh();
            var left = Fresh();
            for (var i = 0; i < 4; i++)
            {
                Stroke(right, OarSide.Right, i * 0.3f);
                Stroke(left, OarSide.Left, i * 0.3f);
            }

            Assert.That(right.Step(1.0f, 0.1f, 0f).Steer, Is.LessThan(0f),
                "a stroke on the right pushes the nose left, the way it does on water");
            Assert.That(left.Step(1.0f, 0.1f, 0f).Steer, Is.GreaterThan(0f));
        }

        [Test]
        public void AOneArmedArcIsGentlerThanADraggedHand()
        {
            var paddling = Fresh();
            for (var i = 0; i < 6; i++)
            {
                Stroke(paddling, OarSide.Right, i * 0.3f);
            }

            var dragging = Fresh();
            dragging.Press(OarSide.Left, 0f);

            Assert.That(
                Mathf.Abs(paddling.Step(1.6f, 0.1f, 0f).Steer),
                Is.LessThan(Mathf.Abs(dragging.Step(0.4f, 0.4f, 0f).Steer) * 0.75f),
                "paddling round is an arcing turn; a hand in the water is the pivot");
        }

        [Test]
        public void AnArcStraightensOutOnceTheStrokesStop()
        {
            var oars = Fresh();
            for (var i = 0; i < 4; i++)
            {
                Stroke(oars, OarSide.Right, i * 0.3f);
            }

            Assert.That(
                oars.Step(1.0f + OarPaddle.LeanDecaySeconds + 0.2f, OarPaddle.LeanDecaySeconds + 0.2f, 0f).Steer,
                Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void OneArmedPaddlingStillRewardsAFasterRhythm()
        {
            var fast = Fresh();
            Stroke(fast, OarSide.Right, 0f);
            Stroke(fast, OarSide.Right, 0.3f);

            var slow = Fresh();
            Stroke(slow, OarSide.Right, 0f);
            Stroke(slow, OarSide.Right, 0.8f);

            Assert.That(Peek(fast, 0.38f).Paddle, Is.GreaterThan(Peek(slow, 0.88f).Paddle));
            Assert.That(Peek(fast, 0.38f).Paddle, Is.LessThanOrEqualTo(OarPaddle.OneArmPeakThrust),
                "one arm never sprints");
        }

        [Test]
        public void AHandInTheWaterKillsTheThrust()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, 0.2f);
            oars.Press(OarSide.Left, 0.3f);

            Assert.That(oars.Step(0.9f, 0.6f, 0f).Paddle, Is.EqualTo(0f));
        }

        [Test]
        public void OneHandInTheWaterPivotsWithoutSittingYouDown()
        {
            var stopped = Fresh();
            stopped.Press(OarSide.Left, 0f);

            var moving = Fresh();
            moving.Press(OarSide.Left, 0f);

            foreach (var command in new[]
                     {
                         stopped.Step(0.4f, 0.4f, 0f),
                         moving.Step(0.4f, 0.4f, 6f)
                     })
            {
                Assert.That(command.Sit, Is.False,
                    "a trailing hand is a surfer pointing the board, still prone, at any speed");
                Assert.That(command.Steer, Is.LessThan(0f));
            }
        }

        [Test]
        public void ScissoringTheHandsSitsYouUpAndSpins()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Step(0.3f, 0.3f, 0f);
            oars.Release(OarSide.Left, 0.4f);
            oars.Press(OarSide.Right, 0.5f);

            var command = oars.Step(0.8f, 0.3f, 0f);

            Assert.That(command.Sit, Is.True, "one hand in, then the other, is the sculling spin");
            Assert.That(command.Steer, Is.GreaterThan(0f),
                "the hand that starts the scull sets which way it goes");
        }

        [Test]
        public void AScissorHoldsItsDirectionThroughTheSwaps()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Step(0.3f, 0.3f, 0f);
            oars.Release(OarSide.Left, 0.4f);
            oars.Press(OarSide.Right, 0.5f);
            oars.Step(0.8f, 0.3f, 0f);
            oars.Release(OarSide.Right, 0.9f);
            oars.Press(OarSide.Left, 1.0f);

            var command = oars.Step(1.3f, 0.3f, 0f);

            Assert.That(command.Sit, Is.True);
            Assert.That(command.Steer, Is.GreaterThan(0f),
                "swapping hands sustains the spin; it must not reverse it every stroke");
        }

        [Test]
        public void TwoHandsDownTogetherIsNeverAScissor()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Press(OarSide.Right, 0.05f);

            var command = oars.Step(0.4f, 0.4f, 0f);

            Assert.That(command.Sit, Is.True);
            Assert.That(command.Steer, Is.EqualTo(0f).Within(1e-4f),
                "both hands in is the stop, and must not be mistaken for the spin");
            Assert.That(command.Stand, Is.False,
                "two thumbs landing together is a stop; standing up is a push up the band");
        }

        [Test]
        public void PushingAThumbUpTheBandPopsYouUp()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);

            Assert.That(Peek(oars, 0.11f).Stand, Is.True,
                "palms on the rails, push — that is a pop-up");
        }

        [Test]
        public void APopUpKeepsTheSpeedThatEarnedIt()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, 0.3f);
            var paddling = Peek(oars, 0.38f).Paddle;

            oars.Press(OarSide.Right, 0.4f);
            oars.Swipe(OarSide.Right, 0.5f);

            Assert.That(paddling, Is.GreaterThan(0f));
            Assert.That(Peek(oars, 0.5f).Paddle, Is.GreaterThan(0f),
                "the stand gate measures speed, so killing the paddle would sabotage the request");
        }

        [Test]
        public void TheThumbThatPoppedYouUpIsNotAlsoAStroke()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);
            oars.Release(OarSide.Left, 0.15f);

            Assert.That(Peek(oars, 0.16f).Paddle, Is.EqualTo(0f),
                "the push that stands you up must not land a paddle pulse on the way back down");
        }

        [Test]
        public void ASwipedThumbNeverBecomesAHandInTheWater()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);

            var command = oars.Step(0.5f, 0.5f, 3f);

            Assert.That(command.Steer, Is.EqualTo(0f).Within(1e-4f),
                "resting the thumb at the top of its push is not a drag");
            Assert.That(command.Sit, Is.False);
            Assert.That(command.Stand, Is.True);
        }

        [Test]
        public void BothHandsInTheWaterPutAStandingRiderBackDown()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);
            oars.Release(OarSide.Left, 0.15f);

            oars.Press(OarSide.Left, 0.2f);
            oars.Press(OarSide.Right, 0.25f);
            var command = oars.Step(0.55f, 0.35f, 3f);

            Assert.That(command.Sit, Is.True);
            Assert.That(command.Stand, Is.False,
                "both hands down is how you ask to come off your feet");
        }

        [Test]
        public void OneHandInTheWaterTurnsAStandingRiderWithoutDroppingThem()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);
            oars.Release(OarSide.Left, 0.15f);

            oars.Press(OarSide.Right, 0.2f);
            var command = oars.Step(0.5f, 0.3f, 3f);

            Assert.That(command.Steer, Is.GreaterThan(0f),
                "leaning on a rail is how a standing rider turns");
            Assert.That(command.Stand, Is.True,
                "one hand down is a turn, not a request to sit");
            Assert.That(command.Sit, Is.False);
        }

        [Test]
        public void ResetForgetsAPopUp()
        {
            var oars = Fresh();
            oars.Press(OarSide.Left, 0f);
            oars.Swipe(OarSide.Left, 0.1f);

            oars.Reset(0.2f);

            Assert.That(Peek(oars, 0.25f).Stand, Is.False);
        }

        [Test]
        public void PaddlingNeverReadsAsAPopUp()
        {
            var oars = Fresh();
            for (var i = 0; i < 8; i++)
            {
                var side = (i % 2) == 0 ? OarSide.Left : OarSide.Right;
                Stroke(oars, side, i * 0.16f);
                Assert.That(Peek(oars, i * 0.16f + 0.09f).Stand, Is.False,
                    "a thumb that never travels up the band is an oar, whatever its rhythm");
            }
        }

        [Test]
        public void OneArmedPaddlingNeverReadsAsAPopUp()
        {
            var oars = Fresh();
            for (var i = 0; i < 8; i++)
            {
                Stroke(oars, OarSide.Right, i * 0.2f);
                Assert.That(Peek(oars, i * 0.2f + 0.09f).Stand, Is.False,
                    "the gestures that used to stand you up are both ordinary paddling now");
            }
        }

        [Test]
        public void RestingSitsOnceTheBoardHasStopped()
        {
            var oars = Fresh();

            Assert.That(oars.Step(OarPaddle.IdleSitSeconds + 0.1f, 0.02f, 0.2f).Sit, Is.True);
        }

        [Test]
        public void RestingDoesNotSitARiderStillGliding()
        {
            var oars = Fresh();

            Assert.That(
                oars.Step(OarPaddle.IdleSitSeconds + 0.1f, 0.02f, OarPaddle.IdleSitSpeed + 0.5f).Sit,
                Is.False,
                "a board still carrying way is a prone rider between strokes, not a resting one");
        }

        [Test]
        public void RestingIsNotEngagement()
        {
            var oars = Fresh();
            var command = oars.Step(OarPaddle.IdleSitSeconds + 0.1f, 0.02f, 0.2f);

            Assert.That(command.Sit, Is.True);
            Assert.That(command.Engaged, Is.False,
                "the absence of input must not read as the player taking over from the auto brain");
        }

        [Test]
        public void AThumbDownIsEngagement()
        {
            var oars = Fresh();
            oars.Press(OarSide.Right, 0f);

            Assert.That(oars.Step(0.05f, 0.05f, 0f).Engaged, Is.True);
        }

        [Test]
        public void ResetForgetsEveryFingerAndEveryStroke()
        {
            var oars = Fresh();
            Stroke(oars, OarSide.Left, 0f);
            Stroke(oars, OarSide.Right, 0.2f);
            oars.Press(OarSide.Left, 0.3f);
            oars.Step(0.8f, 0.5f, 0f);

            oars.Reset(0.8f);
            var command = oars.Step(0.85f, 0.05f, 0f);

            Assert.That(command.Paddle, Is.EqualTo(0f));
            Assert.That(command.Steer, Is.EqualTo(0f));
            Assert.That(command.Sit, Is.False);
            Assert.That(command.Stand, Is.False);
            Assert.That(command.Engaged, Is.False);
        }

        [Test]
        public void ReleasingAFingerThatWasNeverDownChangesNothing()
        {
            var oars = Fresh();
            oars.Release(OarSide.Left, 0.5f);

            Assert.That(Peek(oars, 0.5f).Paddle, Is.EqualTo(0f));
        }
    }

    public sealed class OarZonesTests
    {
        // iPhone-shaped: portrait, with a notch above and a home indicator
        // below, expressed the way Screen.safeArea reports it.
        private const float PhoneHeight = 2556f;
        private static readonly Rect PhoneSafeArea = new Rect(0f, 102f, 1179f, 2352f);

        private static Rect Gui => OarZones.GuiSafeArea(PhoneSafeArea, PhoneHeight);

        [Test]
        public void SafeAreaFlipsIntoImguiCoordinates()
        {
            var gui = Gui;

            Assert.That(gui.yMin, Is.EqualTo(PhoneHeight - PhoneSafeArea.yMax).Within(1e-3f));
            Assert.That(gui.height, Is.EqualTo(PhoneSafeArea.height).Within(1e-3f));
            Assert.That(gui.xMin, Is.EqualTo(PhoneSafeArea.xMin).Within(1e-3f));
        }

        [Test]
        public void TheTwoOarsSplitTheBottomOfTheSafeArea()
        {
            var gui = Gui;
            var left = OarZones.Zone(gui, OarSide.Left);
            var right = OarZones.Zone(gui, OarSide.Right);

            Assert.That(left.xMin, Is.EqualTo(gui.xMin).Within(1e-3f));
            Assert.That(right.xMax, Is.EqualTo(gui.xMax).Within(1e-3f));
            Assert.That(left.xMax, Is.LessThan(right.xMin), "a dead strip separates them");
            Assert.That(left.height, Is.EqualTo(right.height).Within(1e-3f));
            Assert.That(left.yMin, Is.EqualTo(right.yMin).Within(1e-3f));
        }

        [Test]
        public void AThumbOnEitherSideFindsItsOar()
        {
            var gui = Gui;
            var band = OarZones.BandHeight(gui);
            var y = gui.yMax - OarZones.GestureClearance(gui) - band * 0.5f;

            Assert.That(OarZones.Hit(gui, new Vector2(gui.xMin + 40f, y)), Is.EqualTo(OarSide.Left));
            Assert.That(OarZones.Hit(gui, new Vector2(gui.xMax - 40f, y)), Is.EqualTo(OarSide.Right));
        }

        [Test]
        public void TheSeamBelongsToNeitherOar()
        {
            var gui = Gui;
            var band = OarZones.BandHeight(gui);
            var y = gui.yMax - OarZones.GestureClearance(gui) - band * 0.5f;

            Assert.That(OarZones.Hit(gui, new Vector2(gui.center.x, y)), Is.Null,
                "a thumb resting on the middle must not flicker between sides");
        }

        [Test]
        public void TheHomeIndicatorStripIsNotAnOar()
        {
            var gui = Gui;

            Assert.That(
                OarZones.Hit(gui, new Vector2(gui.xMin + 40f, gui.yMax - 4f)),
                Is.Null,
                "a hold on that edge is the gesture iOS steals for the app switcher");
        }

        [Test]
        public void TheWaveKeepsTheTopOfTheScreen()
        {
            var gui = Gui;

            Assert.That(OarZones.Hit(gui, new Vector2(gui.center.x - 100f, gui.yMin + 10f)), Is.Null);
            Assert.That(
                OarZones.BandHeight(gui),
                Is.LessThan(gui.height * 0.5f),
                "the band is a strip along the bottom, not half the screen");
        }

        [Test]
        public void AShortScreenStillGetsAReachableBand()
        {
            var shortGui = new Rect(0f, 0f, 1200f, 500f);

            Assert.That(
                OarZones.BandHeight(shortGui),
                Is.GreaterThanOrEqualTo(OarZones.MinimumBandHeight - 1e-3f),
                "a third of a landscape phone's height is not much to aim at");
        }

        [Test]
        public void APopUpSwipeIsShorterThanTheBandButLongerThanAThumbRoll()
        {
            var gui = Gui;
            var swipe = OarZones.SwipeUpDistance(gui);

            Assert.That(swipe, Is.GreaterThanOrEqualTo(OarZones.MinimumSwipeUp - 1e-3f),
                "a swipe short enough to happen by accident would stand the rider up at random");
            Assert.That(swipe, Is.LessThan(OarZones.BandHeight(gui)),
                "a thumb cannot travel further up than the band it started in");
        }

        [Test]
        public void ATinyScreenNeverProducesABandTallerThanItself()
        {
            var tiny = new Rect(0f, 0f, 200f, 60f);
            var band = OarZones.BandHeight(tiny);

            Assert.That(band, Is.GreaterThanOrEqualTo(0f));
            Assert.That(band, Is.LessThanOrEqualTo(tiny.height));
            Assert.That(OarZones.Zone(tiny, OarSide.Left).yMin, Is.GreaterThanOrEqualTo(tiny.yMin - 1e-3f));
        }
    }
}
