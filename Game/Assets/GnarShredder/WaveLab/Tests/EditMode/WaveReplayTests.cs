using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveReplayTests
    {
        [Test]
        public void ReplayRecorderCollectsFramesAndFinalizes()
        {
            var recorder = new WaveReplayRecorder();
            recorder.BeginRecording(
                BathymetryPresetKind.Reef,
                2.2f, 6.5f, 0f, 0f, 12f,
                simTime: 10.0f,
                WaveLabCamera.ViewMode.Chase);

            Assert.That(recorder.IsRecording, Is.True);

            recorder.RecordFrame(10.0f, new Vector3(0, 0, 10), Quaternion.identity, 0f, RiderPose.Riding, false, false);
            recorder.RecordFrame(10.1f, new Vector3(0, 0, 11), Quaternion.identity, 0.2f, RiderPose.Carving, false, true);

            var telemetry = new RideTelemetry { StartTime = 10.0f, EndTime = 10.1f, Duration = 0.1f, WaveScore = 7.5f };
            var completed = recorder.FinishRecording(telemetry);

            Assert.That(recorder.IsRecording, Is.False);
            Assert.That(completed, Is.Not.Null);
            Assert.That(completed.Frames.Count, Is.EqualTo(2));
            Assert.That(completed.OriginalCameraMode, Is.EqualTo(WaveLabCamera.ViewMode.Chase));
            Assert.That(completed.Telemetry.WaveScore, Is.EqualTo(7.5f));
        }

        [Test]
        public void ReplayDataInterpolatesSampleBetweenFrames()
        {
            var replay = new WaveReplayData
            {
                StartTime = 0f,
                Duration = 2f,
                Frames = new List<ReplayFrame>
                {
                    new ReplayFrame { SimTime = 0f, Position = new Vector3(0, 0, 0), Steer = 0f },
                    new ReplayFrame { SimTime = 2f, Position = new Vector3(10, 0, 20), Steer = 1f }
                }
            };

            var mid = replay.Sample(1.0f);

            Assert.That(mid.Position.x, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(mid.Position.z, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(mid.Steer, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void ReplayPlayerStepsAndSeeksCorrectly()
        {
            var replay = new WaveReplayData
            {
                StartTime = 10f,
                Duration = 4f,
                Frames = new List<ReplayFrame>
                {
                    new ReplayFrame { SimTime = 10f, Position = Vector3.zero },
                    new ReplayFrame { SimTime = 14f, Position = Vector3.forward * 40f }
                }
            };

            var player = new WaveReplayPlayer();
            player.LoadReplay(replay);
            Assert.That(player.CurrentTime, Is.EqualTo(10f));

            player.Play();
            player.Step(2.0f);
            Assert.That(player.CurrentTime, Is.EqualTo(12f));
            Assert.That(player.NormalizedProgress, Is.EqualTo(0.5f).Within(1e-4f));

            player.SeekNormalized(0.75f);
            Assert.That(player.CurrentTime, Is.EqualTo(13f));
            Assert.That(player.NormalizedProgress, Is.EqualTo(0.75f).Within(1e-4f));
        }
    }
}
