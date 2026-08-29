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

        [TestCase(BathymetryPresetKind.BeachBreak)]
        [TestCase(BathymetryPresetKind.RightPoint)]
        [TestCase(BathymetryPresetKind.LeftPoint)]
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
