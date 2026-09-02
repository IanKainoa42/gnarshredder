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
        public void PortraitOnAPhoneWidensWellPastTheDefaultLens()
        {
            // iPhone portrait. Unity's field of view is vertical, so the stock
            // 60° leaves barely 30° of horizontal — the wave arrives from
            // off-frame before you can see it coming.
            const float aspect = 1179f / 2556f;
            var stock = WaveLabCamera.VerticalFovFor(WaveLabCamera.BaseVerticalFov, 1f / aspect);
            var framed = WaveLabCamera.FramingFov(WaveLabCamera.MobileVerticalFov, aspect);
            var horizontal = WaveLabCamera.VerticalFovFor(framed, 1f / aspect);

            Assert.That(stock, Is.LessThan(35f), "this is the framing being fixed");
            Assert.That(horizontal, Is.GreaterThan(stock * 1.5f));
            Assert.That(framed, Is.LessThanOrEqualTo(WaveLabCamera.MaximumVerticalFov + 1e-3f),
                "widening stops before the frame edge distorts the wave face");
        }

        [Test]
        public void LandscapeIsAlreadyWideEnoughToLeaveAlone()
        {
            const float aspect = 2556f / 1179f;
            var framed = WaveLabCamera.FramingFov(WaveLabCamera.MobileVerticalFov, aspect);

            Assert.That(framed, Is.EqualTo(WaveLabCamera.MobileVerticalFov).Within(1e-3f),
                "a wide aspect already clears the horizontal minimum on its own");
        }

        [Test]
        public void HorizontalFovIsTheAspectInverseOfVertical()
        {
            var vertical = WaveLabCamera.VerticalFovFor(90f, 1.5f);
            var round = WaveLabCamera.VerticalFovFor(vertical, 1f / 1.5f);

            Assert.That(round, Is.EqualTo(90f).Within(1e-3f));
        }

        [Test]
        public void ADegenerateAspectDoesNotProduceANonsenseLens()
        {
            Assert.That(WaveLabCamera.VerticalFovFor(80f, 0f), Is.EqualTo(80f));
            Assert.That(WaveLabCamera.FramingFov(70f, 0f), Is.InRange(70f, 95f));
        }

        [Test]
        public void AlongShoreLookKeepsTrackingWithinTheLimit()
        {
            var clamped = WaveLabCamera.ClampFacingTheWave(new Vector3(1f, 0f, 0f)).normalized;
            var yaw = Vector3.SignedAngle(Vector3.back, clamped, Vector3.up);
            Assert.That(Mathf.Abs(yaw), Is.LessThanOrEqualTo(75.01f));
            Assert.That(clamped.x, Is.GreaterThan(0.5f), "still leans toward the target side");
        }

        [Test]
        public void ViewButtonReachesEveryView()
        {
            // The View button is the only way to change shot, so any mode it
            // cannot walk to is dead code the player will never see. Chase
            // shipped that way: implemented, named, and unreachable.
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var seen = new System.Collections.Generic.HashSet<WaveLabCamera.ViewMode>();
            var mode = WaveLabCamera.ViewMode.FollowCrest;
            for (var i = 0; i < modes.Length + 1; i++)
            {
                seen.Add(mode);
                mode = WaveLabHUD.NextView(mode);
            }

            CollectionAssert.AreEquivalent(modes, seen,
                "every ViewMode must be reachable by pressing View repeatedly");
        }

        [Test]
        public void ViewCycleReturnsToWhereItStarted()
        {
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var mode = WaveLabCamera.ViewMode.FollowCrest;
            for (var i = 0; i < modes.Length; i++)
            {
                mode = WaveLabHUD.NextView(mode);
            }

            Assert.That(mode, Is.EqualTo(WaveLabCamera.ViewMode.FollowCrest),
                "the cycle must be a single loop, not a chain with a dead end");
        }

        [Test]
        public void EveryViewHasItsOwnName()
        {
            var modes = (WaveLabCamera.ViewMode[])System.Enum.GetValues(typeof(WaveLabCamera.ViewMode));
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var mode in modes)
            {
                var name = Localization.GetViewName(mode);
                Assert.That(name, Is.Not.Null.And.Not.Empty, mode.ToString());
                Assert.That(names.Add(name), Is.True,
                    $"two views share the label '{name}' — the HUD cannot tell them apart");
            }
        }

    }
}
