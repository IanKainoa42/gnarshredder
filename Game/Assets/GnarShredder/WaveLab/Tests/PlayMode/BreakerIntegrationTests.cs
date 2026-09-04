using System;
using System.Collections;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BreakerIntegrationTests
    {
        private const string WaveShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute";
        private const string BreakerShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute";

        [Test]
        public void OneNeighborDilationClosesSingleCellFrontGaps()
        {
            const int width = 9;
            const int height = 3;
            var candidates = new bool[width * height];
            candidates[1 * width + 2] = true;
            candidates[1 * width + 4] = true;
            candidates[1 * width + 6] = true;

            var connected = BreakerSystem.DilateOnsetCandidates(candidates, width, height);

            for (var x = 2; x <= 6; x++)
            {
                Assert.That(connected[1 * width + x], Is.True);
            }
        }

        [Test]
        public void LoneCandidateDoesNotGrowARing()
        {
            const int width = 9;
            const int height = 3;
            var candidates = new bool[width * height];
            candidates[1 * width + 4] = true;

            var connected = BreakerSystem.DilateOnsetCandidates(candidates, width, height);

            for (var index = 0; index < connected.Length; index++)
            {
                Assert.That(connected[index], Is.EqualTo(candidates[index]),
                    $"cell {index % width},{index / width}: dilation must fill gaps between candidates, not grow every candidate outward");
            }
        }

        [Test]
        public void RollerEnergyNeverIncreasesWithoutBreakingInput()
        {
            var previous = 1f;
            for (var step = 1; step <= 120; step++)
            {
                var current = BreakerSystem.DecayRollerEnergy(1f, step / 60f);
                Assert.That(current, Is.LessThanOrEqualTo(previous));
                previous = current;
            }
        }

        [UnityTest]
        public IEnumerator BeachBreakProducesConnectedGpuFrontAndRollerEnergy()
        {
            const int width = 32;
            const int height = 96;
            var grid = new WaveGridDescriptor(width, height, new Vector2(width - 1f, height - 1f));
            // 6 s swell, not 3 s: at 7 m a 3 s wave is deep water (kd = 3.1), so
            // the group crawls in at 2.4 m/s and never reaches the bar inside the
            // run. The old paddle hid that by prescribing the surface (coth)
            // velocity against the elevation, which radiated ~2x the requested
            // amplitude — a 3 m, 3 s wave that broke on the spot.
            var settings = new WaveSimulationSettings(1.5f, 6f, 0f, 0f, 30f).Validated();
            var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
            var maker = new WaveMaker(settings, 7f, 443);
#if UNITY_EDITOR
            var waveShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(WaveShaderPath);
            var breakerShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(BreakerShaderPath);
#else
            ComputeShader waveShader = null;
            ComputeShader breakerShader = null;
#endif
            Assert.That(waveShader, Is.Not.Null, $"Missing compute shader at {WaveShaderPath}");
            Assert.That(breakerShader, Is.Not.Null, $"Missing compute shader at {BreakerShaderPath}");

            using (var solver = new GpuNearshoreSolver(
                       grid,
                       bathymetry,
                       settings,
                       maker,
                       waveShader,
                       1f / 60f,
                       breakerShader,
                       new BreakerParameters(
                           onsetRatio: 0.25f,
                           onsetSlope: 0.03f,
                           onsetFroude: 0.1f,
                           onsetTicks: 2,
                           exitRatio: 0.15f,
                           exitRollerEnergy: 0.02f,
                           exitTicks: 12,
                           activeDuration: 0.25f,
                           collapsingDuration: 0.35f,
                           rollerHalfLife: 1.5f)))
            {
                Assert.That(solver.HasBreakerSystem, Is.True);
                // Breaking is intermittent (wave groups ramp up and down), so
                // sample the lifecycle every second instead of trusting one
                // instant — the old single-snapshot check only stayed nonzero
                // while the contagious-front bug kept the whole pool "breaking".
                var activeCells = 0;
                var sampledCells = 0L;
                var maximumRoller = 0f;
                // 25 s: the group front (c_g ~ 5.5 m/s) needs ~17 s to cross the
                // 95 m basin and shoal onto the bar.
                for (var tick = 0; tick < 1500; tick++)
                {
                    Assert.That(solver.Step(), Is.True, solver.Fault.ToString());
                    if (tick % 60 != 59)
                    {
                        continue;
                    }

                    var sampleRequest = AsyncGPUReadback.Request(solver.Snapshot.BreakerState);
                    var sampleRollerRequest = AsyncGPUReadback.Request(solver.Snapshot.RollerEnergy);
                    sampleRequest.WaitForCompletion();
                    sampleRollerRequest.WaitForCompletion();
                    Assert.That(sampleRequest.hasError, Is.False);
                    Assert.That(sampleRollerRequest.hasError, Is.False);
                    var sampleData = sampleRequest.GetData<Vector4>();
                    var sampleRoller = sampleRollerRequest.GetData<float>();
                    sampledCells += sampleData.Length;
                    for (var index = 0; index < sampleData.Length; index++)
                    {
                        if (sampleData[index].y >= (float)BreakerPhase.Onset &&
                            sampleData[index].y <= (float)BreakerPhase.Bore)
                        {
                            activeCells++;
                        }

                        maximumRoller = Mathf.Max(maximumRoller, sampleRoller[index]);
                    }
                }

                yield return null;

                var hydroRequest = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => hydroRequest.done);
                Assert.That(hydroRequest.hasError, Is.False);
                var hydroData = hydroRequest.GetData<Vector4>();
                var maximumRatio = 0f;
                var maximumFroude = 0f;
                for (var index = 0; index < hydroData.Length; index++)
                {
                    var depth = Mathf.Max(hydroData[index].x, GpuNearshoreSolver.DryDepth);
                    maximumRatio = Mathf.Max(maximumRatio, 2f * Mathf.Max(hydroData[index].w, 0f) / depth);
                    maximumFroude = Mathf.Max(maximumFroude,
                        new Vector2(hydroData[index].y, hydroData[index].z).magnitude /
                        (depth * Mathf.Sqrt(DispersionRelation.Gravity * depth)));
                }

                Assert.That(activeCells, Is.GreaterThan(0),
                    $"No breaker phase was published by the GPU lifecycle. max ratio={maximumRatio:F3}, Froude={maximumFroude:F3}");
                // The contagious-front bug lit up >90% of the pool; a real front is a
                // thin band. The less-dissipative second-order flux keeps the
                // physical front alive longer, so allow 15%; this still has a
                // large margin from the original >90% contagious failure.
                Assert.That(activeCells, Is.LessThan(sampledCells * 15 / 100),
                    $"Breaking must stay a thin front; {activeCells} of {sampledCells} sampled cell-states were in a breaker phase, so the front is spreading contagiously instead of tracking the wave face.");
                Assert.That(maximumRoller, Is.GreaterThan(0f), "No roller energy was generated by breaking.");
                Assert.That(solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
            }
        }
    }
}
