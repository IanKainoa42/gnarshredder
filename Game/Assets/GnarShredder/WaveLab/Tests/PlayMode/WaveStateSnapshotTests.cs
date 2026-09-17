using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// The replay relies on one property: restoring a snapshot and stepping
    /// again reproduces the water bit for bit. Run N ticks, capture, run M
    /// more and read the published state; restore, run M again, compare
    /// bytes. Any drift here is a replay whose wave is not the one ridden.
    /// </summary>
    public sealed class WaveStateSnapshotTests
    {
        private const int WarmTicks = 240;
        private const int ReplayTicks = 180;

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator RestoreAndRestepIsBitExact()
        {
            var grid = new WaveGridDescriptor(160, 200, new Vector2(120f, 150f));
            var settings = new WaveSimulationSettings(2.2f, 6.5f, 0f, 0f, 12f).Validated();
            var field = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, grid);
            var waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
            var sideSpongeCells = Mathf.Clamp(Mathf.RoundToInt(7.5f / grid.CellSize.x), 0, (grid.Width - 1) / 2);
            var sideRows = GpuNearshoreSolver.SideShoalingRows(
                field, Mathf.Max(BathymetryGenerator.MinimumDepth, BathymetryGenerator.OffshoreDepth));

            using (var solver = new GpuNearshoreSolver(
                       grid, field, settings, new WaveMaker(settings, 7f, 1337), waveShader, 1f / 60f,
                       breakerShader, BreakerParameters.Default, GpuNearshoreSolver.DefaultSpongeCells,
                       sideSpongeCells, sideRows))
            using (var snapshot = solver.CreateSnapshot())
            {
                for (var i = 0; i < WarmTicks; i++)
                {
                    Assert.That(solver.Step(), Is.True, $"faulted while warming: {solver.Fault}");
                }

                solver.Capture(snapshot);
                Assert.That(snapshot.HasData, Is.True);
                Assert.That(snapshot.Tick, Is.EqualTo(solver.Tick));

                for (var i = 0; i < ReplayTicks; i++)
                {
                    Assert.That(solver.Step(), Is.True, $"faulted on first pass: {solver.Fault}");
                }

                var firstTick = solver.Tick;
                var firstSubsteps = solver.LastSubstepCount;
                var first = ReadBytes(solver.Snapshot.Hydrodynamics);
                yield return null;

                solver.Restore(snapshot);
                Assert.That(solver.Tick, Is.EqualTo(snapshot.Tick));

                for (var i = 0; i < ReplayTicks; i++)
                {
                    Assert.That(solver.Step(), Is.True, $"faulted on replay: {solver.Fault}");
                }

                Assert.That(solver.Tick, Is.EqualTo(firstTick));
                Assert.That(solver.LastSubstepCount, Is.EqualTo(firstSubsteps));
                var second = ReadBytes(solver.Snapshot.Hydrodynamics);

                Assert.That(second.Length, Is.EqualTo(first.Length));
                var mismatches = 0;
                var firstMismatch = -1;
                for (var i = 0; i < first.Length; i++)
                {
                    if (first[i] == second[i]) continue;
                    mismatches++;
                    if (firstMismatch < 0) firstMismatch = i;
                }

                Assert.That(mismatches, Is.EqualTo(0),
                    $"{mismatches} of {first.Length} bytes differ after restore; first at byte {firstMismatch}");
            }
        }

        private static byte[] ReadBytes(RenderTexture texture)
        {
            var request = AsyncGPUReadback.Request(texture, 0);
            request.WaitForCompletion();
            Assert.That(request.hasError, Is.False, "readback failed");
            return request.GetData<byte>().ToArray();
        }
    }
}
