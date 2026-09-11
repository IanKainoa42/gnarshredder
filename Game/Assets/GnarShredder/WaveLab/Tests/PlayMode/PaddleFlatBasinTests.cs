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
    /// Not part of the regression suite ([Explicit]): measures what the paddle
    /// actually radiates, with no bathymetry in the way. Each flume fixture's
    /// Froude-scaled swell is driven into a flat 7 m basin and the crest,
    /// trough and crest-to-trough height are logged at every row from the
    /// paddle to the sponge.
    ///
    /// Three effects overlap in that H(x) and they are told apart by their
    /// length scales, so the basin is sized to hold at least one and a half of
    /// the longest of them and the log is a spatial spectrum, not a handful of
    /// stations:
    ///   * a wrong radiated amplitude — a flat offset, read off the window
    ///     mean (immune to where any one gauge sits);
    ///   * a free second harmonic beating against the bound one — a period of
    ///     2*pi/(k_2omega - 2k), 123-268 m for these four fixtures;
    ///   * a partial standing wave against the far sponge — half a
    ///     wavelength, 32-42 m.
    /// Doubling the sponge changes the third and leaves the other two alone,
    /// which is what the DoubleSponge variants are for.
    ///
    /// Crest and trough are kept apart because the flume diagnosis rests on
    /// the error living in the crest; on a flat bottom both sit on the same
    /// still-water datum, so the asymmetry is unambiguous here in a way it is
    /// not against a lab gauge referenced to its own mean.
    /// </summary>
    public sealed class PaddleFlatBasinTests
    {
        private const string WaveShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute";
        private const string BreakerShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute";
        private const float PublicDeltaTime = 1f / 60f;

        /// <summary>Flat water between the paddle row and the sponge. 560 m is
        /// 1.5 beat lengths of the longest fixture (Beji-Battjes breaking,
        /// 268 m) and eight and a half of the shortest half-wavelength.</summary>
        private const float FlatMetres = 560f;

        /// <summary>Rows ignored at each end of the analysis window: the
        /// paddle's evanescent field and the sponge's own taper. One
        /// wavelength each, rounded up for all four fixtures.</summary>
        private const float EdgeMetres = 85f;

        private const int RecordPeriods = 3;
        private const int SampleStride = 2;
        private const int RowStride = 8;

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator TingKirbyPaddleOnFlatBasin() => Run("ting-kirby-1994-spilling", FlumeScenario.SpongeRows);

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator HansenSvendsenPaddleOnFlatBasin() => Run("hansen-svendsen-1979-051041", FlumeScenario.SpongeRows);

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator BejiBattjesBreakingPaddleOnFlatBasin() => Run("beji-battjes-1993-breaking-bar", FlumeScenario.SpongeRows);

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator BejiBattjesNonBreakingPaddleOnFlatBasin() => Run("beji-battjes-1993-nonbreaking-bar", FlumeScenario.SpongeRows);

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator TingKirbyPaddleOnFlatBasinDoubleSponge() => Run("ting-kirby-1994-spilling", FlumeScenario.SpongeRows * 2);

        [UnityTest] [Explicit("paddle probe, run via -testFilter")] [Timeout(1800000)]
        public IEnumerator BejiBattjesBreakingPaddleOnFlatBasinDoubleSponge() => Run("beji-battjes-1993-breaking-bar", FlumeScenario.SpongeRows * 2);

        private static IEnumerator Run(string fixtureName, int spongeRows)
        {
            var path = Path.Combine(Application.dataPath, "GnarShredder/WaveLab/Tests/Fixtures", fixtureName + ".json");
            var reference = RegressionScenario.Load(new TextAsset(File.ReadAllText(path)));

#if UNITY_EDITOR
            var waveShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(WaveShaderPath);
            var breakerShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(BreakerShaderPath);
#else
            var waveShader = Resources.Load<ComputeShader>("WaveSolver");
            var breakerShader = Resources.Load<ComputeShader>("Breaker");
#endif
            Assert.That(waveShader, Is.Not.Null);
            Assert.That(breakerShader, Is.Not.Null);

            // The same Froude scaling FlumeScenario applies, onto a basin that
            // is flat all the way to the sponge instead of a digitized profile.
            var depth = FlumeScenario.TargetOffshoreDepth;
            var scale = depth / reference.stillWaterDepth;
            var cell = FlumeScenario.CellSize;
            var width = FlumeScenario.Width;
            var flatRows = Mathf.CeilToInt(FlatMetres / cell);
            var rows = flatRows + spongeRows;
            var height = (rows + 63) / 64 * 64;
            var grid = new WaveGridDescriptor(width, height, new Vector2((width - 1) * cell, (height - 1) * cell));
            var depths = new float[grid.CellCount];
            for (var index = 0; index < depths.Length; index++)
            {
                depths[index] = depth;
            }

            var settings = new WaveSimulationSettings(
                reference.incidentWaveHeight * scale,
                reference.incidentWavePeriod * Mathf.Sqrt(scale),
                0f,
                0f,
                WaveSimulationSettings.MaximumGroupInterval).Validated();
            Assert.That(settings.SwellHeight, Is.EqualTo(reference.incidentWaveHeight * scale).Within(1e-4f),
                "Validated() clamped the scaled swell height; the probe would measure the clamp, not the paddle");

            var maker = new WaveMaker(settings, depth, 7, continuous: true);
            var solver = new GpuNearshoreSolver(
                grid, new BathymetryField(grid, depths), settings, maker, waveShader, PublicDeltaTime, breakerShader,
                spongeCells: spongeRows);

            var period = settings.SwellPeriod;
            var waveNumber = DispersionRelation.SolveWaveNumber(period, depth);
            var wavelength = 2f * Mathf.PI / waveNumber;
            var groupSpeed = wavelength / period * (0.5f + waveNumber * depth / (float)System.Math.Sinh(2d * waveNumber * depth));
            // Three one-way transits at the group speed: the first fills the
            // basin, the next two let whatever the sponge sends back settle
            // into a steady pattern instead of a travelling front.
            var settleSeconds = 3f * (flatRows * cell) / groupSpeed + 6f * period;
            var recordSeconds = RecordPeriods * period;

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

                var minima = new float[flatRows];
                var maxima = new float[flatRows];
                for (var row = 0; row < flatRows; row++)
                {
                    minima[row] = float.PositiveInfinity;
                    maxima[row] = float.NegativeInfinity;
                }

                var column = width / 2;
                var breakingRow = -1;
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
                    for (var row = 0; row < flatRows; row++)
                    {
                        var eta = state[row * width + column].w;
                        minima[row] = Mathf.Min(minima[row], eta);
                        maxima[row] = Mathf.Max(maxima[row], eta);
                        if (breakingRow < 0)
                        {
                            var phase = phases[row * width + column].y;
                            if (phase >= (float)BreakerPhase.Active && phase <= (float)BreakerPhase.Bore)
                            {
                                breakingRow = row;
                            }
                        }
                    }

                    if (tick % 300 == 0)
                    {
                        yield return null;
                    }
                }

                var first = Mathf.CeilToInt(EdgeMetres / cell);
                var last = flatRows - first;
                Assert.That(last - first, Is.GreaterThan(64), "analysis window collapsed");

                double sumHeight = 0d;
                double sumCrest = 0d;
                double sumTrough = 0d;
                var minHeight = float.PositiveInfinity;
                var maxHeight = float.NegativeInfinity;
                var minHeightRow = first;
                var maxHeightRow = first;
                for (var row = first; row < last; row++)
                {
                    var h = maxima[row] - minima[row];
                    sumHeight += h;
                    sumCrest += maxima[row];
                    sumTrough += minima[row];
                    if (h < minHeight)
                    {
                        minHeight = h;
                        minHeightRow = row;
                    }

                    if (h > maxHeight)
                    {
                        maxHeight = h;
                        maxHeightRow = row;
                    }
                }

                var count = last - first;
                var meanHeight = (float)(sumHeight / count);
                var meanCrest = (float)(sumCrest / count);
                var meanTrough = (float)(sumTrough / count);

                var report = new StringBuilder();
                report.AppendLine(
                    $"PaddleFlat {reference.name}: scale x{scale:F2}, {height} rows ({flatRows * cell:F0} m flat + {spongeRows} sponge rows), " +
                    $"asked H {settings.SwellHeight:F3} m, T {period:F2} s, kd {waveNumber * depth:F3}, lambda {wavelength:F1} m, " +
                    $"settled {settleSeconds:F0} s, recorded {recordSeconds:F0} s");
                report.AppendLine(
                    $"PaddleFlat window x {first * cell:F0}-{last * cell:F0} m: mean H {meanHeight:F4} " +
                    $"({(meanHeight / settings.SwellHeight - 1f) * 100f:+0;-0}% of asked), " +
                    $"H range {minHeight:F4} at {minHeightRow * cell:F0} m to {maxHeight:F4} at {maxHeightRow * cell:F0} m " +
                    $"(swing {(maxHeight - minHeight) / meanHeight * 100f:F0}% of mean)");
                report.AppendLine(
                    $"PaddleFlat mean crest {meanCrest:+0.0000;-0.0000} mean trough {meanTrough:+0.0000;-0.0000} " +
                    $"crest fraction {meanCrest / (meanCrest - meanTrough):F3} (0.500 = symmetric), " +
                    $"crest vs asked half-height {(meanCrest / (0.5f * settings.SwellHeight) - 1f) * 100f:+0;-0}%, " +
                    $"trough {(-meanTrough / (0.5f * settings.SwellHeight) - 1f) * 100f:+0;-0}%");
                if (breakingRow >= 0)
                {
                    report.AppendLine($"PaddleFlat WARNING breaking on the flat basin at {breakingRow * cell:F0} m — dissipation contaminates H(x)");
                }

                // Spatial spectrum of H(x) with its window mean removed: the
                // periods that carry the swing, so a sponge standing wave
                // (half a wavelength) is not mistaken for the free/bound beat.
                report.AppendLine("PaddleFlat spectrum of H(x): period(m)  amplitude  %of mean H");
                var spanMetres = count * cell;
                var taken = new float[3];
                for (var trial = 0; trial < 3; trial++)
                {
                    var bestPeriod = 0f;
                    var bestAmplitude = 0f;
                    for (var lengthMetres = 8f; lengthMetres <= spanMetres; lengthMetres += 0.5f)
                    {
                        var real = 0d;
                        var imaginary = 0d;
                        for (var row = first; row < last; row++)
                        {
                            var deviation = maxima[row] - minima[row] - meanHeight;
                            var angle = 2d * Mathf.PI * (row - first) * cell / lengthMetres;
                            real += deviation * System.Math.Cos(angle);
                            imaginary += deviation * System.Math.Sin(angle);
                        }

                        var amplitude = (float)(2d * System.Math.Sqrt(real * real + imaginary * imaginary) / count);
                        var clash = false;
                        for (var i = 0; i < trial; i++)
                        {
                            if (Mathf.Abs(lengthMetres - taken[i]) < 0.25f * taken[i])
                            {
                                clash = true;
                            }
                        }

                        if (!clash && amplitude > bestAmplitude)
                        {
                            bestAmplitude = amplitude;
                            bestPeriod = lengthMetres;
                        }
                    }

                    taken[trial] = bestPeriod;
                    report.AppendLine(
                        $"PaddleFlat   {bestPeriod,8:F1} {bestAmplitude,10:F4} {bestAmplitude / meanHeight * 100f,10:F1}");
                }

                report.AppendLine("PaddleFlat x(m)  crest  trough  H  H/asked");
                for (var row = 0; row < flatRows; row += RowStride)
                {
                    var h = maxima[row] - minima[row];
                    report.AppendLine(
                        $"PaddleFlat {row * cell,7:F1} {maxima[row],8:F4} {minima[row],8:F4} {h,8:F4} {h / settings.SwellHeight,8:F3}");
                }

                Debug.Log(report.ToString());
            }
            finally
            {
                solver.Dispose();
            }
        }
    }
}
