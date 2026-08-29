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
            var settings = new WaveSimulationSettings(1.5f, 3f, 0f, 0f, 10f).Validated();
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
                for (var tick = 0; tick < 600; tick++)
                {
                    Assert.That(solver.Step(), Is.True, solver.Fault.ToString());
                }

                yield return null;
                var breakerRequest = AsyncGPUReadback.Request(solver.Snapshot.BreakerState);
                yield return new WaitUntil(() => breakerRequest.done);
                Assert.That(breakerRequest.hasError, Is.False);
                var breakerData = breakerRequest.GetData<Vector4>();
                var activeCells = 0;
                for (var index = 0; index < breakerData.Length; index++)
                {
                    if (breakerData[index].y >= (float)BreakerPhase.Onset &&
                        breakerData[index].y <= (float)BreakerPhase.Bore)
                    {
                        activeCells++;
                    }
                }

                var rollerRequest = AsyncGPUReadback.Request(solver.Snapshot.RollerEnergy);
                yield return new WaitUntil(() => rollerRequest.done);
                Assert.That(rollerRequest.hasError, Is.False);
                var rollerData = rollerRequest.GetData<float>();
                var maximumRoller = 0f;
                for (var index = 0; index < rollerData.Length; index++)
                {
                    maximumRoller = Mathf.Max(maximumRoller, rollerData[index]);
                }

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
                Assert.That(maximumRoller, Is.GreaterThan(0f), "No roller energy was generated by breaking.");
                Assert.That(solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
            }
        }
    }
}
