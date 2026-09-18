using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public static class BathymetryGenerator
    {
        public const float MinimumDepth = 0.02f;

        public static BathymetryField Generate(BathymetryPresetKind kind, WaveGridDescriptor grid)
        {
            return Generate(kind, grid, 1f);
        }

        /// <summary>Builds the preset with the reef scaled for the swell it has
        /// to break. Only the reef responds: the beach and point presets are
        /// fixed test geometry.</summary>
        public static BathymetryField Generate(BathymetryPresetKind kind, WaveGridDescriptor grid, float reefScale)
        {
            if (!Enum.IsDefined(typeof(BathymetryPresetKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }

            var depths = new float[grid.CellCount];
            for (var z = 0; z < grid.Height; z++)
            {
                var normalizedZ = z / (float)(grid.Height - 1);
                for (var x = 0; x < grid.Width; x++)
                {
                    var normalizedX = x / (float)(grid.Width - 1) * 2f - 1f;
                    depths[z * grid.Width + x] = DepthFor(kind, normalizedX, normalizedZ, reefScale);
                }
            }

            return new BathymetryField(grid, depths);
        }

        private static float DepthFor(BathymetryPresetKind kind, float x, float z, float reefScale)
        {
            switch (kind)
            {
                case BathymetryPresetKind.BeachBreak:
                    return BeachBreakDepth(x, z);
                case BathymetryPresetKind.RightPoint:
                    return PointBreakDepth(x, z);
                case BathymetryPresetKind.LeftPoint:
                    return PointBreakDepth(-x, z);
                case BathymetryPresetKind.Teahupoo:
                    return TeahupooDepth(x, z);
                case BathymetryPresetKind.Mavericks:
                    return MavericksDepth(x, z);
                case BathymetryPresetKind.Nazare:
                    return NazareDepth(x, z);
                case BathymetryPresetKind.Reef:
                    return ReefDepth(x, z, reefScale);
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static float BeachBreakDepth(float x, float z)
        {
            var centerBar = Gaussian(z, 0.62f, 0.07f);
            var alongshoreBar = 0.35f + 0.65f * Gaussian(x, 0f, 0.45f);
            var sandbar = 1.2f * centerBar * alongshoreBar;

            var channelBand = Gaussian(z, 0.62f, 0.12f);
            var channels = 1.35f * channelBand *
                           (Gaussian(x, -0.68f, 0.09f) + Gaussian(x, 0.68f, 0.09f));

            return Mathf.Max(MinimumDepth, BaseBeachDepth(z) - sandbar + channels);
        }

        private static float PointBreakDepth(float x, float z)
        {
            var contourShift = 0.32f * SmoothStep(-0.9f, 0.8f, x);
            var shoreAnchoredShift = contourShift * Mathf.Sin(Mathf.PI * z);
            var warpedZ = Mathf.Clamp01(z - shoreAnchoredShift);
            return BaseBeachDepth(warpedZ);
        }

        /// <summary>Offshore depth of every preset; the wave maker is tuned to it.</summary>
        public const float OffshoreDepth = 7f;

        /// <summary>Reef flat depth. The 2.2 m swell shoals to ~2.7 m at the
        /// ledge; on 3 m that is H/d 0.9, so the bore decays and the wave
        /// re-forms across the flat. The 1.5 m shelf this replaces (H/d 1.5)
        /// kept the whole flat in whitewater: measured 2026-09-03 with the
        /// ledge slope held, bore covered 18% of the shelf against 1.7%
        /// here, while the ledge still plunged (1959 → 1138 breaking cells
        /// per sample).</summary>
        public const float ReefShelfDepth = 3f;

        /// <summary>Normalized z where the ledge starts on the shallow (-x)
        /// side: 48 m into the 150 m pool. The reef constants are normalized,
        /// so they were rescaled when the pool grew from 60 x 120 m to
        /// 120 x 150 m (2026-09-04) to keep every metre the same.</summary>
        public const float ReefLedgeStart = 0.32f;

        /// <summary>Normalized length of the ledge: 4 m over 18 m of a 150 m
        /// pool is a 1:4.5 mean slope. With a 2.2 m, 6.5 s swell that is an
        /// Iribarren number near 1.2 — squarely plunging, where the 1:10 beach
        /// of the point presets sits at 0.5 on the spilling boundary.</summary>
        public const float ReefLedgeLength = 0.12f;

        /// <summary>How far shoreward the ledge slides across the pool, -x to
        /// +x. The break point walks along the ledge at roughly the wave
        /// celerity times width/shift — 62 m over the 120 m width, about
        /// 1.9 c or 8 m/s — so the barrel peels rather than closing out. The
        /// 60 m pool used 31 m for the same ratio; the ride is twice as long.</summary>
        public const float ReefPeelShift = 0.415f;

        /// <summary>Normalized z where the shelf climbs to the shore (132 m).
        /// Fixed across x so every column still dries at the beach.</summary>
        public const float ReefBeachStart = 0.88f;

        /// <summary>Swell the reef is drawn for. At this height the scale is
        /// exactly 1 and the reef is the same 7 m / 3 m ledge the look was
        /// signed off on -- every change below only shows up on bigger swells.</summary>
        public const float ReferenceSwell = 2.2f;

        /// <summary>Ceiling on the reef scale, reached at a 4.4 m swell.
        /// Depth sets the wave speed, so a deeper basin costs CFL substeps --
        /// measured 3 at the reference reef and 5 here, well under the 16 the
        /// solver faults at. 2.3x (uncapped at 5 m) was measured too: it buys
        /// 2% more face and loses 16% of the lip columns, because the ledge has
        /// walked so far offshore that the peel runs out of shelf.</summary>
        public const float MaxReefScale = 2f;

        /// <summary>How far offshore the ledge walks per unit of scale. The
        /// ledge grows with the scale to hold its 1:4.5 slope, and without
        /// this the far end of the peel would run into the beach.</summary>
        public const float ReefLedgeStartShift = 0.16f;

        /// <summary>Depth multiplier for a swell: breaking is depth limited at
        /// H ~ 0.78 d, so a 5 m swell on a 3 m shelf cannot throw a face
        /// taller than a 3 m swell does -- it just breaks further out. Scaling
        /// the reef with the swell is what makes a bigger swell a bigger wave
        /// rather than the same wave in a wider band of whitewater.</summary>
        public static float ReefScaleFor(float swellHeight)
        {
            return Mathf.Clamp(swellHeight / ReferenceSwell, 1f, MaxReefScale);
        }

        private static float ReefDepth(float x, float z, float scale)
        {
            scale = Mathf.Clamp(scale, 1f, MaxReefScale);
            var extra = scale - 1f;
            var ledgeStart = ReefLedgeStart - ReefLedgeStartShift * extra +
                             ReefPeelShift * SmoothStep(-0.95f, 0.95f, x);
            var ledgeLength = ReefLedgeLength * scale;
            var ledge = SmoothStep(ledgeStart, ledgeStart + ledgeLength, z);
            var depth = Mathf.Lerp(OffshoreDepth * scale, ReefShelfDepth * scale, ledge);

            var beach = Mathf.Clamp01((z - ReefBeachStart) / (0.98f - ReefBeachStart));
            depth = Mathf.Lerp(depth, MinimumDepth, beach);
            return Mathf.Max(MinimumDepth, depth);
        }

        /// <summary>Nearshore crop, not the full offshore reef wall. Fixed depths
        /// in metres: changing the swell must never reshape a named break.</summary>
        public const float TeahupooOffshoreDepth = 18f;
        public const float TeahupooShelfDepth = 2.8f;

        public const float MavericksOffshoreDepth = 16f;
        public const float MavericksShelfDepth = 3.5f;

        public const float NazareOffshoreDepth = 20f;
        public const float NazareShelfDepth = 3.0f;

        public static bool IsLocationPreset(BathymetryPresetKind kind)
        {
            return kind == BathymetryPresetKind.Teahupoo
                || kind == BathymetryPresetKind.Mavericks
                || kind == BathymetryPresetKind.Nazare;
        }

        public static float OffshoreDepthFor(BathymetryPresetKind kind, float reefScale = 1f)
        {
            return kind == BathymetryPresetKind.Mavericks ? MavericksOffshoreDepth
                : kind == BathymetryPresetKind.Nazare ? NazareOffshoreDepth
                : kind == BathymetryPresetKind.Teahupoo ? TeahupooOffshoreDepth
                : OffshoreDepth * (kind == BathymetryPresetKind.Reef
                    ? Mathf.Clamp(reefScale, 1f, MaxReefScale) : 1f);
        }

        /// <summary>Exploration conditions, not a reconstruction of a measured event.</summary>
        public static WaveSimulationSettings TeahupooConditions =>
            new WaveSimulationSettings(3.5f, 16f, 0f, 0.4f, 48f);

        public static WaveSimulationSettings MavericksConditions =>
            new WaveSimulationSettings(3.6f, 16f, 8f, 0.3f, 48f);

        public static WaveSimulationSettings NazareConditions =>
            new WaveSimulationSettings(4.2f, 18f, -10f, 0.5f, 54f);

        public static bool TryLocationConditions(BathymetryPresetKind kind, out WaveSimulationSettings settings)
        {
            switch (kind)
            {
                case BathymetryPresetKind.Teahupoo:
                    settings = TeahupooConditions;
                    return true;
                case BathymetryPresetKind.Mavericks:
                    settings = MavericksConditions;
                    return true;
                case BathymetryPresetKind.Nazare:
                    settings = NazareConditions;
                    return true;
                default:
                    settings = default;
                    return false;
            }
        }

        private static float TeahupooDepth(float x, float z)
        {
            // 120 x 150 m lab crop. The ledge reaches the +x peak first,
            // then walks toward -x and the pass: a left-breaking wave.
            var ledgeStart = 0.24f + 0.42f * SmoothStep(-0.65f, 0.85f, -x);
            var ledge = SmoothStep(ledgeStart, ledgeStart + 0.22f, z);
            var depth = Mathf.Lerp(TeahupooOffshoreDepth, TeahupooShelfDepth, ledge);
            // A deep pass on the -x flank interrupts the shallow reef flat.
            // Blend only after the approach so the forcing boundary stays uniform,
            // and taper inshore so unbroken deep-water swell does not shoot into the shore wall.
            var passX = 1f - SmoothStep(-0.85f, -0.50f, x);
            var passZ = 1f - SmoothStep(0.81f, 0.88f, z);
            var pass = passX * passZ;
            depth = Mathf.Lerp(depth, Mathf.Max(depth, 9f), pass);
            // Absorbing shore closure: gradual beach ramp shoaling both shelf and
            // pass up to the dry boundary to prevent reflective backwash.
            var beach = Mathf.Clamp01((z - 0.84f) / (0.98f - 0.84f));
            return Mathf.Max(MinimumDepth, Mathf.Lerp(depth, MinimumDepth, beach));
        }

        private static float MavericksDepth(float x, float z)
        {
            // Fixed reef ramp: western peak shoals first, then peels toward +X.
            var start = 0.23f + 0.32f * SmoothStep(-0.80f, 0.85f, x);
            var ledge = SmoothStep(start, start + 0.22f, z);
            var depth = Mathf.Lerp(MavericksOffshoreDepth, MavericksShelfDepth, ledge);

            // Deeper shoulder/channel on the +X flank so the right-hander tapers and peels cleanly.
            var channelX = SmoothStep(0.45f, 0.90f, x);
            var channelZ = SmoothStep(0.25f, 0.65f, z) * (1f - SmoothStep(0.80f, 0.88f, z));
            var channel = channelX * channelZ;
            depth = Mathf.Lerp(depth, Mathf.Max(depth, 8f), channel);

            // Absorbing shore closure: gradual beach ramp shoaling both shelf and channel to dry boundary.
            var beach = Mathf.Clamp01((z - 0.84f) / (0.98f - 0.84f));
            return Mathf.Max(MinimumDepth, Mathf.Lerp(depth, MinimumDepth, beach));
        }

        private static float NazareDepth(float x, float z)
        {
            // Shelf shoals from 20 m offshore down to 3.0 m sandbank.
            var shelf = Mathf.Lerp(NazareOffshoreDepth, NazareShelfDepth, SmoothStep(0.20f, 0.65f, z));

            // Nazaré canyon: deep gorge cutting toward the beach.
            var axis = 0.35f - 0.25f * z;
            var canyon = Gaussian(x, axis, 0.22f) * (1f - SmoothStep(0.65f, 0.83f, z));
            var depth = Mathf.Lerp(shelf, NazareOffshoreDepth, canyon);

            // Absorbing shore closure: gradual beach ramp shoaling to dry boundary.
            var beach = Mathf.Clamp01((z - 0.84f) / (0.98f - 0.84f));
            return Mathf.Max(MinimumDepth, Mathf.Lerp(depth, MinimumDepth, beach));
        }

        private static float BaseBeachDepth(float z)
        {
            return Mathf.Max(MinimumDepth, 7f * (1f - SmoothStep(0.08f, 0.98f, z)));
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            var t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Gaussian(float value, float center, float sigma)
        {
            var normalized = (value - center) / sigma;
            return Mathf.Exp(-0.5f * normalized * normalized);
        }
    }
}
