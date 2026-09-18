using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BathymetryTests
    {
        private static readonly WaveGridDescriptor Grid =
            new WaveGridDescriptor(129, 257, new Vector2(160f, 320f));

        [Test]
        public void PointBreaksAreExactMirrors()
        {
            var right = BathymetryGenerator.Generate(BathymetryPresetKind.RightPoint, Grid);
            var left = BathymetryGenerator.Generate(BathymetryPresetKind.LeftPoint, Grid);

            for (var z = 0; z < Grid.Height; z++)
            {
                for (var x = 0; x < Grid.Width; x++)
                {
                    Assert.That(
                        left.DepthAt(x, z),
                        Is.EqualTo(right.DepthAt(Grid.Width - 1 - x, z)).Within(1e-6f));
                }
            }
        }

        [Test]
        public void BeachBreakHasSandbarAndTwoChannels()
        {
            var beach = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, Grid);
            var barZ = Mathf.RoundToInt((Grid.Height - 1) * 0.62f);
            var leftChannelX = Mathf.RoundToInt((Grid.Width - 1) * 0.16f);
            var rightChannelX = Mathf.RoundToInt((Grid.Width - 1) * 0.84f);

            Assert.That(beach.DepthAt(Grid.Width / 2, barZ), Is.LessThan(beach.DepthAt(Grid.Width / 4, barZ)));
            Assert.That(beach.DepthAt(leftChannelX, barZ), Is.GreaterThan(beach.DepthAt(Grid.Width / 4, barZ)));
            Assert.That(beach.DepthAt(rightChannelX, barZ), Is.GreaterThan(beach.DepthAt(Grid.Width * 3 / 4, barZ)));
            Assert.That(beach.DepthAt(Grid.Width / 2, 0), Is.GreaterThan(5f));
        }

        [Test]
        public void ReefDropsOverALedgeOntoAShelfAndPeelsTowardPlusX()
        {
            var reef = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, Grid);
            var shallowX = 0;
            var deepX = Grid.Width - 1;

            // Deep water holds right up to the ledge on the shallow side...
            var ledgeStartZ = Mathf.RoundToInt((Grid.Height - 1) * BathymetryGenerator.ReefLedgeStart);
            Assert.That(reef.DepthAt(shallowX, ledgeStartZ), Is.EqualTo(BathymetryGenerator.OffshoreDepth).Within(0.05f));

            // ...and the ledge lands on the shelf within its nominal length.
            var ledgeEndZ = Mathf.RoundToInt((Grid.Height - 1) * (BathymetryGenerator.ReefLedgeStart + BathymetryGenerator.ReefLedgeLength));
            Assert.That(reef.DepthAt(shallowX, ledgeEndZ), Is.EqualTo(BathymetryGenerator.ReefShelfDepth).Within(0.05f));

            // Mean ledge slope steeper than 1:6 in the production pool — the
            // plunging Iribarren band for a 2 m, 6.5 s swell; the point beach
            // is 1:10 there and spills. (Depth is normalized to the domain, so
            // the slope only means anything on the real 120 x 150 m grid.)
            var pool = new WaveGridDescriptor(384, 480, new Vector2(120f, 150f));
            var poolReef = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, pool);
            var poolStart = Mathf.RoundToInt((pool.Height - 1) * BathymetryGenerator.ReefLedgeStart);
            var poolEnd = Mathf.RoundToInt((pool.Height - 1) * (BathymetryGenerator.ReefLedgeStart + BathymetryGenerator.ReefLedgeLength));
            var ledgeRun = (poolEnd - poolStart) * pool.CellSize.y;
            var ledgeDrop = poolReef.DepthAt(0, poolStart) - poolReef.DepthAt(0, poolEnd);
            Assert.That(ledgeDrop / ledgeRun, Is.GreaterThan(1f / 6f));

            // The shelf is flat: no second break between the ledge and the beach.
            var beachZ = Mathf.RoundToInt((Grid.Height - 1) * BathymetryGenerator.ReefBeachStart);
            for (var z = ledgeEndZ; z <= beachZ; z++)
            {
                Assert.That(reef.DepthAt(shallowX, z), Is.EqualTo(BathymetryGenerator.ReefShelfDepth).Within(0.05f));
            }

            // The ledge sits further shoreward on the +x side, so the break
            // starts at -x and walks toward +x: a right.
            var midLedge = (ledgeStartZ + ledgeEndZ) / 2;
            Assert.That(reef.DepthAt(deepX, midLedge), Is.GreaterThan(reef.DepthAt(shallowX, midLedge) + 1f));
        }

        [TestCase(BathymetryPresetKind.BeachBreak)]
        [TestCase(BathymetryPresetKind.RightPoint)]
        [TestCase(BathymetryPresetKind.LeftPoint)]
        [TestCase(BathymetryPresetKind.Reef)]
        [TestCase(BathymetryPresetKind.Teahupoo)]
        public void EveryPresetHasPositiveDepthAndAShallowShore(BathymetryPresetKind kind)
        {
            var field = BathymetryGenerator.Generate(kind, Grid);

            for (var x = 0; x < Grid.Width; x++)
            {
                Assert.That(field.DepthAt(x, 0), Is.GreaterThan(5f));
                Assert.That(field.DepthAt(x, Grid.Height - 1), Is.InRange(0.02f, 0.5f));
            }

            foreach (var depth in field.CopyDepths())
            {
                Assert.That(depth, Is.GreaterThanOrEqualTo(0.02f));
            }
        }

        [Test]
        public void SideShoalingRowsFollowEachWallsOwnLedge()
        {
            var grid = new WaveGridDescriptor(384, 480, new Vector2(120f, 150f));
            var reef = BathymetryGenerator.Generate(BathymetryPresetKind.Reef, grid);
            var rows = GpuNearshoreSolver.SideShoalingRows(reef, BathymetryGenerator.OffshoreDepth);

            // The ledge peels toward +x, so the -x wall shoals first.
            Assert.That(rows.x, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(BathymetryGenerator.ReefLedgeStart * (grid.Height - 1))));
            Assert.That(rows.x, Is.LessThan(Mathf.RoundToInt(BathymetryGenerator.ReefLedgeStart * (grid.Height - 1)) + 12));
            Assert.That(rows.y - rows.x, Is.EqualTo(Mathf.RoundToInt(BathymetryGenerator.ReefPeelShift * (grid.Height - 1))).Within(6));

            var flat = new float[grid.CellCount];
            System.Array.Fill(flat, BathymetryGenerator.OffshoreDepth);
            var flatRows = GpuNearshoreSolver.SideShoalingRows(new BathymetryField(grid, flat), BathymetryGenerator.OffshoreDepth);
            Assert.That(flatRows, Is.EqualTo(new Vector2Int(grid.Height - 1, grid.Height - 1)));
        }

        [Test]
        public void TeahupooHasAFixedShallowLeftReefAndADeepPass()
        {
            var field = BathymetryGenerator.Generate(BathymetryPresetKind.Teahupoo, Grid);
            var largeSwell = BathymetryGenerator.Generate(BathymetryPresetKind.Teahupoo, Grid, 2f);
            Assert.That(largeSwell.CopyDepths(), Is.EqualTo(field.CopyDepths()),
                "swell must not reshape a named location");
            var shelfRow = Mathf.RoundToInt(0.8f * (Grid.Height - 1));
            Assert.That(field.DepthAt(Grid.Width / 2, shelfRow), Is.EqualTo(BathymetryGenerator.TeahupooShelfDepth).Within(0.01f));
            Assert.That(field.DepthAt(0, shelfRow), Is.GreaterThan(8f), "deep pass beside the reef");
            var approachRow = Mathf.RoundToInt(0.4f * (Grid.Height - 1));
            Assert.That(field.DepthAt(Grid.Width / 4, approachRow),
                Is.GreaterThan(field.DepthAt(Grid.Width * 3 / 4, approachRow) + 2f),
                "the +x peak shoals before the -x shoulder");
            for (var x = 0; x < Grid.Width; x++)
                Assert.That(field.DepthAt(x, 0), Is.EqualTo(BathymetryGenerator.OffshoreDepthFor(BathymetryPresetKind.Teahupoo)));
            Assert.That(SurferRig.FaceSign(BathymetryPresetKind.Teahupoo), Is.EqualTo(-1f));
        }

        [Test]
        public void FieldClonesDepthStorageAtItsBoundaries()
        {
            var grid = new WaveGridDescriptor(2, 2, Vector2.one);
            var source = new[] { 1f, 2f, 3f, 4f };
            var field = new BathymetryField(grid, source);

            source[0] = 99f;
            var copy = field.CopyDepths();
            copy[1] = 99f;

            Assert.That(field.DepthAt(0, 0), Is.EqualTo(1f));
            Assert.That(field.DepthAt(1, 0), Is.EqualTo(2f));
        }
    }
}
