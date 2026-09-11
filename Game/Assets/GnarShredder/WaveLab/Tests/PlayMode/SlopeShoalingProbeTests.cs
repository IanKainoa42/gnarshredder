using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Splits the slope over-shoaling defect into "linear" and "nonlinear".
    /// Hansen &amp; Svendsen's 1:34.26 beach is the clean case (its paddle
    /// measures +3% on an infinite flat basin), and over d 0.3525 → 0.1386
    /// fixture the solver shoals as d^-0.72, Ks 1.96, against linear Airy
    /// d^-0.191 / Ks 1.195 and the lab's d^-0.28 / Ks 1.299 — 64% of extra
    /// growth to account for.
    ///
    /// Airy shoaling carries no amplitude, so the same fixture run at
    /// shrinking wave heights separates the two candidates: an exponent that
    /// stays at 0.72 as the wave gets small is a linear or numerical error
    /// (MUSCL reconstruction, the Audusse bed source, the Madsen–Sørensen
    /// dispersion at falling kd), while one that falls toward 0.19 is genuine
    /// nonlinear amplification and points at the second-order terms.
    ///
    /// The span is ×1, ×1/2, ×1/4, ×1/7 rather than powers of four:
    /// <see cref="WaveSimulationSettings.MinimumSwellHeight"/> is 0.1 m, and
    /// H&amp;S's paddle asks 0.70 m, so anything below ×1/7 is silently
    /// clamped back up and would measure the wrong amplitude.
    ///
    /// Each run also dumps the flat lead-in, so the incident height is
    /// verified in the same run as the shoaling it feeds.
    /// </summary>
    public sealed class SlopeShoalingProbeTests
    {
        private const string Fixture = "hansen-svendsen-1979-051041";
        private const string WaveShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute";
        private const string BreakerShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute";
        private const float PublicDeltaTime = 1f / 60f;
        private const float TransitMargin = 1.5f;
        private const int RecordPeriods = 3;
        private const int SampleStride = 2;

        /// <summary>Rows between H(x) dump lines: 2.5 pool m.</summary>
        private const int RowStride = 8;

        private static readonly float[] AmplitudeFactors = { 1f, 0.5f, 0.25f, 1f / 7f };

        [UnityTest]
        [Explicit("slope-shoaling amplitude probe; run via -testFilter and read the 'probe' lines from the log")]
        [Timeout(2700000)]
        public IEnumerator ShoalingExponentAcrossAmplitudes()
        {
            var report = new StringBuilder();
            foreach (var factor in AmplitudeFactors)
            {
                yield return RunOne(factor, report);
            }

            Debug.Log(report.ToString());
        }

        private static IEnumerator RunOne(float factor, StringBuilder report)
        {
            var path = Path.Combine(Application.dataPath, "GnarShredder/WaveLab/Tests/Fixtures", Fixture + ".json");
            var reference = RegressionScenario.Load(new TextAsset(File.ReadAllText(path)));
            var asked = reference.incidentWaveHeight * factor;
            reference.incidentWaveHeight = asked;
            var flume = FlumeScenario.Build(reference);

            // A clamp here would quietly measure a different amplitude than
            // the one the exponent gets attributed to.
            var pooled = asked * flume.LengthScale;
            Assert.That(
                flume.Settings.SwellHeight,
                Is.EqualTo(pooled).Within(1e-4f),
                $"paddle height clamped: asked {pooled:F4} m, got {flume.Settings.SwellHeight:F4} m");

#if UNITY_EDITOR
            var waveShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(WaveShaderPath);
            var breakerShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(BreakerShaderPath);
#else
            var waveShader = Resources.Load<ComputeShader>("WaveSolver");
            var breakerShader = Resources.Load<ComputeShader>("Breaker");
#endif
            Assert.That(waveShader, Is.Not.Null);
            Assert.That(breakerShader, Is.Not.Null);

            var lastGaugeRow = 0;
            foreach (var row in flume.GaugeRows)
            {
                lastGaugeRow = Mathf.Max(lastGaugeRow, row);
            }

            var period = flume.Settings.SwellPeriod;
            var settleSeconds = flume.TransitSeconds(lastGaugeRow) * TransitMargin + RecordPeriods * period;
            var recordSeconds = RecordPeriods * period;
            var maker = new WaveMaker(flume.Settings, FlumeScenario.TargetOffshoreDepth, 7, continuous: true);
            var solver = new GpuNearshoreSolver(
                flume.Grid, flume.Bathymetry, flume.Settings, maker, waveShader, PublicDeltaTime, breakerShader,
                spongeCells: FlumeScenario.SpongeRows);
            try
            {
                var settleTicks = Mathf.CeilToInt(settleSeconds / PublicDeltaTime);
                for (var tick = 0; tick < settleTicks; tick++)
                {
                    Assert.That(solver.Step(), Is.True, $"solver fault {solver.Fault.Code} at tick {solver.Tick}");
                    if (tick % 600 == 599)
                    {
                        yield return null;
                    }
                }

                var width = flume.Grid.Width;
                var column = width / 2;
                var rowMinima = new float[flume.SpongeStartRow];
                var rowMaxima = new float[flume.SpongeStartRow];
                for (var row = 0; row < rowMinima.Length; row++)
                {
                    rowMinima[row] = float.PositiveInfinity;
                    rowMaxima[row] = float.NegativeInfinity;
                }

                var firstBreakingRow = int.MaxValue;
                var recordTicks = Mathf.CeilToInt(recordSeconds / PublicDeltaTime);
                for (var tick = 0; tick < recordTicks; tick++)
                {
                    Assert.That(solver.Step(), Is.True, $"solver fault {solver.Fault.Code} at tick {solver.Tick}");
                    if (tick % SampleStride != 0)
                    {
                        continue;
                    }

                    var hydro = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics);
                    var breaker = AsyncGPUReadback.Request(solver.Snapshot.BreakerState);
                    hydro.WaitForCompletion();
                    breaker.WaitForCompletion();
                    Assert.That(hydro.hasError || breaker.hasError, Is.False);
                    var state = hydro.GetData<Vector4>();
                    var phases = breaker.GetData<Vector4>();
                    for (var row = 0; row < rowMinima.Length; row++)
                    {
                        var eta = state[row * width + column].w;
                        rowMinima[row] = Mathf.Min(rowMinima[row], eta);
                        rowMaxima[row] = Mathf.Max(rowMaxima[row], eta);
                        if (row >= firstBreakingRow)
                        {
                            continue;
                        }

                        var phase = phases[row * width + column].y;
                        if (phase >= (float)BreakerPhase.Active && phase <= (float)BreakerPhase.Bore)
                        {
                            firstBreakingRow = row;
                        }
                    }

                    if (tick % 300 == 0)
                    {
                        yield return null;
                    }
                }

                var breakX = firstBreakingRow == int.MaxValue
                    ? float.NaN
                    : flume.FixtureXAtRow(firstBreakingRow);
                report.AppendLine(
                    $"probe x{factor:F4}: asked H {asked:F5} fixture ({flume.Settings.SwellHeight:F4} pool m), "
                    + $"{flume.Grid.Height} rows, settled {settleSeconds:F0} s, first breaking at x={breakX:F3}");
                report.AppendLine("  probe H(x): factor x d H (fixture units)");
                for (var row = 0; row < rowMinima.Length; row += RowStride)
                {
                    if (float.IsInfinity(rowMinima[row]))
                    {
                        continue;
                    }

                    var stillWater = flume.Bathymetry.DepthAt(column, row) / flume.LengthScale;
                    var height = (rowMaxima[row] - rowMinima[row]) / flume.LengthScale;
                    report.AppendLine(
                        $"    px {factor:F4} {flume.FixtureXAtRow(row):F3} {stillWater:F4} {height:F5}");
                }
            }
            finally
            {
                solver.Dispose();
            }
        }
    }
}
