using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>Trim, free cameras and the pre-roll prepend: the pieces edit
    /// mode adds around the existing director and recorder.</summary>
    public sealed class ReplayEditTests
    {
        [Test]
        public void TrimPointsClampAgainstEachOther()
        {
            var director = new DirectorModeManager();
            director.Reset();

            director.SetTrimIn(0.3f);
            director.SetTrimOut(0.6f);
            Assert.That(director.TrimIn, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(director.TrimOut, Is.EqualTo(0.6f).Within(1e-5f));

            // In cannot cross out; it stops one minimum span short.
            director.SetTrimIn(0.9f);
            Assert.That(director.TrimIn, Is.EqualTo(0.6f - DirectorModeManager.MinimumTrimSpan).Within(1e-5f));

            // Out cannot cross in either.
            director.SetTrimOut(0.1f);
            Assert.That(director.TrimOut, Is.EqualTo(director.TrimIn + DirectorModeManager.MinimumTrimSpan).Within(1e-5f));

            director.Reset();
            Assert.That(director.TrimIn, Is.EqualTo(0f));
            Assert.That(director.TrimOut, Is.EqualTo(1f));
        }

        [Test]
        public void FreeCamerasCutWithoutThePass()
        {
            var director = new DirectorModeManager();
            director.ResetEntitlementForTesting();
            Assert.That(director.CanCut, Is.False);

            director.FreeCameras = true;
            Assert.That(director.CanCut, Is.True);
            Assert.That(director.ShouldShowWatermark, Is.False);
            Assert.That(director.TryAddCut(0.5f, WaveLabCamera.ViewMode.Wide), Is.True);
            Assert.That(director.ResolveCameraForTime(0.75f, WaveLabCamera.ViewMode.Chase), Is.EqualTo(WaveLabCamera.ViewMode.Wide));
            Assert.That(director.ResolveCameraForTime(0.25f, WaveLabCamera.ViewMode.Chase), Is.EqualTo(WaveLabCamera.ViewMode.Chase));

            director.ResetEntitlementForTesting();
            Assert.That(director.FreeCameras, Is.False);
        }

        [Test]
        public void PrependedFramesMoveTheStartBackAndStretchTheDuration()
        {
            var recorder = new WaveReplayRecorder();
            recorder.BeginRecording(BathymetryPresetKind.Reef, 2.2f, 6.5f, 0f, 0f, 12f, simTime: 10f, WaveLabCamera.ViewMode.Chase);
            recorder.RecordFrame(10f, Vector3.zero, Quaternion.identity, 0f, RiderPose.Riding, false, false);
            recorder.RecordFrame(11f, Vector3.forward, Quaternion.identity, 0f, RiderPose.Riding, false, false);

            recorder.PrependFrames(new List<ReplayFrame>
            {
                new ReplayFrame { SimTime = 7f, Pose = RiderPose.Prone },
                new ReplayFrame { SimTime = 8f, Pose = RiderPose.Prone }
            });

            // The tail after the ride ends is part of the take.
            recorder.RecordFrame(12.5f, Vector3.forward * 2f, Quaternion.identity, 0f, RiderPose.Prone, true, false);

            var telemetry = new RideTelemetry { StartTime = 10f, EndTime = 11f, Duration = 1f };
            var replay = recorder.FinishRecording(telemetry);

            Assert.That(replay.StartTime, Is.EqualTo(7f));
            Assert.That(replay.Frames.Count, Is.EqualTo(5));
            Assert.That(replay.Frames[0].SimTime, Is.EqualTo(7f));
            Assert.That(replay.Duration, Is.EqualTo(5.5f).Within(1e-5f));
            Assert.That(replay.Sample(7.5f).Pose, Is.EqualTo(RiderPose.Prone));
        }

        [Test]
        public void CutCameraCycleCoversEveryRideCamera()
        {
            var cameras = RideSessionManager.CutCameras;
            Assert.That(cameras.Length, Is.GreaterThanOrEqualTo(6));
            Assert.That(new HashSet<WaveLabCamera.ViewMode>(cameras).Count, Is.EqualTo(cameras.Length), "no camera listed twice");
            Assert.That(cameras, Does.Contain(WaveLabCamera.ViewMode.Chase));
            Assert.That(cameras, Does.Contain(WaveLabCamera.ViewMode.NoseCam));
        }
    }
}
