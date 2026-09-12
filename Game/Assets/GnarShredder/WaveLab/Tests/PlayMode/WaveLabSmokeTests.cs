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

        /// <summary>
        /// The swell cap moved from 3 m to 5 m, and the top of a slider is the
        /// first thing anyone drags. A fault at the cap would pause the sim on
        /// its last good snapshot -- which reads as a frozen wave, not as a
        /// limit -- so the cap has to survive a run, and it has to actually
        /// build a taller face than the old cap did or "bigger waves" is a lie
        /// the slider tells.
        /// </summary>
        [UnityTest]
        public IEnumerator TheTopOfTheSwellSliderRunsCleanAndBuildsATallerFace()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);

            yield return PeakFace(root, 3f);
            var atOldCap = _peakFace;
            yield return PeakFace(root, WaveSimulationSettings.MaximumSwellHeight);
            var atNewCap = _peakFace;

            Assert.That(root.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.None),
                "the top of the swell slider must not fault the solver");
            Assert.That(atNewCap, Is.GreaterThan(atOldCap),
                "raising the cap has to raise the face, not just the break");
        }

        private float _peakFace;

        /// <summary>Tallest crest seen over the shelf across a settling run.</summary>
        private IEnumerator PeakFace(WaveLabController root, float swellHeight)
        {
            root.SetSwellHeight(swellHeight);
            _peakFace = 0f;

            var grid = root.Grid;
            // Scan the whole basin rather than one transect: a bigger swell
            // breaks further out, so a fixed line can sit behind the peak and
            // read the spent bore instead of the face.
            for (var frame = 0; frame < 420; frame++)
            {
                yield return null;
                if (frame < 120) { continue; }

                for (var i = 0; i <= 16; i++)
                {
                    for (var j = 0; j <= 24; j++)
                    {
                        var x = grid.Origin.x + grid.Size.x * (i / 16f);
                        var z = grid.Origin.y + grid.Size.y * (j / 24f);
                        if (root.Query.TrySample(new Vector2(x, z), out var sample))
                        {
                            _peakFace = Mathf.Max(_peakFace, sample.SurfaceHeight);
                        }
                    }
                }
            }

            Debug.Log($"peak face at swell {swellHeight:F2} = {_peakFace:F3} m");
        }
    }
}
