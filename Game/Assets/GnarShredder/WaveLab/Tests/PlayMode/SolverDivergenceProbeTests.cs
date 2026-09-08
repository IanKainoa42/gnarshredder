using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Diagnostic probe ([Explicit]): does a one-float difference between two
    /// devices stay cosmetic, or does it move where the wave breaks?
    ///
    /// Multiplayer design question. The cheap design runs the same deterministic
    /// sim on every device and networks only rider (x, z, yaw, pose), deriving
    /// height from each client's own water. That holds only if two solvers that
    /// differ by a GPU rounding difference keep breaking in the same place.
    /// Tick cadence cannot cause this - Step() derives time from Tick, so the
    /// field at tick N is a pure function of tick on a given GPU - so the proxy
    /// for a cross-chip difference is a single perturbed bathymetry cell.
    ///
    /// Reports breaker centroid separation in metres (the physical metric),
    /// breaking-cell count delta, max |eta| difference, and every tick where
    /// the adaptive substep count differs between the two runs. That last one
    /// is decisive on its own: RequiredSubsteps() is a ceil() on a GPU-reduced
    /// float, so a boundary flip changes dt for a whole tick, not by ULPs.
    /// Asserts nothing beyond solver faults.
    /// </summary>
    public sealed class SolverDivergenceProbeTests
    {
        private const int Ticks = 3600;          // 60 s at 1/60
        private const int SampleEvery = 30;      // field readback cadence
        private const int LogEvery = 300;        // console cadence

        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(1800000)]
        public IEnumerator MeasurePerturbationGrowth()
        {
            // Shipping mobile config: the grid multiplayer would actually run.
            var grid = new WaveGridDescriptor(320, 400, new Vector2(120f, 150f));
            var settings = new WaveSimulationSettings(2.2f, 6.5f, 0f, 0f, 12f).Validated();
            var baseField = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, grid);

            // Perturb mid-shoaling, not in the sponge or the deep flat: the
            // centre-column cell whose still depth is nearest 3 m.
            var depths = baseField.CopyDepths();
            var centreX = grid.Width / 2;
            var perturbIndex = -1;
            var bestError = float.MaxValue;
            for (var z = 0; z < grid.Height; z++)
            {
                var error = Mathf.Abs(depths[z * grid.Width + centreX] - 3f);
                if (error >= bestError) { continue; }
                bestError = error;
                perturbIndex = z * grid.Width + centreX;
            }

            Debug.Log($"[divergence] perturbing cell x={centreX} z={perturbIndex / grid.Width} " +
                      $"depth={depths[perturbIndex]:F4} m, grid {grid.Width}x{grid.Height} " +
                      $"cell {grid.CellSize.x:F3}x{grid.CellSize.y:F3} m");

            foreach (var epsilon in new[] { 1e-6f, 1e-4f })
            {
                var perturbed = baseField.CopyDepths();
                perturbed[perturbIndex] += epsilon;
                yield return RunPair(grid, settings, baseField, new BathymetryField(grid, perturbed), epsilon);
            }
        }

        private static IEnumerator RunPair(
            WaveGridDescriptor grid,
            WaveSimulationSettings settings,
            BathymetryField fieldA,
            BathymetryField fieldB,
            float epsilon)
        {
            var waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");

            // Side absorbers exactly as WaveLabController wires them.
            var sideSpongeCells = Mathf.Clamp(
                Mathf.RoundToInt(7.5f / grid.CellSize.x), 0, (grid.Width - 1) / 2);
            var sideRowsA = GpuNearshoreSolver.SideShoalingRows(
                fieldA, Mathf.Max(BathymetryGenerator.MinimumDepth, BathymetryGenerator.OffshoreDepth));
            var sideRowsB = GpuNearshoreSolver.SideShoalingRows(
                fieldB, Mathf.Max(BathymetryGenerator.MinimumDepth, BathymetryGenerator.OffshoreDepth));

            GpuNearshoreSolver Build(BathymetryField field, Vector2Int sideRows)
            {
                return new GpuNearshoreSolver(
                    grid,
                    field,
                    settings,
                    new WaveMaker(settings, 7f, 1337),
                    waveShader,
                    1f / 60f,
                    breakerShader,
                    BreakerParameters.Default,
                    GpuNearshoreSolver.DefaultSpongeCells,
                    sideSpongeCells,
                    sideRows);
            }

            var substepMismatches = 0;
            var firstMismatchTick = -1;
            var substepTransitionsA = 0;
            var lastSubstepA = -1;
            var minSubstepA = int.MaxValue;
            var maxSubstepA = 0;
            var report = new StringBuilder();
            report.AppendLine($"[divergence] eps={epsilon:E0} m  tick  t(s)  maxEta(m)  " +
                              "breakA  breakB  dCount  centroidSep(m)");

            using (var solverA = Build(fieldA, sideRowsA))
            using (var solverB = Build(fieldB, sideRowsB))
            {
                for (var tick = 0; tick < Ticks; tick++)
                {
                    Assert.That(solverA.Step(), Is.True, $"A faulted: {solverA.Fault}");
                    Assert.That(solverB.Step(), Is.True, $"B faulted: {solverB.Fault}");

                    // Per tick, not per sample: one flip is the whole answer.
                    if (solverA.LastSubstepCount != solverB.LastSubstepCount)
                    {
                        substepMismatches++;
                        if (firstMismatchTick < 0)
                        {
                            firstMismatchTick = tick;
                            Debug.LogWarning($"[divergence] eps={epsilon:E0} substep split at tick {tick}: " +
                                             $"A={solverA.LastSubstepCount} B={solverB.LastSubstepCount}");
                        }
                    }

                    if (lastSubstepA >= 0 && solverA.LastSubstepCount != lastSubstepA) { substepTransitionsA++; }
                    lastSubstepA = solverA.LastSubstepCount;
                    minSubstepA = Mathf.Min(minSubstepA, lastSubstepA);
                    maxSubstepA = Mathf.Max(maxSubstepA, lastSubstepA);

                    if (tick % SampleEvery != SampleEvery - 1) { continue; }

                    var hydroA = AsyncGPUReadback.Request(solverA.Snapshot.Hydrodynamics, 0);
                    var hydroB = AsyncGPUReadback.Request(solverB.Snapshot.Hydrodynamics, 0);
                    var breakA = AsyncGPUReadback.Request(solverA.Snapshot.BreakerState, 0);
                    var breakB = AsyncGPUReadback.Request(solverB.Snapshot.BreakerState, 0);
                    hydroA.WaitForCompletion();
                    hydroB.WaitForCompletion();
                    breakA.WaitForCompletion();
                    breakB.WaitForCompletion();

                    var etaA = hydroA.GetData<Vector4>();
                    var etaB = hydroB.GetData<Vector4>();
                    var maxEta = 0f;
                    for (var i = 0; i < etaA.Length; i++)
                    {
                        maxEta = Mathf.Max(maxEta, Mathf.Abs(etaA[i].w - etaB[i].w));
                    }

                    var stateA = breakA.GetData<Vector4>();
                    var stateB = breakB.GetData<Vector4>();
                    var centroidA = BreakingCentroid(stateA, grid, out var countA);
                    var centroidB = BreakingCentroid(stateB, grid, out var countB);
                    var separation = countA > 0 && countB > 0
                        ? Vector2.Distance(centroidA, centroidB)
                        : float.NaN;

                    if (tick % LogEvery == LogEvery - 1)
                    {
                        report.AppendLine($"    {tick + 1,5}  {(tick + 1) / 60f,5:F1}  {maxEta,9:E2}  " +
                                          $"{countA,6}  {countB,6}  {countA - countB,6}  {separation,8:F3}");
                    }
                }
            }

            report.AppendLine($"  substep count A: min {minSubstepA} max {maxSubstepA}, " +
                              $"{substepTransitionsA} transitions in {Ticks} ticks");
            report.AppendLine($"  substep A/B mismatches: {substepMismatches}" +
                              (firstMismatchTick >= 0 ? $" (first at tick {firstMismatchTick})" : ""));
            Debug.Log(report.ToString());
            yield return null;
        }

        private static Vector2 BreakingCentroid(
            Unity.Collections.NativeArray<Vector4> state, WaveGridDescriptor grid, out int count)
        {
            var sum = Vector2.zero;
            count = 0;
            for (var i = 0; i < state.Length; i++)
            {
                var phase = Mathf.RoundToInt(state[i].y);
                if (phase < (int)BreakerPhase.Onset || phase > (int)BreakerPhase.Bore) { continue; }
                count++;
                sum += new Vector2(
                    (i % grid.Width) * grid.CellSize.x,
                    (i / grid.Width) * grid.CellSize.y);
            }

            return count > 0 ? sum / count : Vector2.zero;
        }
    }
}
