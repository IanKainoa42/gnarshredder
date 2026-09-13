using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Feeds the crest-sheet system from the cached wave field: scans for
    /// Active/Collapsing breaker cells with steep front faces and emits lip
    /// particles there. Reads sim state only; writes nothing back.
    /// </summary>
    public static class CrestSheetDriver
    {
        public const int Stride = 2;
        public const int MaxEmitsPerStep = 128;

        public static int EmitFromCache(CrestSheetSystem sheets, WaveFieldCache cache, WaveGridDescriptor grid, int maxEmits = MaxEmitsPerStep)
        {
            if (sheets == null || cache == null || !cache.HasData)
            {
                return 0;
            }

            var emitted = 0;
            var breakers = cache.Breakers;
            for (var z = 0; z < grid.Height && emitted < maxEmits; z += Stride)
            {
                var row = z * grid.Width;
                for (var x = 0; x < grid.Width && emitted < maxEmits; x += Stride)
                {
                    // Reject on the raw breaker cell first. Sampling every
                    // scanned cell and then throwing 99% of them away on the
                    // phase cost 18 of the 29 ms the frame spent after the
                    // solver — one Vector4 read decides it instead.
                    var phase = WaveFieldCache.DecodePhase(breakers[row + x]);
                    if (phase != BreakerPhase.Active && phase != BreakerPhase.Collapsing)
                    {
                        continue;
                    }

                    var world = grid.CellToWorld(x, z);
                    var sample = cache.Sample(world);
                    if (!sample.IsValid)
                    {
                        continue;
                    }

                    // The classifier already validated onset slope on sharp GPU data
                    // when it flagged the cell; the cache's central-difference slope is
                    // smoothed well below that, so it only filters weak edges here.
                    var horizontal = new Vector2(sample.SurfaceNormal.x, sample.SurfaceNormal.z).magnitude;
                    var slope = horizontal / Mathf.Max(1e-4f, sample.SurfaceNormal.y);
                    if (sample.RollerEnergy < 0.005f && slope < 0.1f)
                    {
                        continue;
                    }

                    var front = new CrestFrontSample(
                        new Vector3(world.x, sample.SurfaceHeight, world.y),
                        new Vector3(sample.HorizontalVelocity.x, 0f, sample.HorizontalVelocity.y),
                        sample.BreakerDirection,
                        sample.Depth,
                        Mathf.Max(slope, CrestSheetSystem.EmitSlope),
                        sample.RollerEnergy);
                    emitted += sheets.TryEmit(front) ? 1 : 0;
                }
            }

            return emitted;
        }
    }
}
