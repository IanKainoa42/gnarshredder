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
    public sealed class NearshoreSolverTests
    {
        private const string ShaderPath =
            "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute";

        [UnityTest]
        public IEnumerator StillWaterRemainsAtRestForSixHundredTicks()
        {
            var fixture = CreateFlat(width: 64, height: 128, depth: 5f, waveMaker: null);
            try
            {
                for (var tick = 0; tick < 600; tick++)
                {
                    fixture.Solver.Step();
                }

                var request = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => request.done);
                Assert.That(request.hasError, Is.False);

                Measure(request, out var maximumSurfaceError, out var maximumSpeed, out _);
                Assert.That(maximumSurfaceError, Is.LessThan(1e-5f));
                Assert.That(maximumSpeed, Is.LessThan(1e-5f));
                Assert.That(fixture.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator RegularWavePropagatesShorewardWithoutAmplitudeGrowth()
        {
            var settings = new WaveSimulationSettings(0.5f, 8f, 0f, 0f, 60f).Validated();
            var maker = new WaveMaker(settings, 5f, 17);
            var fixture = CreateFlat(64, 128, 5f, maker, settings);
            try
            {
                for (var tick = 0; tick < 600; tick++)
                {
                    fixture.Solver.Step();
                }

                var request = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => request.done);
                Assert.That(request.hasError, Is.False);

                Measure(request, out var maximumSurfaceError, out _, out var farthestDisturbedRow);
                Assert.That(farthestDisturbedRow, Is.GreaterThan(30));
                Assert.That(maximumSurfaceError, Is.LessThanOrEqualTo(0.255f));
                Assert.That(fixture.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator ResetReplaysTheSameState()
        {
            var settings = new WaveSimulationSettings(0.5f, 8f, 10f, 0f, 60f).Validated();
            var fixture = CreateFlat(32, 64, 5f, new WaveMaker(settings, 5f, 99), settings);
            try
            {
                for (var tick = 0; tick < 120; tick++)
                {
                    fixture.Solver.Step();
                }

                var first = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => first.done);
                var firstChecksum = Checksum(first);

                fixture.Solver.Reset();
                for (var tick = 0; tick < 120; tick++)
                {
                    fixture.Solver.Step();
                }

                var second = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => second.done);
                Assert.That(Checksum(second), Is.EqualTo(firstChecksum).Within(1e-7));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator CellsBelowWetDryThresholdCarryNoWaterOrMomentum()
        {
            var fixture = CreateFlat(16, 32, 0.005f, null);
            try
            {
                Assert.That(fixture.Solver.Step(), Is.True);
                var request = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => request.done);
                Assert.That(request.hasError, Is.False);

                var data = request.GetData<Vector4>();
                for (var index = 0; index < data.Length; index++)
                {
                    Assert.That(data[index].x, Is.EqualTo(0f));
                    Assert.That(data[index].y, Is.EqualTo(0f));
                    Assert.That(data[index].z, Is.EqualTo(0f));
                }
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator CflOverflowStopsWithoutPublishingCandidateState()
        {
            var fixture = CreateFlat(8, 8, 1_000_000f, null);
            try
            {
                var before = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => before.done);
                var beforeChecksum = Checksum(before);

                Assert.That(fixture.Solver.Step(), Is.False);
                Assert.That(fixture.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.StabilityLimit));
                Assert.That(fixture.Solver.Tick, Is.EqualTo(0));

                var after = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => after.done);
                Assert.That(Checksum(after), Is.EqualTo(beforeChecksum));
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [TestCase(4f)]
        [TestCase(8f)]
        [TestCase(12f)]
        public void DispersiveCorrectionMatchesFiniteDepthPhaseSpeed(float period)
        {
            const float depth = 5f;
            var waveNumber = DispersionRelation.SolveWaveNumber(period, depth);
            var exactPhaseSpeed = 2f * Mathf.PI / period / waveNumber;
            var predicted = GpuNearshoreSolver.PredictedDispersivePhaseSpeed(period, depth);

            Assert.That(Mathf.Abs(predicted - exactPhaseSpeed) / exactPhaseSpeed, Is.LessThan(0.05f));
        }

        [Test]
        public void SpongeRisesSmoothlyOnlyAtShorewardEdge()
        {
            Assert.That(GpuNearshoreSolver.SpongeWeightAtRow(47, 64), Is.EqualTo(0f));
            Assert.That(GpuNearshoreSolver.SpongeWeightAtRow(48, 64), Is.GreaterThan(0f));
            Assert.That(
                GpuNearshoreSolver.SpongeWeightAtRow(56, 64),
                Is.GreaterThan(GpuNearshoreSolver.SpongeWeightAtRow(48, 64)));
            Assert.That(GpuNearshoreSolver.SpongeWeightAtRow(63, 64), Is.EqualTo(1f).Within(1e-6f));
        }

        private static SolverFixture CreateFlat(
            int width,
            int height,
            float depth,
            WaveMaker waveMaker,
            WaveSimulationSettings? settings = null)
        {
            var grid = new WaveGridDescriptor(width, height, new Vector2(width - 1, height - 1));
            var depths = new float[grid.CellCount];
            Array.Fill(depths, depth);
            var bathymetry = new BathymetryField(grid, depths);
            #if UNITY_EDITOR
            var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            #else
            ComputeShader shader = null;
            #endif
            Assert.That(shader, Is.Not.Null, $"Missing compute shader at {ShaderPath}");

            var validSettings = settings ?? new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            return new SolverFixture(new GpuNearshoreSolver(
                grid,
                bathymetry,
                validSettings,
                waveMaker,
                shader,
                1f / 60f));
        }

        private static void Measure(
            AsyncGPUReadbackRequest request,
            out float maximumSurfaceError,
            out float maximumSpeed,
            out int farthestDisturbedRow)
        {
            var data = request.GetData<Vector4>();
            var width = request.width;
            maximumSurfaceError = 0f;
            maximumSpeed = 0f;
            farthestDisturbedRow = 0;

            for (var index = 0; index < data.Length; index++)
            {
                var state = data[index];
                maximumSurfaceError = Mathf.Max(maximumSurfaceError, Mathf.Abs(state.w));
                if (state.x > 0.01f)
                {
                    maximumSpeed = Mathf.Max(
                        maximumSpeed,
                        new Vector2(state.y / state.x, state.z / state.x).magnitude);
                }

                if (Mathf.Abs(state.w) > 1e-3f)
                {
                    farthestDisturbedRow = Mathf.Max(farthestDisturbedRow, index / width);
                }
            }
        }

        private static double Checksum(AsyncGPUReadbackRequest request)
        {
            Assert.That(request.hasError, Is.False);
            var data = request.GetData<Vector4>();
            var checksum = 0d;
            for (var index = 0; index < data.Length; index++)
            {
                var state = data[index];
                checksum += state.x * 0.5d + state.y * 0.25d + state.z * 0.125d + state.w;
            }

            return checksum;
        }

        private sealed class SolverFixture : IDisposable
        {
            public SolverFixture(GpuNearshoreSolver solver)
            {
                Solver = solver;
            }

            public GpuNearshoreSolver Solver { get; }

            public void Dispose()
            {
                Solver.Dispose();
            }
        }
    }
}
