using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Lays a published wave-flume case out on a solver grid. Laboratory
    /// fixtures (0.4 m of water, 0.1 m waves) are Froude-scaled up to the
    /// pool's basin depth: the shallow-water and Boussinesq equations carry no
    /// intrinsic length scale, so H/d, kh, the surf-similarity parameter and
    /// the break location survive the scaling exactly while the solver runs at
    /// the cell size and time step it ships with. Compare simulated lengths
    /// back in fixture units through <see cref="LengthScale"/>.
    /// </summary>
    public sealed class FlumeScenario
    {
        /// <summary>Basin depth the presets start from; fixtures scale up to it.</summary>
        public const float TargetOffshoreDepth = 7f;

        /// <summary>Production resolution: 60 m across 192 cells.</summary>
        public const float CellSize = 0.3125f;

        public const int Width = 32;

        /// <summary>Flat water between the paddle row and the most seaward
        /// fixture point (profile start or gauge), so the paddle's evanescent
        /// field has settled before the first measurement. The near field
        /// decays as e^-kx, so this has to be measured in wavelengths, not
        /// metres: the scaled trains run 69-83 pool m, and the old 20 m was
        /// 0.24-0.29 of a wavelength — only 84% decayed, which put Hansen &
        /// Svendsen's incident wave +11% at the toe against the +3% the same
        /// paddle measures in an infinite flat basin (2026-09-09). 140 m is
        /// 1.7-2.0 wavelengths, e^-kx below 3e-5.</summary>
        public const float LeadInMetres = 140f;

        /// <summary>Basin past the end of the digitized profile: run-up room
        /// for a beach, or an absorbing reach for a profile that returns to
        /// deep water, ahead of the solver's sponge rows.</summary>
        public const float TailMetres = 40f;

        /// <summary>Shoreward rows the solver damps — pass it to the solver
        /// as its sponge length. 60 m, about one wavelength of the scaled
        /// trains: the app's 16-cell (5 m) sponge kills momentum faster than
        /// mass can leave, so a profile that stays wet to the far wall
        /// (Beji–Battjes) piles water there — 4 a measured against 1.0 a with
        /// 192 rows, 2026-09-03.</summary>
        public const int SpongeRows = 192;

        /// <summary>Row counts are padded to this so every scenario dispatches
        /// whole thread groups.</summary>
        private const int RowGranularity = 64;

        private FlumeScenario(
            RegressionScenario reference,
            float lengthScale,
            float originMetres,
            WaveGridDescriptor grid,
            BathymetryField bathymetry,
            WaveSimulationSettings settings,
            int[] gaugeRows)
        {
            Reference = reference;
            LengthScale = lengthScale;
            OriginMetres = originMetres;
            Grid = grid;
            Bathymetry = bathymetry;
            Settings = settings;
            GaugeRows = gaugeRows;
        }

        public RegressionScenario Reference { get; }

        /// <summary>Pool metres per fixture metre.</summary>
        public float LengthScale { get; }

        /// <summary>Pool seconds per fixture second (Froude: sqrt of length).</summary>
        public float TimeScale => Mathf.Sqrt(LengthScale);

        /// <summary>Pool distance from the paddle row to fixture x = 0.</summary>
        public float OriginMetres { get; }

        public WaveGridDescriptor Grid { get; }

        public BathymetryField Bathymetry { get; }

        public WaveSimulationSettings Settings { get; }

        /// <summary>Grid row of each fixture gauge, in fixture order.</summary>
        public int[] GaugeRows { get; }

        /// <summary>Fixture-unit length of the digitized profile.</summary>
        public float ProfileLength =>
            Reference.bathymetryXZ[Reference.bathymetryXZ.Length - 1].x - Reference.bathymetryXZ[0].x;

        /// <summary>First row of the solver's sponge.</summary>
        public int SpongeStartRow => Grid.Height - SpongeRows;

        public static FlumeScenario Build(RegressionScenario reference)
        {
            RegressionScenario.Validate(reference);
            var scale = TargetOffshoreDepth / reference.stillWaterDepth;

            // Fixtures may put gauges seaward of the digitized profile (Ting &
            // Kirby's first stations sit on the flat before the toe); the
            // lead-in is measured from whichever comes first.
            var seaward = reference.bathymetryXZ[0].x;
            foreach (var gauge in reference.gauges)
            {
                seaward = Mathf.Min(seaward, gauge.positionXZ.x);
            }

            var origin = LeadInMetres - Mathf.Min(0f, seaward) * scale;
            var profileEnd = reference.bathymetryXZ[reference.bathymetryXZ.Length - 1].x;
            var length = origin + profileEnd * scale + TailMetres + SpongeRows * CellSize;
            var rows = Mathf.CeilToInt(length / CellSize);
            var height = (rows + RowGranularity - 1) / RowGranularity * RowGranularity;
            var grid = new WaveGridDescriptor(
                Width,
                height,
                new Vector2((Width - 1) * CellSize, (height - 1) * CellSize));

            var depths = new float[grid.CellCount];
            for (var row = 0; row < height; row++)
            {
                var depth = DepthAtRow(reference, scale, origin, row);
                for (var x = 0; x < Width; x++)
                {
                    depths[row * Width + x] = depth;
                }
            }

            // Regular waves: the paddle is built continuous (WaveMaker's
            // continuous flag), so the group interval here is never reached.
            var settings = new WaveSimulationSettings(
                reference.incidentWaveHeight * scale,
                reference.incidentWavePeriod * Mathf.Sqrt(scale),
                0f,
                0f,
                WaveSimulationSettings.MaximumGroupInterval).Validated();
            var gaugeRows = new int[reference.gauges.Length];
            for (var index = 0; index < gaugeRows.Length; index++)
            {
                gaugeRows[index] = RowForFixtureX(reference.gauges[index].positionXZ.x, scale, origin, height);
            }

            return new FlumeScenario(reference, scale, origin, grid, new BathymetryField(grid, depths), settings, gaugeRows);
        }

        public int RowForFixtureX(float fixtureX)
        {
            return RowForFixtureX(fixtureX, LengthScale, OriginMetres, Grid.Height);
        }

        public float FixtureXAtRow(int row)
        {
            return (row * CellSize - OriginMetres) / LengthScale;
        }

        /// <summary>
        /// Shallow-water transit time from the paddle to a row along the
        /// centre column — the least time a wave front needs to get there, so
        /// tests know how long to run before a gauge sees steady waves.
        /// </summary>
        public float TransitSeconds(int row)
        {
            var seconds = 0f;
            var column = Width / 2;
            for (var index = 0; index < row && index < Grid.Height; index++)
            {
                var depth = Mathf.Max(Bathymetry.DepthAt(column, index), 0.5f);
                seconds += CellSize / Mathf.Sqrt(9.81f * depth);
            }

            return seconds;
        }

        /// <summary>Crest-to-trough height of a digitized gauge series.</summary>
        public static float ReferenceWaveHeight(RegressionScenario.Gauge gauge)
        {
            var minimum = float.PositiveInfinity;
            var maximum = float.NegativeInfinity;
            foreach (var sample in gauge.surfaceHeightSeries)
            {
                minimum = Mathf.Min(minimum, sample);
                maximum = Mathf.Max(maximum, sample);
            }

            return maximum - minimum;
        }

        /// <summary>Still depth in pool metres at a grid row.</summary>
        public static float DepthAtRow(RegressionScenario reference, float scale, float originMetres, int row)
        {
            var fixtureX = (row * CellSize - originMetres) / scale;
            return Mathf.Max(BathymetryGenerator.MinimumDepth, ProfileDepth(reference.bathymetryXZ, fixtureX) * scale);
        }

        /// <summary>
        /// Piecewise-linear depth along the digitized profile: flat seaward of
        /// the first point, and the last segment's slope carried on past the
        /// end — a beach keeps rising to dry sand, a profile that ends on the
        /// flat stays flat for the sponge to absorb.
        /// </summary>
        public static float ProfileDepth(Vector2[] profile, float x)
        {
            if (profile == null || profile.Length < 2)
            {
                throw new ArgumentException("A profile needs at least two points.", nameof(profile));
            }

            if (x <= profile[0].x)
            {
                return profile[0].y;
            }

            for (var index = 1; index < profile.Length; index++)
            {
                if (x <= profile[index].x)
                {
                    var t = Mathf.InverseLerp(profile[index - 1].x, profile[index].x, x);
                    return Mathf.Lerp(profile[index - 1].y, profile[index].y, t);
                }
            }

            var last = profile[profile.Length - 1];
            var previous = profile[profile.Length - 2];
            var slope = (last.y - previous.y) / (last.x - previous.x);
            return last.y + slope * (x - last.x);
        }

        private static int RowForFixtureX(float fixtureX, float scale, float originMetres, int height)
        {
            return Mathf.Clamp(Mathf.RoundToInt((originMetres + fixtureX * scale) / CellSize), 0, height - 1);
        }
    }
}
