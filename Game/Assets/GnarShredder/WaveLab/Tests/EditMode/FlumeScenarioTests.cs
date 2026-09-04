using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class FlumeScenarioTests
    {
        private static readonly string[] BeachFixtures = { "ting-kirby-1994-spilling", "hansen-svendsen-1979-051041" };
        private static readonly string[] BarFixtures = { "beji-battjes-1993-breaking-bar", "beji-battjes-1993-nonbreaking-bar" };

        private static RegressionScenario LoadFixture(string name)
        {
            var path = Path.Combine(Application.dataPath, "GnarShredder/WaveLab/Tests/Fixtures", name + ".json");
            return RegressionScenario.Load(new TextAsset(File.ReadAllText(path)));
        }

        [Test]
        public void TingKirbyScalesToTheBasinDepthByFroude()
        {
            var reference = LoadFixture("ting-kirby-1994-spilling");
            var flume = FlumeScenario.Build(reference);

            Assert.That(flume.LengthScale, Is.EqualTo(17.5f).Within(1e-4f));
            Assert.That(flume.Settings.SwellHeight, Is.EqualTo(0.125f * 17.5f).Within(1e-3f));
            Assert.That(flume.Settings.SwellPeriod, Is.EqualTo(2f * Mathf.Sqrt(17.5f)).Within(1e-3f));
            Assert.That(flume.Bathymetry.DepthAt(0, 0), Is.EqualTo(7f).Within(1e-3f));

            // The breakpoint gauge at x = 6.4 m sits in 0.217 m of water in the
            // flume (0.4 - 6.4/35), 3.8 m in the pool.
            var breakIndex = System.Array.FindIndex(reference.gauges, gauge => gauge.name == "breakpoint");
            Assert.That(breakIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(reference.gauges[breakIndex].positionXZ.x, Is.EqualTo(6.4f).Within(1e-4f));
            var breakRow = flume.GaugeRows[breakIndex];
            Assert.That(flume.Bathymetry.DepthAt(0, breakRow), Is.EqualTo((0.4f - 6.4f / 35f) * 17.5f).Within(0.06f));
            Assert.That(flume.FixtureXAtRow(breakRow), Is.EqualTo(6.4f).Within(0.02f));

            // The first station is on the flat before the toe (x = -1.5 m): it
            // must land inside the grid, clear of the paddle row.
            Assert.That(reference.gauges[0].positionXZ.x, Is.LessThan(0f));
            Assert.That(flume.GaugeRows[0], Is.GreaterThan(16));
            Assert.That(flume.Bathymetry.DepthAt(0, flume.GaugeRows[0]), Is.EqualTo(7f).Within(1e-3f));
            for (var index = 1; index < flume.GaugeRows.Length; index++)
            {
                Assert.That(flume.GaugeRows[index], Is.GreaterThan(flume.GaugeRows[index - 1]));
            }
        }

        [Test]
        public void BeachProfilesRunOutToDrySandBeforeTheSponge()
        {
            foreach (var name in BeachFixtures)
            {
                var flume = FlumeScenario.Build(LoadFixture(name));
                var firstDryRow = -1;
                for (var row = 0; row < flume.Grid.Height; row++)
                {
                    if (flume.Bathymetry.DepthAt(0, row) <= BathymetryGenerator.MinimumDepth)
                    {
                        firstDryRow = row;
                        break;
                    }
                }

                Assert.That(firstDryRow, Is.GreaterThan(flume.GaugeRows[flume.GaugeRows.Length - 1]), name);
                Assert.That(firstDryRow, Is.LessThan(flume.SpongeStartRow), name);
            }
        }

        [Test]
        public void BarProfilesReturnToDeepWaterAndStayWetIntoTheSponge()
        {
            foreach (var name in BarFixtures)
            {
                var reference = LoadFixture(name);
                var flume = FlumeScenario.Build(reference);
                Assert.That(flume.LengthScale, Is.EqualTo(17.5f).Within(1e-4f), name);

                // Bar crest: 0.1 m in the flume, 1.75 m in the pool, from x = 12 to 14.
                var crestRow = flume.RowForFixtureX(13f);
                Assert.That(flume.Bathymetry.DepthAt(0, crestRow), Is.EqualTo(1.75f).Within(0.05f), name);
                Assert.That(flume.Bathymetry.DepthAt(0, flume.RowForFixtureX(17f)), Is.EqualTo(7f).Within(0.1f), name);

                // The last gauge is on the flat behind the bar with basin to
                // spare before the sponge, and nothing dries out.
                var lastGaugeRow = flume.GaugeRows[flume.GaugeRows.Length - 1];
                Assert.That(lastGaugeRow, Is.LessThan(flume.SpongeStartRow - 64), name);
                for (var row = 0; row < flume.Grid.Height; row++)
                {
                    Assert.That(flume.Bathymetry.DepthAt(0, row), Is.GreaterThan(1f), $"{name} row {row}");
                }
            }
        }

        [Test]
        public void GridCoversTheProfileAndDispatchesWholeThreadGroups()
        {
            foreach (var name in BeachFixtures)
            {
                var flume = FlumeScenario.Build(LoadFixture(name));
                Assert.That(flume.Grid.Height % 64, Is.EqualTo(0), name);
                Assert.That(flume.Grid.Width, Is.EqualTo(FlumeScenario.Width), name);
                var profileEnd = flume.Reference.bathymetryXZ[flume.Reference.bathymetryXZ.Length - 1].x;
                Assert.That(flume.RowForFixtureX(profileEnd), Is.LessThan(flume.SpongeStartRow), name);
                Assert.That(flume.FixtureXAtRow(0), Is.LessThan(flume.Reference.gauges[0].positionXZ.x), name);
            }
        }

        [Test]
        public void TransitTimeGrowsAlongTheBasin()
        {
            var flume = FlumeScenario.Build(LoadFixture("ting-kirby-1994-spilling"));
            var shallowSpeed = Mathf.Sqrt(9.81f * 7f);
            var row = flume.RowForFixtureX(0f);
            Assert.That(flume.TransitSeconds(row), Is.EqualTo(row * FlumeScenario.CellSize / shallowSpeed).Within(0.05f));
            Assert.That(flume.TransitSeconds(flume.GaugeRows[flume.GaugeRows.Length - 1]), Is.GreaterThan(flume.TransitSeconds(row)));
        }

        [Test]
        public void ProfileDepthInterpolatesAndExtrapolatesTheLastSlope()
        {
            var profile = new[] { new Vector2(0f, 0.8f), new Vector2(1f, 0.6f), new Vector2(3f, 0.2f) };
            Assert.That(FlumeScenario.ProfileDepth(profile, -1f), Is.EqualTo(0.8f));
            Assert.That(FlumeScenario.ProfileDepth(profile, 0.5f), Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(FlumeScenario.ProfileDepth(profile, 2f), Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(FlumeScenario.ProfileDepth(profile, 4f), Is.EqualTo(0f).Within(1e-5f));

            var flat = new[] { new Vector2(0f, 0.4f), new Vector2(6f, 0.4f), new Vector2(12f, 0.1f), new Vector2(17f, 0.4f), new Vector2(25f, 0.4f) };
            Assert.That(FlumeScenario.ProfileDepth(flat, 40f), Is.EqualTo(0.4f).Within(1e-5f));
        }

        [Test]
        public void ReferenceWaveHeightIsCrestToTrough()
        {
            var gauge = new RegressionScenario.Gauge { surfaceHeightSeries = new[] { 0f, 0.081f, 0f, -0.057f } };
            Assert.That(FlumeScenario.ReferenceWaveHeight(gauge), Is.EqualTo(0.138f).Within(1e-5f));
        }

        [Test]
        public void FixturesCarryRealProvenance()
        {
            foreach (var name in new[] { BeachFixtures[0], BeachFixtures[1], BarFixtures[0], BarFixtures[1] })
            {
                var reference = LoadFixture(name);
                Assert.That(reference.source.locator, Does.Contain("digitized").Or.Contain("Basilisk"), name);
                Assert.That(reference.source.digitizationUncertainty, Is.InRange(0.005f, 0.05f), name);
                foreach (var gauge in reference.gauges)
                {
                    Assert.That(FlumeScenario.ReferenceWaveHeight(gauge), Is.GreaterThan(0.01f), $"{name} {gauge.name}");
                }
            }
        }
    }
}
