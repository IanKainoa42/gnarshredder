using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaterQueryTests
    {
        [UnityTest]
        public IEnumerator QueryReturnsSolverNormalAndBreakingState()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var settings = new WaveSimulationSettings(0.5f, 8f, 0f, 0f, 60f).Validated();
            var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
            var maker = new WaveMaker(settings, 7f, 8);
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, maker, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                IReadOnlyList<WaveSample> result = null;
                query.RequestSamples(new[] { Vector2.zero }, samples => result = samples);
                yield return new WaitUntil(() => result != null);

                Assert.That(result[0].IsValid, Is.True);
                Assert.That(result[0].SurfaceNormal.y, Is.GreaterThan(0.99f));
                Assert.That(result[0].BreakerPhase, Is.EqualTo(BreakerPhase.None));
            }
        }

        [UnityTest]
        public IEnumerator QueryRejectsOutOfDomainPositions()
        {
            var grid = new WaveGridDescriptor(8, 8, new Vector2(7f, 7f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                var query = new WaterQueryService(grid, solver.Snapshot);
                IReadOnlyList<WaveSample> result = null;
                query.RequestSamples(new[] { new Vector2(99f, 99f) }, samples => result = samples);
                yield return new WaitUntil(() => result != null);
                Assert.That(result[0].IsValid, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator RefreshPopulatesCacheForSynchronousSampling()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var settings = new WaveSimulationSettings(0.5f, 8f, 0f, 0f, 60f).Validated();
            var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
            var maker = new WaveMaker(settings, 7f, 8);
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, maker, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                Assert.That(query.TrySample(Vector2.zero, out _), Is.False, "no cache before the first refresh");

                query.Refresh();
                yield return new WaitUntil(() => query.Cache.HasData);

                Assert.That(query.TrySample(Vector2.zero, out var sample), Is.True);
                Assert.That(sample.SurfaceNormal.y, Is.GreaterThan(0.9f));
                Assert.That(query.TrySample(new Vector2(99f, 99f), out _), Is.False, "out of domain stays invalid");
            }
        }

        [UnityTest]
        public IEnumerator RendererConsumesSnapshotWithoutReadback()
        {
            var grid = new WaveGridDescriptor(8, 8, new Vector2(7f, 7f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                var material = new Material(Shader.Find("GnarShredder/WaveLab/WaterSurface"));
                using (var renderer = new WaterSurfaceRenderer(grid, material))
                {
                Assert.That(renderer.Mesh.vertexCount, Is.EqualTo(WaterSurfaceRenderer.GridResolution * WaterSurfaceRenderer.GridResolution));
                renderer.Render(solver.Snapshot);
                yield return null;
                Object.DestroyImmediate(material);
                }
            }
        }
    }
}
