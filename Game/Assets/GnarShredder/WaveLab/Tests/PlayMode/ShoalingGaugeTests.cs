using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Not part of the regression suite ([Explicit]): logs the wave-height
    /// budget along three shore-normal transects of the Reef preset — still
    /// depth, crest, trough, height and the strongest breaker phase seen at
    /// each station over a few wave periods — so shoaling, the break point and
    /// the bore decay can be read off in one table.
    /// </summary>
    public sealed class ShoalingGaugeTests
    {
        private const int Stations = 40;
        private static readonly float[] Columns = { -20f, 0f, 20f };

        [UnityTest]
        [Explicit("diagnostic table, run via -testFilter")]
        [Timeout(300000)]
        public IEnumerator LogReefShoalingCurve()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.SetPreset(BathymetryPresetKind.Reef);
            root.SetSwellHeight(2.2f);
            root.SetSwellPeriod(6.5f);
            root.SetSpeed(4f);
            root.CameraRig.enabled = false;

            var grid = root.Query.Grid;
            var min = new float[Columns.Length, Stations];
            var max = new float[Columns.Length, Stations];
            var depth = new float[Columns.Length, Stations];
            var phase = new int[Columns.Length, Stations];
            var roller = new float[Columns.Length, Stations];
            for (var i = 0; i < Columns.Length; i++)
            {
                for (var j = 0; j < Stations; j++)
                {
                    min[i, j] = float.PositiveInfinity;
                    max[i, j] = float.NegativeInfinity;
                }
            }

            // Spin up 40 s so the first groups have crossed the pool, then
            // record 30 s (~4.6 periods).
            while (root.Solver == null || root.Solver.Tick < 2400)
            {
                yield return null;
            }

            var startTick = root.Solver.Tick;
            while (root.Solver.Tick - startTick < 1800)
            {
                yield return null;
                for (var i = 0; i < Columns.Length; i++)
                {
                    for (var j = 0; j < Stations; j++)
                    {
                        var probe = new Vector2(Columns[i], grid.Origin.y + (j + 0.5f) * grid.Size.y / Stations);
                        if (!root.Query.TrySample(probe, out var sample) || !sample.IsValid)
                        {
                            continue;
                        }

                        min[i, j] = Mathf.Min(min[i, j], sample.SurfaceHeight);
                        max[i, j] = Mathf.Max(max[i, j], sample.SurfaceHeight);
                        depth[i, j] = sample.Depth;
                        phase[i, j] = Mathf.Max(phase[i, j], (int)sample.BreakerPhase);
                        roller[i, j] = Mathf.Max(roller[i, j], sample.RollerEnergy);
                    }
                }
            }

            for (var i = 0; i < Columns.Length; i++)
            {
                var table = new StringBuilder();
                table.AppendLine($"ShoalingGauge x={Columns[i]:F0}  z  depth  crest  trough  H  phase  roller");
                for (var j = 0; j < Stations; j++)
                {
                    var z = grid.Origin.y + (j + 0.5f) * grid.Size.y / Stations;
                    table.AppendLine(
                        $"ShoalingGauge {z,6:F1} {depth[i, j],6:F2} {max[i, j],6:F2} {min[i, j],7:F2} " +
                        $"{max[i, j] - min[i, j],5:F2} {phase[i, j],5} {roller[i, j],7:F3}");
                }

                Debug.Log(table.ToString());
            }
        }
    }
}
