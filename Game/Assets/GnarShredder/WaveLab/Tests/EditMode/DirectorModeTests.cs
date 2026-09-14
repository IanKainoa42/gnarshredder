using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class DirectorModeTests
    {
        [Test]
        public void FreeUsersAreLockedToOriginalRidingView()
        {
            var director = new DirectorModeManager();
            director.ResetEntitlementForTesting();

            Assert.That(director.IsDirectorPassUnlocked, Is.False);
            Assert.That(director.ShouldShowWatermark, Is.True);

            // Attempting to add a cut fails on free tier
            var added = director.TryAddCut(0.5f, WaveLabCamera.ViewMode.Wide);
            Assert.That(added, Is.False);
            Assert.That(director.Cuts.Count, Is.EqualTo(0));

            // View resolution always returns original riding view
            var view = director.ResolveCameraForTime(0.5f, WaveLabCamera.ViewMode.Chase);
            Assert.That(view, Is.EqualTo(WaveLabCamera.ViewMode.Chase));
        }

        [Test]
        public void DirectorPassUnlocksMultiCamCuttingAndWatermarkRemoval()
        {
            var director = new DirectorModeManager();
            director.ResetEntitlementForTesting();

            director.UnlockDirectorPass();
            Assert.That(director.IsDirectorPassUnlocked, Is.True);
            Assert.That(director.ShouldShowWatermark, Is.False);

            // Add camera cuts
            Assert.That(director.TryAddCut(0.0f, WaveLabCamera.ViewMode.Shoreline), Is.True);
            Assert.That(director.TryAddCut(0.4f, WaveLabCamera.ViewMode.FollowCrest), Is.True);
            Assert.That(director.TryAddCut(0.8f, WaveLabCamera.ViewMode.Wide), Is.True);

            // Verify cut resolution along timeline
            Assert.That(director.ResolveCameraForTime(0.1f, WaveLabCamera.ViewMode.Chase), Is.EqualTo(WaveLabCamera.ViewMode.Shoreline));
            Assert.That(director.ResolveCameraForTime(0.5f, WaveLabCamera.ViewMode.Chase), Is.EqualTo(WaveLabCamera.ViewMode.FollowCrest));
            Assert.That(director.ResolveCameraForTime(0.9f, WaveLabCamera.ViewMode.Chase), Is.EqualTo(WaveLabCamera.ViewMode.Wide));
        }
    }
}
