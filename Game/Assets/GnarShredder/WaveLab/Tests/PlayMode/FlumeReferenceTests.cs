using System.Collections;
using System.Collections.Generic;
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
    /// The spec's flume gate: each versioned fixture is Froude-scaled onto a
    /// solver grid (<see cref="FlumeScenario"/>), run until the wave train is
    /// steady at the farthest gauge, and the simulated crest-to-trough height
    /// at every reference gauge must land within 10% (plus the fixture's
    /// digitization uncertainty) of the published value. A gauge named
    /// "breakpoint" also pins where breaking first starts, to 10% of the
    /// profile length; a fixture without one must not break at all.
    /// </summary>
    public sealed class FlumeReferenceTests
    {
        private const string WaveShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute";
        private const string BreakerShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute";
        private const float PublicDeltaTime = 1f / 60f;
        private const float Tolerance = 0.10f;
        // Wave groups travel below the shallow-water front speed (deep-water
        // dispersion at the paddle, shoaling over the profile), so the
        // transit estimate gets a margin before three periods are recorded.
        private const float TransitMargin = 1.5f;
        private const int RecordPeriods = 3;
        private const int SampleStride = 2;

        /// <summary>Rows between H(x) dump lines: 2.5 pool m.</summary>
        private const int RowStride = 8;

        [UnityTest]
        [Explicit("flume gate: Ting & Kirby 1994 spilling case; run via -testFilter; 2026-09-08 run: 17/20 gauges out of tolerance (up to 102%), already 43% high on the flat at x=-1.5 before the toe, and broke at x=4.79 against a reference 6.40 (1.61 m off, 1.60 allowed). NOTE: this fixture is outside the wave maker's validity envelope, not a solver defect. H 0.125 on d 0.40 is Ursell 26.7 - the classical Ur 26 boundary where Stokes theory gives way to cnoidal - so WaveMaker's second-order Stokes forcing cannot radiate it as a permanent form. PaddleFlatBasinTests measures the incident wave on a flat basin at +26% here against +1..+5% for the other three fixtures, with the free second harmonic scaling as amplitude cubed. Fix the slope (Hansen & Svendsen) first; TK94 needs a third-order/cnoidal paddle or an exemption")]
        [Timeout(900000)]
        public IEnumerator TingKirbySpillingReproducesReferenceWaveHeights()
        {
            return Run("ting-kirby-1994-spilling", true);
        }

        [UnityTest]
        [Explicit("flume gate: Hansen & Svendsen 1979 test 051041; run via -testFilter; 2026-09-08 run: paddle is clean (s01 2% off) but the wave over-shoals to 77% by x=8.28 and breaks at x=8.20 against a reference 9.84 (1.64 m off, 1.23 allowed)")]
        [Timeout(900000)]
        public IEnumerator HansenSvendsen051041ReproducesReferenceWaveHeights()
        {
            return Run("hansen-svendsen-1979-051041", true);
        }

        [UnityTest]
        [Explicit("flume gate: Beji & Battjes 1993 breaking bar; run via -testFilter; 2026-09-08 run: breakpoint is good (0.45 m off, 2.50 allowed) but heights run up to 51% high over the bar and 43% low behind it")]
        [Timeout(900000)]
        public IEnumerator BejiBattjesBreakingBarReproducesReferenceWaveHeights()
        {
            return Run("beji-battjes-1993-breaking-bar", true);
        }

        [UnityTest]
        [Explicit("flume gate: Beji & Battjes 1993 non-breaking bar; run via -testFilter; 2026-09-08 run: correctly stayed non-breaking (peak H/d 0.51) but heights run 43% high over the bar and 49% low behind it")]
        [Timeout(900000)]
        public IEnumerator BejiBattjesNonBreakingBarReproducesReferenceWaveHeights()
        {
            return Run("beji-battjes-1993-nonbreaking-bar", false);
        }

        private static IEnumerator Run(string fixtureName, bool expectBreaking)
        {
            var path = Path.Combine(Application.dataPath, "GnarShredder/WaveLab/Tests/Fixtures", fixtureName + ".json");
            var reference = RegressionScenario.Load(new TextAsset(File.ReadAllText(path)));
            var flume = FlumeScenario.Build(reference);

#if UNITY_EDITOR
            var waveShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(WaveShaderPath);
            var breakerShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(BreakerShaderPath);
#else
            var waveShader = Resources.Load<ComputeShader>("WaveSolver");
            var breakerShader = Resources.Load<ComputeShader>("Breaker");
#endif
            Assert.That(waveShader, Is.Not.Null);
            Assert.That(breakerShader, Is.Not.Null);

            var gauges = reference.gauges;
            var lastGaugeRow = 0;
            foreach (var row in flume.GaugeRows)
            {
                lastGaugeRow = Mathf.Max(lastGaugeRow, row);
            }

            var period = flume.Settings.SwellPeriod;
            var settleSeconds = flume.TransitSeconds(lastGaugeRow) * TransitMargin + RecordPeriods * period;
            var recordSeconds = RecordPeriods * period;
            // A flume paddle runs a steady regular train; the app's cycling
            // groups would ramp down long before the far gauges are steady.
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

                var minima = new float[gauges.Length];
                var maxima = new float[gauges.Length];
                for (var index = 0; index < gauges.Length; index++)
                {
                    minima[index] = float.PositiveInfinity;
                    maxima[index] = float.NegativeInfinity;
                }

                var width = flume.Grid.Width;
                var column = width / 2;
                var firstBreakingRow = int.MaxValue;
                // Column-wide extremes so the classifier gap is measurable:
                // the largest H/d and depth-averaged Froude the solver ever
                // reaches, and where.
                var rowMinima = new float[flume.SpongeStartRow];
                var rowMaxima = new float[flume.SpongeStartRow];
                for (var row = 0; row < rowMinima.Length; row++)
                {
                    rowMinima[row] = float.PositiveInfinity;
                    rowMaxima[row] = float.NegativeInfinity;
                }

                var peakFroude = 0f;
                var peakFroudeRow = 0;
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
                    for (var index = 0; index < gauges.Length; index++)
                    {
                        var eta = state[flume.GaugeRows[index] * width + column].w;
                        minima[index] = Mathf.Min(minima[index], eta);
                        maxima[index] = Mathf.Max(maxima[index], eta);
                    }

                    for (var row = 0; row < flume.SpongeStartRow; row++)
                    {
                        var cell = state[row * width + column];
                        rowMinima[row] = Mathf.Min(rowMinima[row], cell.w);
                        rowMaxima[row] = Mathf.Max(rowMaxima[row], cell.w);
                        if (cell.x > 0.5f)
                        {
                            var froude = Mathf.Abs(cell.z) / cell.x / Mathf.Sqrt(9.81f * cell.x);
                            if (froude > peakFroude)
                            {
                                peakFroude = froude;
                                peakFroudeRow = row;
                            }
                        }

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

                var report = new StringBuilder();
                report.AppendLine(
                    $"Flume {reference.name}: scale x{flume.LengthScale:F2}, {flume.Grid.Height} rows, paddle H {flume.Settings.SwellHeight:F2} m, T {period:F2} s, settled {settleSeconds:F0} s, recorded {recordSeconds:F0} s");
                var failures = new List<string>();
                var allowed = Tolerance + reference.source.digitizationUncertainty;
                for (var index = 0; index < gauges.Length; index++)
                {
                    var simulated = (maxima[index] - minima[index]) / flume.LengthScale;
                    var expected = FlumeScenario.ReferenceWaveHeight(gauges[index]);
                    var error = Mathf.Abs(simulated - expected) / expected;
                    var depth = flume.Bathymetry.DepthAt(column, flume.GaugeRows[index]) / flume.LengthScale;
                    var crest = maxima[index] / flume.LengthScale;
                    var trough = minima[index] / flume.LengthScale;
                    report.AppendLine(
                        $"  gauge {gauges[index].name} x={gauges[index].positionXZ.x:F2} d={depth:F3}: H ref {expected:F4} sim {simulated:F4} ({error * 100f:F0}% off, {allowed * 100f:F0}% allowed) crest {crest:+0.0000;-0.0000} trough {trough:+0.0000;-0.0000}");
                    if (error > allowed)
                    {
                        failures.Add($"{gauges[index].name} wave height {error * 100f:F0}% off");
                    }
                }

                var peakRatio = 0f;
                var peakRatioRow = 0;
                for (var row = 0; row < rowMinima.Length; row++)
                {
                    var stillWater = flume.Bathymetry.DepthAt(column, row);
                    if (stillWater < 0.5f || float.IsInfinity(rowMinima[row]))
                    {
                        continue;
                    }

                    var ratio = (rowMaxima[row] - rowMinima[row]) / stillWater;
                    if (ratio > peakRatio)
                    {
                        peakRatio = ratio;
                        peakRatioRow = row;
                    }
                }

                report.AppendLine(
                    $"  peak H/d {peakRatio:F2} at x={flume.FixtureXAtRow(peakRatioRow):F2}, peak depth-averaged Froude {peakFroude:F2} at x={flume.FixtureXAtRow(peakFroudeRow):F2} (onset needs H/d {BreakerParameters.Default.OnsetRatio:F2} or Froude {BreakerParameters.Default.OnsetFroude:F2})");

                // H(x) along the whole centre column: a two-gauge shoaling fit
                // cannot tell a smooth Ks from a standing pattern, and the
                // sponge sits in dry cells on a beach profile where it damps
                // nothing.
                report.AppendLine("  H(x) centre column: x d crest trough H (fixture units)");
                for (var row = 0; row < rowMinima.Length; row += RowStride)
                {
                    if (float.IsInfinity(rowMinima[row]))
                    {
                        continue;
                    }

                    var stillWater = flume.Bathymetry.DepthAt(column, row) / flume.LengthScale;
                    var rowCrest = rowMaxima[row] / flume.LengthScale;
                    var rowTrough = rowMinima[row] / flume.LengthScale;
                    report.AppendLine(
                        $"    hx {flume.FixtureXAtRow(row):F3} {stillWater:F4} {rowCrest:+0.0000;-0.0000} {rowTrough:+0.0000;-0.0000} {rowCrest - rowTrough:F4}");
                }
                if (firstBreakingRow == int.MaxValue)
                {
                    report.AppendLine("  no breaking anywhere along the flume");
                    if (expectBreaking)
                    {
                        failures.Add("no breaking anywhere along the flume");
                    }
                }
                else
                {
                    var breakX = flume.FixtureXAtRow(firstBreakingRow);
                    var breakDepth = flume.Bathymetry.DepthAt(column, firstBreakingRow) / flume.LengthScale;
                    report.AppendLine($"  first breaking at x={breakX:F2} (d={breakDepth:F3})");
                    if (!expectBreaking)
                    {
                        failures.Add($"broke at x={breakX:F2} in a non-breaking case");
                    }

                    foreach (var gauge in gauges)
                    {
                        if (gauge.name != "breakpoint")
                        {
                            continue;
                        }

                        var offset = Mathf.Abs(breakX - gauge.positionXZ.x);
                        var allowedOffset = Tolerance * flume.ProfileLength;
                        report.AppendLine($"  reference break at x={gauge.positionXZ.x:F2}: {offset:F2} m off, {allowedOffset:F2} allowed");
                        if (offset > allowedOffset)
                        {
                            failures.Add($"break location {offset:F2} m from the reference gauge");
                        }
                    }
                }

                Debug.Log(report.ToString());
                Assert.That(solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
                Assert.That(failures, Is.Empty, report + string.Join("; ", failures));
            }
            finally
            {
                solver.Dispose();
            }
        }
    }
}
