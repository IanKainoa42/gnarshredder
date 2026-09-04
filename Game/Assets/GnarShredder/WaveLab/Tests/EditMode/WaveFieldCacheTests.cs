using System;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveFieldCacheTests
    {
        private static readonly WaveGridDescriptor Grid = new WaveGridDescriptor(4, 4, new Vector2(3f, 3f));

        [Test]
        public void SampleBeforeStoreIsInvalid()
        {
            var cache = new WaveFieldCache(Grid);
            Assert.That(cache.HasData, Is.False);
            Assert.That(cache.Sample(Vector2.zero).IsValid, Is.False);
        }

        [Test]
        public void SampleOutsideDomainIsInvalid()
        {
            var cache = MakeUniformCache(depth: 2f, eta: 0.5f, fluxX: 1f, roller: 0f);
            Assert.That(cache.Sample(new Vector2(99f, 99f)).IsValid, Is.False);
        }

        [Test]
        public void UniformFieldSamplesBackKnownValues()
        {
            var cache = MakeUniformCache(depth: 2f, eta: 0.5f, fluxX: 1f, roller: 0.3f);
            var sample = cache.Sample(Vector2.zero);

            Assert.That(sample.IsValid, Is.True);
            Assert.That(sample.SurfaceHeight, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(sample.Depth, Is.EqualTo(2f).Within(1e-5f));
            Assert.That(sample.HorizontalVelocity.x, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(sample.SurfaceNormal.y, Is.GreaterThan(0.999f));
            Assert.That(sample.BreakerPhase, Is.EqualTo(BreakerPhase.None));
            Assert.That(sample.RollerEnergy, Is.EqualTo(0.3f).Within(1e-5f));
        }

        [Test]
        public void EtaGradientTiltsTheSurfaceNormal()
        {
            var hydro = new Vector4[Grid.CellCount];
            for (var z = 0; z < Grid.Height; z++)
            {
                for (var x = 0; x < Grid.Width; x++)
                {
                    hydro[z * Grid.Width + x] = new Vector4(2f, 0f, 0f, x * 0.2f);
                }
            }

            var cache = new WaveFieldCache(Grid);
            cache.Store(hydro, Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            var sample = cache.Sample(Vector2.zero);

            Assert.That(sample.SurfaceNormal.x, Is.LessThan(0f), "surface rising toward +X must tilt the normal toward -X");
        }

        [Test]
        public void NearDryCellsDoNotCatapultTheFlowVelocity()
        {
            // depth at the DryDepth clamp with leftover flux: raw flux/depth would be 100 m/s.
            var cache = MakeUniformCache(depth: 0.01f, eta: 0.02f, fluxX: 1f, roller: 0f);
            var sample = cache.Sample(Vector2.zero);

            Assert.That(sample.HorizontalVelocity.x, Is.EqualTo(1f / WaveFieldCache.VelocityDepthFloor).Within(1e-4f));
            Assert.That(sample.HorizontalVelocity.magnitude, Is.LessThanOrEqualTo(WaveFieldCache.MaxFlowSpeed));
        }

        [Test]
        public void ExtremeFluxIsCappedToPhysicalFlowSpeed()
        {
            var cache = MakeUniformCache(depth: 0.5f, eta: 0.1f, fluxX: 50f, roller: 0f);
            var sample = cache.Sample(Vector2.zero);
            Assert.That(sample.HorizontalVelocity.magnitude, Is.EqualTo(WaveFieldCache.MaxFlowSpeed).Within(1e-3f));
        }

        [Test]
        public void ConsecutiveTimedStoresDeriveVerticalSurfaceVelocity()
        {
            var cache = new WaveFieldCache(Grid);
            cache.Store(UniformHydro(2f, 0f), Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount], simTime: 1f);
            Assert.That(cache.Sample(Vector2.zero).VerticalVelocity, Is.EqualTo(0f), "first store has no history");

            cache.Store(UniformHydro(2f, 0.3f), Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount], simTime: 1.5f);
            Assert.That(cache.Sample(Vector2.zero).VerticalVelocity, Is.EqualTo(0.6f).Within(1e-4f),
                "0.3 m rise over 0.5 s must sample as 0.6 m/s upward surface motion");
        }

        [Test]
        public void UntimedStoresLeaveVerticalVelocityZero()
        {
            var cache = new WaveFieldCache(Grid);
            cache.Store(UniformHydro(2f, 0f), Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            cache.Store(UniformHydro(2f, 0.3f), Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            Assert.That(cache.Sample(Vector2.zero).VerticalVelocity, Is.EqualTo(0f));
        }

        private static Vector4[] UniformHydro(float depth, float eta)
        {
            var hydro = new Vector4[Grid.CellCount];
            for (var index = 0; index < Grid.CellCount; index++)
            {
                hydro[index] = new Vector4(depth, 0f, 0f, eta);
            }

            return hydro;
        }

        [Test]
        public void StoreBumpsVersion()
        {
            var cache = MakeUniformCache(2f, 0f, 0f, 0f);
            var first = cache.Version;
            cache.Store(new Vector4[Grid.CellCount], Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            Assert.That(cache.Version, Is.EqualTo(first + 1));
        }

        [Test]
        public void StoreRejectsUndersizedArrays()
        {
            var cache = new WaveFieldCache(Grid);
            Assert.Throws<ArgumentException>(() =>
                cache.Store(new Vector4[2], Filled(2f), new Vector4[Grid.CellCount], new float[Grid.CellCount]));
        }

        private static WaveFieldCache MakeUniformCache(float depth, float eta, float fluxX, float roller)
        {
            var hydro = new Vector4[Grid.CellCount];
            var rollers = new float[Grid.CellCount];
            for (var index = 0; index < Grid.CellCount; index++)
            {
                hydro[index] = new Vector4(depth, fluxX, 0f, eta);
                rollers[index] = roller;
            }

            var cache = new WaveFieldCache(Grid);
            cache.Store(hydro, Filled(depth), new Vector4[Grid.CellCount], rollers);
            return cache;
        }

        private static float[] Filled(float value)
        {
            var array = new float[Grid.CellCount];
            Array.Fill(array, value);
            return array;
        }
    }
}
