using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public static class BathymetryGenerator
    {
        public const float MinimumDepth = 0.02f;

        public static BathymetryField Generate(BathymetryPresetKind kind, WaveGridDescriptor grid)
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
                    depths[z * grid.Width + x] = DepthFor(kind, normalizedX, normalizedZ);
                }
            }

            return new BathymetryField(grid, depths);
        }

        private static float DepthFor(BathymetryPresetKind kind, float x, float z)
        {
            switch (kind)
            {
                case BathymetryPresetKind.BeachBreak:
                    return BeachBreakDepth(x, z);
                case BathymetryPresetKind.RightPoint:
                    return PointBreakDepth(x, z);
                case BathymetryPresetKind.LeftPoint:
                    return PointBreakDepth(-x, z);
                case BathymetryPresetKind.Reef:
                    return ReefDepth(x, z);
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

        /// <summary>Reef flat depth: bores run over it into the beach.</summary>
        public const float ReefShelfDepth = 1.5f;

        /// <summary>Normalized z where the ledge starts on the shallow (-x) side.</summary>
        public const float ReefLedgeStart = 0.40f;

        /// <summary>Normalized length of the ledge: 5.5 m over 24 m of a 120 m
        /// pool is a 1:4.4 mean slope. With a 2.2 m, 6.5 s swell that is an
        /// Iribarren number near 1.3 — squarely plunging, where the 1:10 beach
        /// of the point presets sits at 0.5 on the spilling boundary.</summary>
        public const float ReefLedgeLength = 0.20f;

        /// <summary>How far shoreward the ledge slides across the pool, -x to
        /// +x. The break point walks along the ledge at roughly the wave
        /// celerity times width/shift — about 8 m/s here — so the barrel
        /// peels rather than closing out.</summary>
        public const float ReefPeelShift = 0.26f;

        /// <summary>Normalized z where the shelf climbs to the shore. Fixed
        /// across x so every column still dries at the beach.</summary>
        public const float ReefBeachStart = 0.86f;

        private static float ReefDepth(float x, float z)
        {
            var ledgeStart = ReefLedgeStart + ReefPeelShift * SmoothStep(-0.95f, 0.95f, x);
            var ledge = SmoothStep(ledgeStart, ledgeStart + ReefLedgeLength, z);
            var depth = Mathf.Lerp(OffshoreDepth, ReefShelfDepth, ledge);

            var beach = Mathf.Clamp01((z - ReefBeachStart) / (0.98f - ReefBeachStart));
            depth = Mathf.Lerp(depth, MinimumDepth, beach);
            return Mathf.Max(MinimumDepth, depth);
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
