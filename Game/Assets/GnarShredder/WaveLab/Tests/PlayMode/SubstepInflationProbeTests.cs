using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Diagnostic probe ([Explicit]): why did Left Point at a 5 m swell with a
    /// long period and group interval run 79 ms per tick on device after ten
    /// minutes?
    ///
    /// Two candidates, one run each separates them:
    /// - CFL substep inflation. The point presets are not scaled with the swell,
    ///   so 5 m drives H/d ~0.7 into the 7 m basin, and FaultReduce takes a
    ///   global max of |u| + sqrt(gh) over every cell wetter than DryDepth. One
    ///   thin, fast swash cell sets the substep count for the whole grid.
    /// - Mass accumulation. A tick's substep count is recomputed each tick, so
    ///   only a slowly growing state explains "after ten minutes"; summed h is
    ///   logged alongside.
    ///
    /// Substep count is device independent at a given grid, so the Mac answers
    /// for the iPad. Wall time per tick is logged but is Mac time. Asserts
    /// nothing; a fault ends the run and is reported.
    /// </summary>
    public sealed class SubstepInflationProbeTests
    {
        private const int SampleEvery = 60;    // one field readback per sim second
        private const int ReportEvery = 600;   // one console line per 10 s

        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(3600000)]
        public IEnumerator Baseline_LeftPoint_2m2() =>
            Run("baseline", BathymetryPresetKind.LeftPoint, 2.2f, 6.5f, 12f, 60);

        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(3600000)]
        public IEnumerator LeftPoint_5m_Default_Period() =>
            Run("5m-6.5s-12s", BathymetryPresetKind.LeftPoint, 5f, 6.5f, 12f, 120);

        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(3600000)]
        public IEnumerator LeftPoint_5m_Mid_Period() =>
            Run("5m-12s-30s", BathymetryPresetKind.LeftPoint, 5f, 12f, 30f, 300);

        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(3600000)]
        public IEnumerator LeftPoint_5m_Long_Period() =>
            Run("5m-20s-60s", BathymetryPresetKind.LeftPoint, 5f, 20f, 60f, 600);

        private static IEnumerator Run(
            string label,
            BathymetryPresetKind preset,
            float height,
            float period,
            float interval,
            int seconds)
        {
            // Shipping mobile grid, wired exactly as WaveLabController does it.
            var grid = new WaveGridDescriptor(320, 400, new Vector2(120f, 150f));
            var settings = new WaveSimulationSettings(height, period, 0f, 0f, interval).Validated();
            var field = BathymetryGenerator.Generate(preset, grid);
            var offshoreDepth = BathymetryGenerator.OffshoreDepth;
            var sideSpongeCells = Mathf.Clamp(
                Mathf.RoundToInt(WaveLabController.SideAbsorberMetres / grid.CellSize.x), 0, (grid.Width - 1) / 2);
            var sideRows = GpuNearshoreSolver.SideShoalingRows(
                field, Mathf.Max(BathymetryGenerator.MinimumDepth, offshoreDepth));

            var waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");

            var dt = 1f / 60f;
            var ticks = seconds * 60;
            var cellArea = grid.CellSize.x * grid.CellSize.y;
            // Speed one substep buys: RequiredSubsteps inverted.
            var speedPerSubstep = GpuNearshoreSolver.CourantNumber /
                                  (dt * (1f / grid.CellSize.x + 1f / grid.CellSize.y));

            var histogram = new int[GpuNearshoreSolver.MaximumSubsteps + 2];
            var windowSubsteps = 0;
            var windowMaxSubsteps = 0;
            var windowMs = 0.0;
            var totalMs = 0.0;
            var initialVolume = double.NaN;
            var stopwatch = new Stopwatch();

            var csv = new StringBuilder();
            csv.AppendLine("t_s,substeps_mean,substeps_max,ms_per_tick,volume_m3,volume_delta_pct," +
                           "max_speed,h_at_max,u_at_max,still_at_max,x_m,z_m,implied_substeps," +
                           "thin_fast_cells,wet_cells,max_eta");
            var report = new StringBuilder();
            report.AppendLine($"[substeps] {label} {preset} H={height} T={period} G={interval} {seconds}s " +
                              $"grid {grid.Width}x{grid.Height} cell {grid.CellSize.x:F3} m, " +
                              $"{speedPerSubstep:F2} m/s per substep");
            report.AppendLine("    t(s)  sub(mean/max)  ms/tick  dVol%   maxSpd  h@max   |u|@max still@max  x,z(m)");

            string fault = null;
            using (var solver = new GpuNearshoreSolver(
                       grid, field, settings, new WaveMaker(settings, offshoreDepth, 1337), waveShader, dt,
                       breakerShader, BreakerParameters.Default,
                       sideSpongeCells: sideSpongeCells, sideSpongeStartRows: sideRows))
            {
                for (var tick = 0; tick < ticks; tick++)
                {
                    stopwatch.Restart();
                    var ok = solver.Step();
                    stopwatch.Stop();
                    if (!ok)
                    {
                        fault = $"fault at tick {tick} ({tick / 60f:F1} s): {solver.Fault}";
                        break;
                    }

                    var substeps = solver.LastSubstepCount;
                    histogram[Mathf.Clamp(substeps, 0, histogram.Length - 1)]++;
                    windowSubsteps += substeps;
                    windowMaxSubsteps = Mathf.Max(windowMaxSubsteps, substeps);
                    windowMs += stopwatch.Elapsed.TotalMilliseconds;
                    totalMs += stopwatch.Elapsed.TotalMilliseconds;

                    if (tick % SampleEvery != SampleEvery - 1) { continue; }

                    var request = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics, 0);
                    request.WaitForCompletion();
                    var state = request.GetData<Vector4>();

                    var volume = 0.0;
                    var maxSpeed = 0f;
                    var maxIndex = -1;
                    var thinFast = 0;
                    var wet = 0;
                    var maxEta = 0f;
                    for (var i = 0; i < state.Length; i++)
                    {
                        var h = state[i].x;
                        volume += h;
                        maxEta = Mathf.Max(maxEta, Mathf.Abs(state[i].w));
                        if (h <= GpuNearshoreSolver.DryDepth) { continue; }
                        wet++;
                        var u = Mathf.Sqrt(state[i].y * state[i].y + state[i].z * state[i].z) / h;
                        var speed = u + Mathf.Sqrt(9.81f * h);
                        if (h < 0.05f && u > speedPerSubstep) { thinFast++; }
                        if (speed <= maxSpeed) { continue; }
                        maxSpeed = speed;
                        maxIndex = i;
                    }

                    volume *= cellArea;
                    if (double.IsNaN(initialVolume)) { initialVolume = volume; }

                    var t = (tick + 1) / 60f;
                    var meanSubsteps = windowSubsteps / (float)SampleEvery;
                    var msPerTick = windowMs / SampleEvery;
                    var volumeDelta = (volume - initialVolume) / initialVolume * 100.0;
                    var mx = maxIndex % grid.Width;
                    var mz = maxIndex / grid.Width;
                    var hAt = maxIndex >= 0 ? state[maxIndex].x : 0f;
                    var uAt = maxIndex >= 0
                        ? Mathf.Sqrt(state[maxIndex].y * state[maxIndex].y + state[maxIndex].z * state[maxIndex].z) / hAt
                        : 0f;
                    var stillAt = maxIndex >= 0 ? field.DepthAt(mx, mz) : 0f;
                    var implied = Mathf.Max(1, Mathf.CeilToInt(maxSpeed / speedPerSubstep));

                    csv.AppendLine($"{t:F1},{meanSubsteps:F2},{windowMaxSubsteps},{msPerTick:F2},{volume:F1}," +
                                   $"{volumeDelta:F3},{maxSpeed:F2},{hAt:F4},{uAt:F2},{stillAt:F3}," +
                                   $"{mx * grid.CellSize.x:F1},{mz * grid.CellSize.y:F1},{implied}," +
                                   $"{thinFast},{wet},{maxEta:F2}");

                    if (tick % ReportEvery == ReportEvery - 1)
                    {
                        report.AppendLine($"    {t,5:F0}  {meanSubsteps,5:F2}/{windowMaxSubsteps,-3}   " +
                                          $"{msPerTick,6:F2}  {volumeDelta,6:F2}  {maxSpeed,6:F2}  {hAt,6:F3}  " +
                                          $"{uAt,6:F2}  {stillAt,7:F3}  {mx * grid.CellSize.x:F0},{mz * grid.CellSize.y:F0}");
                    }

                    windowSubsteps = 0;
                    windowMaxSubsteps = 0;
                    windowMs = 0.0;
                }
            }

            report.Append("  substep histogram:");
            for (var n = 1; n < histogram.Length; n++)
            {
                if (histogram[n] > 0) { report.Append($" {n}:{histogram[n]}"); }
            }

            report.AppendLine();
            report.AppendLine($"  mean wall {totalMs / Mathf.Max(1, ticks):F2} ms/tick (Mac)");
            if (fault != null) { report.AppendLine($"  {fault}"); }
            Debug.Log(report.ToString());

            var outDirectory = System.Environment.GetEnvironmentVariable("WAVELAB_PROBE_OUT");
            if (!string.IsNullOrEmpty(outDirectory))
            {
                Directory.CreateDirectory(outDirectory);
                File.WriteAllText(Path.Combine(outDirectory, $"substeps_{label}.csv"), csv.ToString());
            }

            yield return null;
        }
    }
}
