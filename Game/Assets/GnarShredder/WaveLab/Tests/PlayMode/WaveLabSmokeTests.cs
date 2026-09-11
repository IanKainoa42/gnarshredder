using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveLabSmokeTests
    {
        [UnityTest]
        public IEnumerator WaveLabSceneExposesEveryApprovedControl()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            Assert.That(root.Hud, Is.Not.Null);
            Assert.That(root.Hud.ControlNames, Is.EquivalentTo(new[]
            {
                "Preset", "Swell Height", "Swell Period", "Direction", "Tide", "Group Interval",
                "Speed", "Pause", "Step", "Reset", "Replay",
                "Surfer", "Control", "Stance", "Tilt",
                "View", "Neon Grid",
                "Telemetry", "Surfer Marker", "Copy Diagnostics",
                "Tuning"
            }));
            Assert.That(root.IsReady, Is.True);
        }

        [UnityTest]
        public IEnumerator PauseAndStepAdvanceExactlyOnePublicTick()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.TogglePause();
            var initialTick = root.Solver.Tick;
            yield return null;
            Assert.That(root.Solver.Tick, Is.EqualTo(initialTick));

            root.StepOnce();
            yield return null;
            Assert.That(root.Solver.Tick, Is.EqualTo(initialTick + 1));
        }

        [UnityTest]
        public IEnumerator PresetChangeResetsThePublicClock()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.StepOnce();
            yield return null;
            Assert.That(root.Solver.Tick, Is.EqualTo(1));
            // Must differ from the boot default (Reef) or SetPreset no-ops.
            root.SetPreset(BathymetryPresetKind.LeftPoint);
            Assert.That(root.Solver.Tick, Is.EqualTo(0));
            Assert.That(root.Preset, Is.EqualTo(BathymetryPresetKind.LeftPoint));
        }
    }
}
