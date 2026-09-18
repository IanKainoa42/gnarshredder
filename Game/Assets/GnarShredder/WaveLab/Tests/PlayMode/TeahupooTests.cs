using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class TeahupooTests
    {
        [UnityTest]
        public IEnumerator SelectionLoadsConditionsAndResetKeepsUserEdits()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            root.SetPreset(BathymetryPresetKind.Teahupoo);
            Assert.That(root.SwellPeriod, Is.EqualTo(16f));
            Assert.That(root.SwellHeight, Is.EqualTo(3.5f));
            Assert.That(root.GroupInterval, Is.EqualTo(48f));
            root.SetSwellHeight(3f);
            root.SetTide(-0.5f);
            root.ResetSimulation();
            Assert.That(root.SwellHeight, Is.EqualTo(3f));
            Assert.That(root.Tide, Is.EqualTo(-0.5f));
            Assert.That(root.Solver.Tick, Is.Zero);
            // Wait for the new GPU field, then verify tide reaches the real water query.
            for (var frame = 0; frame < 30; frame++) { yield return null; }
            Assert.That(root.Query.TrySample(new Vector2(0f, -70f), out var sample), Is.True);
            Assert.That(sample.Depth, Is.EqualTo(17.5f).Within(0.1f));
            root.SetPreset(BathymetryPresetKind.Reef);
            Assert.That(root.Preset, Is.EqualTo(BathymetryPresetKind.Reef));
        }

        [UnityTest]
        public IEnumerator ReselectingTeahupooRestoresEveryCondition()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            root.SetPreset(BathymetryPresetKind.Teahupoo);
            root.SetSwellHeight(4f);
            root.SetSwellPeriod(8f);
            root.SetDirection(25f);
            root.SetTide(1f);
            root.SetGroupInterval(18f);
            root.SetPreset(BathymetryPresetKind.Teahupoo);
            Assert.That(root.SwellHeight, Is.EqualTo(3.5f));
            Assert.That(root.SwellPeriod, Is.EqualTo(16f));
            Assert.That(root.DirectionDegrees, Is.EqualTo(0f));
            Assert.That(root.Tide, Is.EqualTo(0.4f));
            Assert.That(root.GroupInterval, Is.EqualTo(48f));
            Assert.That(root.Solver.Settings.SwellHeight, Is.EqualTo(root.SwellHeight));
            Assert.That(root.Solver.Settings.SwellPeriod, Is.EqualTo(root.SwellPeriod));
            Assert.That(root.Solver.Settings.DirectionDegrees, Is.EqualTo(root.DirectionDegrees));
            Assert.That(root.Solver.Settings.Tide, Is.EqualTo(root.Tide));
            Assert.That(root.Solver.Settings.GroupInterval, Is.EqualTo(root.GroupInterval));
            Assert.That(root.Solver.Tick, Is.Zero);
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator ReferenceConditionsBreakWithoutSolverFaults()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            root.SetPreset(BathymetryPresetKind.Teahupoo);
            root.SetSpeed(4f);
            root.CameraRig.enabled = false;
            var camera = root.CameraRig.Camera;
            camera.transform.position = new Vector3(-55f, 38f, 48f);
            camera.transform.LookAt(new Vector3(0f, 0f, 0f));
            var peak = 0f;
            var breakingSamples = 0;
            var maxVertices = 0;
            var captured = false;
            for (var frame = 0; frame < 60000 && root.Solver.Tick < 4320; frame++)
            {
                yield return null;
                Assert.That(root.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
                if (root.Solver.Tick < 1200) { continue; }
                for (var x = -30f; x <= 30f; x += 10f)
                for (var z = -25f; z <= 45f; z += 5f)
                {
                    if (!root.Query.TrySample(new Vector2(x, z), out var sample)) { continue; }
                    Assert.That(float.IsNaN(sample.SurfaceHeight) || float.IsInfinity(sample.SurfaceHeight), Is.False);
                    peak = Mathf.Max(peak, sample.SurfaceHeight);
                    if (sample.BreakerPhase == BreakerPhase.Active) { breakingSamples++; }
                }
                maxVertices = Mathf.Max(maxVertices, root.BarrelLip.VertexCount);
                if (!captured && root.BarrelLip.VertexCount > 100 && root.Solver.Tick > 1800)
                {
                    Capture(camera);
                    captured = true;
                }
            }
            Debug.Log($"Teahupoo: tick={root.Solver.Tick}, peak elevation={peak:F3}m, active samples={breakingSamples}, lip vertices={maxVertices}");
            Assert.That(root.Solver.Tick, Is.GreaterThanOrEqualTo(4320));
            Assert.That(peak, Is.GreaterThan(0.5f));
            Assert.That(breakingSamples, Is.GreaterThan(0), "reef must trigger actual breaking, not only a rendered lip");
            Assert.That(maxVertices, Is.GreaterThan(100), "breaking must produce a visible lip");
            if (!captured) { Capture(camera); }
        }

        private static void Capture(Camera camera)
        {
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0f, 0f, 1280f, 720f), 0, 0);
                texture.Apply();
                var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../TestResults/teahupoo.png"));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                Object.Destroy(texture);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
