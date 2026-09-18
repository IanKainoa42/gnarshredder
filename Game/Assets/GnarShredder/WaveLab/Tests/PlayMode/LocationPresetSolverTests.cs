using System.Collections;
using NUnit.Framework;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class LocationPresetSolverTests
    {
        [UnityTest]
        public IEnumerator SelectionResetAndSwitchingPreserveExpectedSettings()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            foreach (var kind in new[] { BathymetryPresetKind.Mavericks, BathymetryPresetKind.Nazare })
            {
                root.SetPreset(kind);
                BathymetryGenerator.TryLocationConditions(kind, out var expected);
                Assert.That(root.SwellHeight, Is.EqualTo(expected.SwellHeight));
                Assert.That(root.SwellPeriod, Is.EqualTo(expected.SwellPeriod));
                Assert.That(root.DirectionDegrees, Is.EqualTo(expected.DirectionDegrees));
                Assert.That(root.Tide, Is.EqualTo(expected.Tide));
                Assert.That(root.GroupInterval, Is.EqualTo(expected.GroupInterval));
                root.SetSwellHeight(2f);
                root.SetTide(-0.5f);
                root.ResetSimulation();
                Assert.That(root.SwellHeight, Is.EqualTo(2f));
                Assert.That(root.Tide, Is.EqualTo(-0.5f));
                Assert.That(root.Solver.Tick, Is.Zero);
                root.SetDirection(25f);
                root.PaddleOut();
                Assert.That(root.Surfer, Is.Not.Null);
                Assert.That(Quaternion.Angle(root.Surfer.transform.rotation, Quaternion.Euler(0f, 25f, 0f)), Is.LessThan(0.01f));
                for (var frame = 0; frame < 30; frame++) { yield return null; }
                Assert.That(root.Query.TrySample(new Vector2(0f, -70f), out var sample), Is.True);
                Assert.That(sample.Depth, Is.EqualTo(BathymetryGenerator.OffshoreDepthFor(kind) - 0.5f).Within(0.15f));
            }
            root.SetPreset(BathymetryPresetKind.Reef);
            Assert.That(root.Preset, Is.EqualTo(BathymetryPresetKind.Reef));
        }

        [UnityTest]
        public IEnumerator ReselectingLocationRestoresEveryCondition()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            foreach (var kind in new[] { BathymetryPresetKind.Mavericks, BathymetryPresetKind.Nazare })
            {
                root.SetPreset(kind);
                BathymetryGenerator.TryLocationConditions(kind, out var expected);
                root.SetSwellHeight(5f);
                root.SetSwellPeriod(10f);
                root.SetDirection(-30f);
                root.SetTide(1.5f);
                root.SetGroupInterval(20f);
                root.SetPreset(kind);
                Assert.That(root.SwellHeight, Is.EqualTo(expected.SwellHeight));
                Assert.That(root.SwellPeriod, Is.EqualTo(expected.SwellPeriod));
                Assert.That(root.DirectionDegrees, Is.EqualTo(expected.DirectionDegrees));
                Assert.That(root.Tide, Is.EqualTo(expected.Tide));
                Assert.That(root.GroupInterval, Is.EqualTo(expected.GroupInterval));
                Assert.That(root.Solver.Settings.SwellHeight, Is.EqualTo(root.SwellHeight));
                Assert.That(root.Solver.Settings.SwellPeriod, Is.EqualTo(root.SwellPeriod));
                Assert.That(root.Solver.Settings.DirectionDegrees, Is.EqualTo(root.DirectionDegrees));
                Assert.That(root.Solver.Settings.Tide, Is.EqualTo(root.Tide));
                Assert.That(root.Solver.Settings.GroupInterval, Is.EqualTo(root.GroupInterval));
                Assert.That(root.Solver.Tick, Is.Zero);
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator MavericksRepeatedGroups() => Run(BathymetryPresetKind.Mavericks);

        [UnityTest, Timeout(300000)]
        public IEnumerator NazareRepeatedGroups() => Run(BathymetryPresetKind.Nazare);

        private static IEnumerator Run(BathymetryPresetKind kind)
        {
            var grid = new WaveGridDescriptor(64, 96, new Vector2(120f, 150f));
            BathymetryGenerator.TryLocationConditions(kind, out var settings);
            var depths = BathymetryGenerator.Generate(kind, grid).CopyDepths();
            for (var i = 0; i < depths.Length; i++)
                depths[i] = Mathf.Max(BathymetryGenerator.MinimumDepth, depths[i] + settings.Tide);
            var field = new BathymetryField(grid, depths);
            var offshore = BathymetryGenerator.OffshoreDepthFor(kind) + settings.Tide;
#if UNITY_EDITOR
            var waveShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
#else
            ComputeShader waveShader = null, breakerShader = null;
#endif
            Assert.That(waveShader, Is.Not.Null);
            Assert.That(breakerShader, Is.Not.Null);
            using (var solver = new GpuNearshoreSolver(grid, field, settings,
                new WaveMaker(settings, offshore, 1337), waveShader,
                1f / 60f, breakerShader, BreakerParameters.Default,
                sideSpongeCells: 4, sideSpongeStartRows: GpuNearshoreSolver.SideShoalingRows(field, offshore)))
            {
                var peak = 0f;
                var active = 0;
                Vector4[] replay = null;
                // Two group intervals plus travel time, sampled through the whole run.
                var ticks = Mathf.CeilToInt((settings.GroupInterval * 2f + 20f) * 60f);
                for (var tick = 0; tick < ticks; tick++)
                {
                    solver.Step();
                    Assert.That(solver.Fault.Code, Is.EqualTo(SolverFaultCode.None), $"{kind} tick {tick}");
                    if ((tick + 1) % 120 != 0) { continue; }
                    var water = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics);
                    var breaker = AsyncGPUReadback.Request(solver.Snapshot.BreakerState);
                    yield return new WaitUntil(() => water.done && breaker.done);
                    Assert.That(water.hasError || breaker.hasError, Is.False);
                    var values = water.GetData<Vector4>();
                    for (var i = 0; i < values.Length; i++)
                    {
                        for (var c = 0; c < 4; c++)
                            Assert.That(float.IsNaN(values[i][c]) || float.IsInfinity(values[i][c]), Is.False);
                        peak = Mathf.Max(peak, Mathf.Abs(values[i].x - depths[i]));
                    }
                    foreach (var value in breaker.GetData<Vector4>())
                        if (Mathf.RoundToInt(value.y) == (int)BreakerPhase.Active) { active++; }
                    if (tick == 119) { replay = values.ToArray(); }
                }
                Debug.Log($"{kind}: ticks={solver.Tick}, peak={peak:F3}, active samples={active}");
                Assert.That(solver.Tick, Is.EqualTo(ticks));
                Assert.That(peak, Is.GreaterThan(0.5f).And.LessThan(20f));
                Assert.That(active, Is.GreaterThan(0), "Solver must produce breaking, not just rendered waves");
                solver.Reset();
                for (var tick = 0; tick < 120; tick++) { solver.Step(); }
                var repeated = AsyncGPUReadback.Request(solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => repeated.done);
                Assert.That(repeated.hasError, Is.False);
                var actual = repeated.GetData<Vector4>();
                for (var i = 0; i < actual.Length; i++)
                    Assert.That((actual[i] - replay[i]).sqrMagnitude, Is.LessThan(1e-10f));
            }
        }
    }
}
