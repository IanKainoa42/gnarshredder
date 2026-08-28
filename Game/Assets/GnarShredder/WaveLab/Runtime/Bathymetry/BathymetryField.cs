using System;

namespace GnarShredder.WaveLab
{
    public sealed class BathymetryField
    {
        private readonly float[] _depths;

        public BathymetryField(WaveGridDescriptor grid, float[] depths)
        {
            if (depths == null)
            {
                throw new ArgumentNullException(nameof(depths));
            }

            if (depths.Length != grid.CellCount)
            {
                throw new ArgumentException("Depth count must match the wave grid.", nameof(depths));
            }

            for (var index = 0; index < depths.Length; index++)
            {
                if (depths[index] < 0f || float.IsNaN(depths[index]) || float.IsInfinity(depths[index]))
                {
                    throw new ArgumentException("Depths must be finite and non-negative.", nameof(depths));
                }
            }

            Grid = grid;
            _depths = (float[])depths.Clone();
        }

        public WaveGridDescriptor Grid { get; }

        public float DepthAt(int x, int z)
        {
            if ((uint)x >= (uint)Grid.Width)
            {
                throw new ArgumentOutOfRangeException(nameof(x));
            }

            if ((uint)z >= (uint)Grid.Height)
            {
                throw new ArgumentOutOfRangeException(nameof(z));
            }

            return _depths[z * Grid.Width + x];
        }

        public float[] CopyDepths()
        {
            return (float[])_depths.Clone();
        }
    }
}
