using System;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class CrestSheetDriverTests
    {
        private static readonly WaveGridDescriptor Grid = new WaveGridDescriptor(4, 4, new Vector2(3f, 3f));

        [Test]
        public void SteepActiveBreakerCellsEmitLipParticles()
        {
            using (var sheets = new CrestSheetSystem())
            {
                var emitted = CrestSheetDriver.EmitFromCache(sheets, MakeCache(breaking: true), Grid);
                Assert.That(emitted, Is.GreaterThan(0));
                Assert.That(sheets.ActiveVertexCount, Is.EqualTo(emitted));
            }
        }

        [Test]
        public void SmoothedShallowSlopeStillEmitsWhereTheClassifierFlaggedBreaking()
        {
            using (var sheets = new CrestSheetSystem())
            {
                // Flat eta (cache slope ~0) but classifier-flagged Active cells with
                // roller energy — the phase is authoritative, so lips must emit.
                var hydro = new Vector4[Grid.CellCount];
                var breakers = new Vector4[Grid.CellCount];
                var rollers = new float[Grid.CellCount];
                var bathymetry = new float[Grid.CellCount];
                Array.Fill(bathymetry, 1.5f);
                for (var index = 0; index < Grid.CellCount; index++)
                {
                    hydro[index] = new Vector4(1.5f, 0.4f, 0f, 0.3f);
                    breakers[index] = new Vector4(0f, (float)BreakerPhase.Active, 0f, 1f);
                    rollers[index] = 0.05f;
                }

                var cache = new WaveFieldCache(Grid);
                cache.Store(hydro, bathymetry, breakers, rollers);
                Assert.That(CrestSheetDriver.EmitFromCache(sheets, cache, Grid), Is.GreaterThan(0));
            }
        }

        [Test]
        public void UnbrokenSteepWaterEmitsNothing()
        {
            using (var sheets = new CrestSheetSystem())
            {
                Assert.That(CrestSheetDriver.EmitFromCache(sheets, MakeCache(breaking: false), Grid), Is.EqualTo(0));
            }
        }

        private static WaveFieldCache MakeCache(bool breaking)
        {
            var hydro = new Vector4[Grid.CellCount];
            var breakers = new Vector4[Grid.CellCount];
            var rollers = new float[Grid.CellCount];
            var bathymetry = new float[Grid.CellCount];
            Array.Fill(bathymetry, 1.5f);
            for (var z = 0; z < Grid.Height; z++)
            {
                for (var x = 0; x < Grid.Width; x++)
                {
                    var index = z * Grid.Width + x;
                    // eta rises 0.6 m per cell along +x → front slope ~0.6, above EmitSlope.
                    hydro[index] = new Vector4(1.5f, 0.4f, 0f, x * 0.6f);
                    breakers[index] = breaking
                        ? new Vector4(0f, (float)BreakerPhase.Active, 0f, 1f)
                        : Vector4.zero;
                    rollers[index] = breaking ? 0.05f : 0f;
                }
            }

            var cache = new WaveFieldCache(Grid);
            cache.Store(hydro, bathymetry, breakers, rollers);
            return cache;
        }
    }
}
