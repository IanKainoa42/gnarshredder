using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class CoreTypesTests
    {
        [Test]
        public void SettingsClampToApprovedWaveLabRange()
        {
            var settings = new WaveSimulationSettings(-2f, 99f, 180f, 20f, -1f);

            var valid = settings.Validated();

            Assert.That(valid.SwellHeight, Is.EqualTo(0.1f));
            Assert.That(valid.SwellPeriod, Is.EqualTo(20f));
            Assert.That(valid.DirectionDegrees, Is.EqualTo(45f));
            Assert.That(valid.Tide, Is.EqualTo(3f));
            Assert.That(valid.GroupInterval, Is.EqualTo(1f));
        }

        [Test]
        public void ClockUsesWholePublicTicksAndReportsRemainder()
        {
            var clock = new SimulationClock(1f / 60f);

            var ticks = clock.Advance(0.035f, 1f);

            Assert.That(ticks, Is.EqualTo(2));
            Assert.That(clock.Tick, Is.EqualTo(2));
            Assert.That(clock.Remainder, Is.EqualTo(0.035f - 2f / 60f).Within(1e-5f));
        }

        [Test]
        public void ClockCapsCatchUpAndDropsTheBacklog()
        {
            var clock = new SimulationClock(1f / 60f);

            var ticks = clock.Advance(1f, 1f);

            Assert.That(ticks, Is.EqualTo(SimulationClock.MaximumCatchUpTicks));
            Assert.That(clock.Tick, Is.EqualTo(SimulationClock.MaximumCatchUpTicks));
            Assert.That(clock.Remainder, Is.EqualTo(1f / 60f).Within(1e-6f));

            // The kept tick is owed on the next frame; nothing older is.
            Assert.That(clock.Advance(0f, 1f), Is.EqualTo(1));
            Assert.That(clock.Advance(0f, 1f), Is.EqualTo(0));
        }

        [Test]
        public void ClockCapsCatchUpToOneTickWhenConfigured()
        {
            var clock = new SimulationClock(1f / 60f, maxCatchUpTicks: 1);

            var ticks = clock.Advance(1f, 1f);

            Assert.That(ticks, Is.EqualTo(1));
            Assert.That(clock.Tick, Is.EqualTo(1));
            Assert.That(clock.MaxCatchUpTicks, Is.EqualTo(1));
        }

        [Test]
        public void GridWorldToCellClampsAtDomainEdges()
        {
            var grid = new WaveGridDescriptor(5, 9, new Vector2(40f, 80f));

            Assert.That(grid.WorldToCell(Vector2.zero), Is.EqualTo(new Vector2Int(2, 4)));
            Assert.That(grid.WorldToCell(new Vector2(-100f, 100f)), Is.EqualTo(new Vector2Int(0, 8)));
            Assert.That(grid.CellSize, Is.EqualTo(new Vector2(10f, 10f)));
        }

        [Test]
        public void GridRejectsDegenerateDimensions()
        {
            Assert.That(
                () => new WaveGridDescriptor(1, 9, new Vector2(40f, 80f)),
                Throws.InstanceOf<System.ArgumentException>());
        }
    }
}
