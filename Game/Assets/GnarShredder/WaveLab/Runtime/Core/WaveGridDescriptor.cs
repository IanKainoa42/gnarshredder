using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public readonly struct WaveGridDescriptor
    {
        public WaveGridDescriptor(int width, int height, Vector2 size)
        {
            if (width < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Wave grids require at least two cells in X.");
            }

            if (height < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Wave grids require at least two cells in Z.");
            }

            if (!IsFinitePositive(size.x) || !IsFinitePositive(size.y))
            {
                throw new ArgumentOutOfRangeException(nameof(size), "Wave grid dimensions must be finite and positive.");
            }

            Width = width;
            Height = height;
            Size = size;
            CellSize = new Vector2(size.x / (width - 1), size.y / (height - 1));
            Origin = size * -0.5f;
        }

        public int Width { get; }

        public int Height { get; }

        public Vector2 Size { get; }

        public Vector2 CellSize { get; }

        public Vector2 Origin { get; }

        public int CellCount => checked(Width * Height);

        public Vector2Int WorldToCell(Vector2 worldPosition)
        {
            var local = worldPosition - Origin;
            return new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(local.x / CellSize.x), 0, Width - 1),
                Mathf.Clamp(Mathf.RoundToInt(local.y / CellSize.y), 0, Height - 1));
        }

        public Vector2 CellToWorld(int x, int z)
        {
            if ((uint)x >= Width)
            {
                throw new ArgumentOutOfRangeException(nameof(x));
            }

            if ((uint)z >= Height)
            {
                throw new ArgumentOutOfRangeException(nameof(z));
            }

            return Origin + Vector2.Scale(new Vector2(x, z), CellSize);
        }

        public bool Contains(Vector2 worldPosition)
        {
            var maximum = Origin + Size;
            return worldPosition.x >= Origin.x && worldPosition.x <= maximum.x &&
                   worldPosition.y >= Origin.y && worldPosition.y <= maximum.y;
        }

        private static bool IsFinitePositive(float value)
        {
            return value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);
        }
    }
}
