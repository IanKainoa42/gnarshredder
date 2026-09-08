using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Diagnostic probe ([Explicit]): measures how long the shipped wave spends
    /// looking like a vertical wall before the classifier calls it Active — the
    /// "breaks a beat later" report. Follows the crest of the centre column and
    /// logs, per sample, the breaking ratio at that crest against its phase, so
    /// the dwell between "face is steep" and "lip is allowed to draw" is read
    /// off the trace rather than estimated. Asserts nothing beyond faults.
    /// </summary>
    public sealed class LipLatenessProbeTests
    {
        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(900000)]
        public IEnumerator MeasureCrestRatioAgainstPhase()
        {
            // The shipped boot configuration (WaveLabController): Reef preset,
            // 2.2 m at 6.5 s, no tide, 120x150 m. Mobile grid, so the trace
            // matches what Ian is looking at on the iPad.
            var grid = new WaveGridDescriptor(320, 400, new Vector2(120f, 150f));
            var settings = new WaveSimulationSettings(2.2f, 6.5f, 0f, 0f, 12f).Validated();
            var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, grid);
            var maker = new WaveMaker(settings, 7f, 1337);
            var waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");

            using (var solver = new GpuNearshoreSolver(
                grid, bathymetry, settings, maker, waveShader, 1f / 60f, breakerShader, BreakerParameters.Default))
            {
                var onsetParams = BreakerParameters.Default;
                var onsetRatio = onsetParams.OnsetRatio;
                var onsetSlope = onsetParams.OnsetSlope;
                var onsetFroude = onsetParams.OnsetFroude;
                const int sampleEvery = 3;      // 50 ms of sim per sample
                const int ticks = 2400;         // 40 s
                var log = new StringBuilder();
                var froudeHist = new int[20];
                // Slope reached by onset candidates — cells that already pass
                // ratio and Froude. Where this distribution sits names the
                // OnsetSlope threshold instead of guessing it. 0.025 buckets.
                var slopeHist = new int[60];
                log.AppendLine("t,steepZ,steepMinZ,breakZ,breakMinZ,steepN,breakN,passR,passS,passF,passAll,stuck,onlyR,onlyS,onlyF,maxFrAtSteep,meanFrAtSteep");

                for (var tick = 0; tick < ticks; tick++)
                {
                    Assert.That(solver.Step(), Is.True, solver.Fault.ToString());
                    if (tick % sampleEvery != 0)
                    {
                        continue;
                    }

                    var hydroRequest = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics, 0);
                    var breakerRequest = AsyncGPUReadback.Request(solver.Snapshot.BreakerState, 0);
                    var rollerRequest = AsyncGPUReadback.Request(solver.Snapshot.RollerEnergy, 0);
                    hydroRequest.WaitForCompletion();
                    breakerRequest.WaitForCompletion();
                    rollerRequest.WaitForCompletion();
                    var hydro = hydroRequest.GetData<Vector4>();
                    var breakers = breakerRequest.GetData<Vector4>();
                    var rollers = rollerRequest.GetData<float>();

                    // Domain sweep: where does the face go vertical, and
                    // where is breaking actually allowed to start? The gap
                    // between those two z bands is the "beat" in the report.
                    var steepZSum = 0.0; var steepN = 0; var steepMinZ = int.MaxValue;
                    var breakZSum = 0.0; var breakN = 0; var breakMinZ = int.MaxValue;
                    var maxFroudeAtSteep = 0f; var froudeSumAtSteep = 0.0; var froudeNAtSteep = 0;
                    var passR = 0; var passS = 0; var passF = 0; var passAll = 0;
                    // Advisor discriminator: cells where all three onset gates
                    // pass yet the classifier still reports no phase. A material
                    // count means the holdout is MinCellRun/OnsetTicks, not a
                    // threshold, and no threshold change will fix "sometimes".
                    var stuck = 0;
                    // Nearest-threshold naming: fails exactly one gate while the
                    // other two pass.
                    var onlyR = 0; var onlyS = 0; var onlyF = 0;
                    var cellSizeZ = grid.CellSize.y;
                    for (var z = 1; z < grid.Height - 1; z++)
                    {
                        for (var x = 1; x < grid.Width - 1; x++)
                        {
                            var i = z * grid.Width + x;
                            var c = hydro[i];
                            if (c.x <= 0.30f) { continue; }
                            var d = Mathf.Max(c.x, 1e-3f);
                            var ratio = 2f * Mathf.Max(c.w, 0f) / d;
                            if (ratio < 0.35f) { continue; }
                            var ph0 = Mathf.RoundToInt(breakers[i].y);
                            var vel = new Vector2(c.y, c.z) / d;
                            var fr = vel.magnitude / Mathf.Sqrt(9.81f * d);
                            // Mirror Breaker.compute BreakingMetrics: max of the
                            // one-sided eta differences over BOTH axes, each
                            // divided by its own cell size.
                            var sl = Mathf.Max(
                                Mathf.Max(
                                    Mathf.Abs(c.w - hydro[i - 1].w),
                                    Mathf.Abs(c.w - hydro[i + 1].w)) / grid.CellSize.x,
                                Mathf.Max(
                                    Mathf.Abs(c.w - hydro[(z - 1) * grid.Width + x].w),
                                    Mathf.Abs(c.w - hydro[(z + 1) * grid.Width + x].w)) / cellSizeZ);
                            var r = ratio >= onsetRatio; var sok = sl >= onsetSlope; var fok = fr >= onsetFroude;
                            if (r && fok)
                            {
                                slopeHist[Mathf.Clamp(Mathf.FloorToInt(sl / 0.025f), 0, 59)]++;
                            }
                            if (r) { passR++; }
                            if (sok) { passS++; }
                            if (fok) { passF++; }
                            if (r && sok && fok)
                            {
                                passAll++;
                                if (ph0 == 0) { stuck++; }
                            }
                            if (!r && sok && fok) { onlyR++; }
                            if (r && !sok && fok) { onlyS++; }
                            if (r && sok && !fok) { onlyF++; }
                            if (r && sok && ph0 == 0)
                            {
                                var bucket = Mathf.Clamp(Mathf.FloorToInt(fr / 0.05f), 0, 19);
                                froudeHist[bucket]++;
                            }
                            if (r && sok)
                            {
                                steepZSum += z; steepN++;
                                if (z < steepMinZ) { steepMinZ = z; }
                                maxFroudeAtSteep = Mathf.Max(maxFroudeAtSteep, fr);
                                froudeSumAtSteep += fr; froudeNAtSteep++;
                            }
                            var ph = ph0;
                            if (ph >= (int)BreakerPhase.Onset && ph <= (int)BreakerPhase.Collapsing)
                            {
                                breakZSum += z; breakN++;
                                if (z < breakMinZ) { breakMinZ = z; }
                            }
                        }
                    }

                    log.AppendLine(
                        $"{tick / 60f:0.000},{(steepN > 0 ? steepZSum / steepN * cellSizeZ : -1):0.00}," +
                        $"{(steepMinZ == int.MaxValue ? -1 : steepMinZ * cellSizeZ):0.00}," +
                        $"{(breakN > 0 ? breakZSum / breakN * cellSizeZ : -1):0.00}," +
                        $"{(breakMinZ == int.MaxValue ? -1 : breakMinZ * cellSizeZ):0.00}," +
                        $"{steepN},{breakN},{passR},{passS},{passF},{passAll},{stuck},{onlyR},{onlyS},{onlyF}," +
                        $"{maxFroudeAtSteep:0.000},{(froudeNAtSteep > 0 ? froudeSumAtSteep / froudeNAtSteep : 0):0.000}");
                }

                var hist = new StringBuilder();
                hist.AppendLine("froudeLow,count  // steep unbroken cells (ratio>=.70 & slope>=.35, depth>0.3m)");
                for (var b = 0; b < froudeHist.Length; b++)
                {
                    hist.AppendLine($"{b * 0.05f:0.00},{froudeHist[b]}");
                }
                System.IO.File.WriteAllText("TestResults/lip-froude-hist.csv", hist.ToString());

                var slopes = new StringBuilder();
                slopes.AppendLine("slopeLow,count  // onset candidates (ratio & Froude already pass)");
                for (var b = 0; b < slopeHist.Length; b++)
                {
                    slopes.AppendLine($"{b * 0.025f:0.000},{slopeHist[b]}");
                }
                System.IO.File.WriteAllText("TestResults/lip-slope-hist.csv", slopes.ToString());
                System.IO.File.WriteAllText("TestResults/lip-lateness.csv", log.ToString());
                Debug.Log($"LipLatenessProbe wrote TestResults/lip-lateness.csv");
            }

            yield return null;
        }
    }
}
