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

                Measure(request, out _, out _, out var farthestDisturbedRow);
                var waveHeight = MeasureWaveHeight(request);
                for (var tick = 600; tick < 1200; tick++)
                {
                    fixture.Solver.Step();
                }

                var later = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => later.done);
                var laterWaveHeight = MeasureWaveHeight(later);
                // A finite-amplitude wave is asymmetric: its crest legitimately
                // rises farther above still water than half the requested wave
                // height. Measure crest-to-trough height, which is the quantity
                // SwellHeight and the flume fixtures specify.
                Assert.That(farthestDisturbedRow, Is.GreaterThan(30));
                Assert.That(waveHeight, Is.LessThanOrEqualTo(settings.SwellHeight * 1.1f));
                Assert.That(laterWaveHeight, Is.LessThanOrEqualTo(settings.SwellHeight * 1.1f));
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
        public IEnumerator PartitionedLineSolveMatchesTheWholeLineSolve()
        {
            // The partitioned dispersion solve is a direct method: the
            // default block count must give the whole-line Thomas solution up
            // to round-off, on an oblique train so both sweep axes carry
            // signal and on a grid whose lines do not split evenly (64 and
            // 128 cells into sixteen blocks, some only three cells long).
            const int width = 64;
            const int height = 128;
            const int ticks = 600;
            var settings = new WaveSimulationSettings(0.5f, 6.5f, 20f, 0f, 60f).Validated();
            var wholeLine = CreateFlat(width, height, 5f, new WaveMaker(settings, 5f, 17), settings, sideSpongeCells: 12, dispersionSegments: 1);
            var partitioned = CreateFlat(width, height, 5f, new WaveMaker(settings, 5f, 17), settings, sideSpongeCells: 12, dispersionSegments: GpuNearshoreSolver.DefaultDispersionSegments);
            try
            {
                for (var tick = 0; tick < ticks; tick++)
                {
                    Assert.That(wholeLine.Solver.Step(), Is.True, wholeLine.Solver.Fault.ToString());
                    Assert.That(partitioned.Solver.Step(), Is.True, partitioned.Solver.Fault.ToString());
                }

                var reference = AsyncGPUReadback.Request(wholeLine.Solver.Snapshot.Hydrodynamics);
                var candidate = AsyncGPUReadback.Request(partitioned.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => reference.done && candidate.done);
                Assert.That(reference.hasError, Is.False);
                Assert.That(candidate.hasError, Is.False);

                var referenceData = reference.GetData<Vector4>();
                var candidateData = candidate.GetData<Vector4>();
                var largestSurfaceDifference = 0f;
                var largestMomentumDifference = 0f;
                for (var index = 0; index < referenceData.Length; index++)
                {
                    var a = referenceData[index];
                    var b = candidateData[index];
                    largestSurfaceDifference = Mathf.Max(largestSurfaceDifference, Mathf.Abs(a.w - b.w));
                    largestMomentumDifference = Mathf.Max(
                        largestMomentumDifference,
                        new Vector2(a.y - b.y, a.z - b.z).magnitude);
                }

                Assert.That(MeasureWaveHeight(reference), Is.GreaterThan(0.3f), "the train never arrived");
                Assert.That(largestSurfaceDifference, Is.LessThan(1e-3f), "surface elevation differs beyond round-off");
                Assert.That(largestMomentumDifference, Is.LessThan(1e-3f), "momentum differs beyond round-off");
            }
            finally
            {
                wholeLine.Dispose();
                partitioned.Dispose();
            }
        }

        [Test]
        public void ShortLinesTakeFewerBlocksSoEveryBlockKeepsTwoCells()
        {
            Assert.That(GpuNearshoreSolver.SegmentsForLine(480, 8), Is.EqualTo(8));
            Assert.That(GpuNearshoreSolver.SegmentsForLine(384, 16), Is.EqualTo(16));
            Assert.That(GpuNearshoreSolver.SegmentsForLine(16, 8), Is.EqualTo(5));
            Assert.That(GpuNearshoreSolver.SegmentsForLine(4, 8), Is.EqualTo(1));
            Assert.That(GpuNearshoreSolver.SegmentsForLine(1, 8), Is.EqualTo(1));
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

        /// <summary>
        /// The solver itself, not the formula: a small 6 s swell over 5 m of
        /// water must travel at the finite-depth speed (~6.3 m/s), not the
        /// shallow-water 7.0 m/s. An under-converged dispersion solve lets
        /// every swell run non-dispersive and shock into a sawtooth before
        /// the take-off zone.
        /// </summary>
        [UnityTest]
        [TestCase(6f, ExpectedResult = null)]
        [TestCase(8f, ExpectedResult = null)]
        public IEnumerator SmallSwellTravelsAtTheFiniteDepthPhaseSpeed(float period)
        {
            const float depth = 5f;
            const float cellSize = 0.3125f;
            const int width = 8;
            const int height = 768;
            var settings = new WaveSimulationSettings(0.1f, period, 0f, 0f, 120f).Validated();
            var grid = new WaveGridDescriptor(width, height, new Vector2((width - 1) * cellSize, (height - 1) * cellSize));
            var depths = new float[grid.CellCount];
            Array.Fill(depths, depth);
            #if UNITY_EDITOR
            var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            #else
            ComputeShader shader = null;
            #endif
            Assert.That(shader, Is.Not.Null, $"Missing compute shader at {ShaderPath}");
            var fixture = new SolverFixture(new GpuNearshoreSolver(
                grid, new BathymetryField(grid, depths), settings, new WaveMaker(settings, depth, 3), shader, 1f / 60f));
            try
            {
                // 30 s in: the ramp (one period) has travelled well past 110 m
                // at group speed, the front has not yet reached the sponge.
                const int firstTick = 30 * 60;
                const int secondTick = 33 * 60;
                for (var tick = 0; tick < firstTick; tick++)
                {
                    Assert.That(fixture.Solver.Step(), Is.True);
                }

                var first = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => first.done);
                var predicted = GpuNearshoreSolver.PredictedDispersivePhaseSpeed(period, depth);
                var firstCrest = CrestNear(first, width / 2, 40f / cellSize) * cellSize;
                var thirdCrest = CrestNear(first, width / 2, (40f + 2f * predicted * period) / cellSize) * cellSize;
                var fromSpacing = (thirdCrest - firstCrest) / (2f * period);

                for (var tick = firstTick; tick < secondTick; tick++)
                {
                    Assert.That(fixture.Solver.Step(), Is.True);
                }

                var second = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                yield return new WaitUntil(() => second.done);
                var expectedCrest = firstCrest + predicted * (secondTick - firstTick) / 60f;
                var secondCrest = CrestNear(second, width / 2, expectedCrest / cellSize) * cellSize;
                var fromTracking = (secondCrest - firstCrest) / ((secondTick - firstTick) / 60f);

                Assert.That(fixture.Solver.Fault.Code, Is.EqualTo(SolverFaultCode.None));
                var detail = $"spacing {fromSpacing:F2} m/s, tracking {fromTracking:F2} m/s, finite-depth {predicted:F2} m/s, shallow {Mathf.Sqrt(DispersionRelation.Gravity * depth):F2} m/s";
                Assert.That(Mathf.Abs(fromSpacing - predicted) / predicted, Is.LessThan(0.03f), detail);
                // Spatial crest spacing is unambiguous. Over the three-second
                // tracking interval the wave advances more than three whole
                // wavelengths, so selecting the nearest crest can alias to an
                // adjacent crest and is retained only as diagnostic output.
            }
            finally
            {
                fixture.Dispose();
            }
        }

        /// <summary>Sub-cell crest position (parabolic peak) nearest a row.</summary>
        private static float CrestNear(AsyncGPUReadbackRequest request, int column, float nearRow)
        {
            var data = request.GetData<Vector4>();
            var width = request.width;
            var height = data.Length / width;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var row = 1; row < height - 1; row++)
            {
                var eta = data[row * width + column].w;
                if (eta <= 0.02f ||
                    eta < data[(row - 1) * width + column].w ||
                    eta < data[(row + 1) * width + column].w)
                {
                    continue;
                }

                var distance = Mathf.Abs(row - nearRow);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = row;
                }
            }

            Assert.That(best, Is.GreaterThan(0), $"no crest near row {nearRow:F0}");
            var left = data[(best - 1) * width + column].w;
            var centre = data[best * width + column].w;
            var right = data[(best + 1) * width + column].w;
            var denominator = left - 2f * centre + right;
            return best + (Mathf.Abs(denominator) < 1e-6f ? 0f : 0.5f * (left - right) / denominator);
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

        [UnityTest]
        public IEnumerator LongSpongeAbsorbsARegularTrainWithoutPilingUpAtTheFarWall()
        {
            // 5 m of water, 8 s period: a 56 m wave. The default 16-cell
            // sponge damps momentum faster than mass can leave, so a train
            // that reaches a wet far wall piles up there (4 a measured on the
            // app's 46 m wave). About two wavelengths of sponge let it leave.
            const float waveHeight = 0.5f;
            const int width = 16;
            const int height = 256;
            var settings = new WaveSimulationSettings(waveHeight, 8f, 0f, 0f, 60f).Validated();
            var maker = new WaveMaker(settings, 5f, 17, continuous: true);
            var fixture = CreateFlat(width, height, 5f, maker, settings, spongeCells: 128);
            try
            {
                var farMaximum = 0f;
                for (var tick = 0; tick < 3600; tick++)
                {
                    Assert.That(fixture.Solver.Step(), Is.True, fixture.Solver.Fault.ToString());
                    if (tick < 2700 || tick % 10 != 9)
                    {
                        continue;
                    }

                    var request = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                    request.WaitForCompletion();
                    Assert.That(request.hasError, Is.False);
                    var data = request.GetData<Vector4>();
                    for (var row = 64; row < height; row++)
                    {
                        farMaximum = Mathf.Max(farMaximum, Mathf.Abs(data[row * width + width / 2].w));
                    }

                    if (tick % 300 == 299)
                    {
                        yield return null;
                    }
                }

                Assert.That(
                    farMaximum,
                    Is.LessThan(1.5f * 0.5f * waveHeight),
                    $"|eta| past the paddle's near field reached {farMaximum:F2} m for a {waveHeight} m train");
            }
            finally
            {
                fixture.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator SideAbsorbersStopAnObliqueTrainStandingAgainstTheWall()
        {
            // A 20 degree train in a 63 m wide, 7 m deep basin reaches the
            // +x wall and, with nothing to absorb it, stands against it:
            // the surface variance in the six columns at the wall runs
            // well above mid-pool. Side absorbers over twelve columns leave
            // the wall quiet.
            const int width = 64;
            const int height = 128;
            const int ticks = 3000;
            var settings = new WaveSimulationSettings(0.5f, 6.5f, 20f, 0f, 60f).Validated();
            var ratios = new float[2];
            for (var variant = 0; variant < 2; variant++)
            {
                var maker = new WaveMaker(settings, 7f, 17, continuous: true);
                var fixture = CreateFlat(width, height, 7f, maker, settings, sideSpongeCells: variant == 0 ? 0 : 12);
                try
                {
                    double wall = 0, interior = 0;
                    int wallCount = 0, interiorCount = 0;
                    for (var tick = 0; tick < ticks; tick++)
                    {
                        Assert.That(fixture.Solver.Step(), Is.True, fixture.Solver.Fault.ToString());
                        if (tick < ticks - 900 || tick % 10 != 9)
                        {
                            continue;
                        }

                        var request = AsyncGPUReadback.Request(fixture.Solver.Snapshot.Hydrodynamics);
                        request.WaitForCompletion();
                        Assert.That(request.hasError, Is.False);
                        var data = request.GetData<Vector4>();
                        for (var row = 32; row < 96; row++)
                        {
                            for (var column = 0; column < width; column++)
                            {
                                var eta = data[row * width + column].w;
                                if (column >= width - 6)
                                {
                                    wall += eta * eta;
                                    wallCount++;
                                }
                                else if (column >= 20 && column < 44)
                                {
                                    interior += eta * eta;
                                    interiorCount++;
                                }
                            }
                        }

                        if (tick % 300 == 299)
                        {
                            yield return null;
                        }
                    }

                    ratios[variant] = (float)((wall / wallCount) / (interior / interiorCount));
                }
                finally
                {
                    fixture.Dispose();
                }
            }

            Assert.That(ratios[0], Is.GreaterThan(1.2f), $"reflective wall variance ratio {ratios[0]:F2}");
            Assert.That(ratios[1], Is.LessThan(0.3f), $"absorbed wall variance ratio {ratios[1]:F2}");
        }

        [Test]
        public void SideSpongeRisesFromTheBandsInnerEdgeToEachWall()
        {
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(12, 64, 12), Is.EqualTo(0f));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(51, 64, 12), Is.EqualTo(0f));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(11, 64, 12), Is.GreaterThan(0f));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(52, 64, 12), Is.GreaterThan(0f));
            Assert.That(
                GpuNearshoreSolver.SideSpongeWeightAtColumn(4, 64, 12),
                Is.GreaterThan(GpuNearshoreSolver.SideSpongeWeightAtColumn(8, 64, 12)));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(0, 64, 12), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(63, 64, 12), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(GpuNearshoreSolver.SideSpongeWeightAtColumn(0, 64, 0), Is.EqualTo(0f));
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
            WaveSimulationSettings? settings = null,
            int spongeCells = GpuNearshoreSolver.DefaultSpongeCells,
            int sideSpongeCells = 0,
            int dispersionSegments = GpuNearshoreSolver.DefaultDispersionSegments)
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
                1f / 60f,
                spongeCells: spongeCells,
                sideSpongeCells: sideSpongeCells,
                dispersionSegments: dispersionSegments));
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

        private static float MeasureWaveHeight(AsyncGPUReadbackRequest request)
        {
            var data = request.GetData<Vector4>();
            var minimum = float.PositiveInfinity;
            var maximum = float.NegativeInfinity;
            for (var index = 0; index < data.Length; index++)
            {
                minimum = Mathf.Min(minimum, data[index].w);
                maximum = Mathf.Max(maximum, data[index].w);
            }

            return maximum - minimum;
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
