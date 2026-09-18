using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class LocationPresetTests
    {
        [TestCase(BathymetryPresetKind.Mavericks, 1f, 16f)]
        [TestCase(BathymetryPresetKind.Nazare, -1f, 20f)]
        public void FixedGeometryAndSpawnMatchLocation(BathymetryPresetKind kind, float sign, float offshore)
        {
            var grid = new WaveGridDescriptor(129, 161, new Vector2(120f, 150f));
            var field = BathymetryGenerator.Generate(kind, grid);
            CollectionAssert.AreEqual(field.CopyDepths(), BathymetryGenerator.Generate(kind, grid, 2f).CopyDepths());
            Assert.That(BathymetryGenerator.OffshoreDepthFor(kind, 2f), Is.EqualTo(offshore));
            foreach (var depth in field.CopyDepths())
                Assert.That(depth, Is.InRange(BathymetryGenerator.MinimumDepth, offshore));
            for (var x = 0; x < grid.Width; x++)
            {
                Assert.That(field.DepthAt(x, 0), Is.EqualTo(offshore));
                Assert.That(field.DepthAt(x, grid.Height - 1), Is.EqualTo(BathymetryGenerator.MinimumDepth).Within(1e-5f));
            }
            Assert.That(SurferRig.FaceSign(kind), Is.EqualTo(sign));
            SurferRig.SpawnPose(kind, grid, out var position, out var rotation);
            Assert.That(grid.Contains(new Vector2(position.x, position.z)), Is.True);
            Assert.That(position.x * sign, Is.LessThan(0f));
            var cell = grid.WorldToCell(new Vector2(position.x, position.z));
            Assert.That(field.DepthAt(cell.x, cell.y), Is.GreaterThan(5f));
            Assert.That(BathymetryGenerator.TryLocationConditions(kind, out var settings), Is.True);
            Assert.That(settings.Validated().SwellHeight, Is.EqualTo(settings.SwellHeight));
            Assert.That(settings.Validated().SwellPeriod, Is.EqualTo(settings.SwellPeriod));
            Assert.That(Quaternion.Angle(rotation, Quaternion.Euler(0f, settings.DirectionDegrees, 0f)), Is.LessThan(0.01f));
            Assert.That(AutoSurferLogic.FaceHeading(sign).x * sign, Is.GreaterThan(0f));
        }

        [TestCase(-45f)]
        [TestCase(8f)]
        [TestCase(45f)]
        public void SwellFrameRotatesPaddlingAndPreservesRecovery(float angle)
        {
            var shoreward = AutoSurferLogic.RotateHeading(Vector2.up, angle);
            var expected = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Assert.That(shoreward.x, Is.EqualTo(expected.x).Within(1e-6f));
            Assert.That(shoreward.y, Is.EqualTo(expected.z).Within(1e-6f));
            var offset = new Vector2(12f, -7f);
            var local = AutoSurferLogic.RotateHeading(offset, -angle);
            var home = AutoSurferLogic.RotateHeading(-local.normalized, angle);
            Assert.That(Vector2.Distance(home, -offset.normalized), Is.LessThan(1e-6f));
            var grid = new WaveGridDescriptor(64, 96, new Vector2(120f, 150f));
            SurferRig.SpawnPose(BathymetryPresetKind.Nazare, grid, out _, out var rotation, angle);
            Assert.That(Quaternion.Angle(rotation, Quaternion.Euler(0f, angle, 0f)), Is.LessThan(0.01f));
        }

        [Test]
        public void LocationsHaveDistinctReefAndCanyonFeatures()
        {
            var grid = new WaveGridDescriptor(101, 101, new Vector2(120f, 150f));
            var reef = BathymetryGenerator.Generate(BathymetryPresetKind.Mavericks, grid);
            Assert.That(reef.DepthAt(25, 50), Is.LessThan(reef.DepthAt(75, 50)));
            var canyon = BathymetryGenerator.Generate(BathymetryPresetKind.Nazare, grid);
            Assert.That(canyon.DepthAt(60, 60), Is.GreaterThan(canyon.DepthAt(20, 60)));
            Assert.That(canyon.DepthAt(60, 85), Is.LessThan(canyon.DepthAt(60, 60)));
        }
    }
}
