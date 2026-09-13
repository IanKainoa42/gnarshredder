using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>What the water shader draws at one mesh vertex.</summary>
    public struct DrawnWaterSample
    {
        public Vector3 Position;

        public Vector3 Normal;

        /// <summary>Fold-damped surface gradient (d eta/dx, d eta/dz), before
        /// the face remap steepens it for shading.</summary>
        public Vector2 Gradient;
    }

    /// <summary>
    /// CPU copy of the water you see. WaterSurface.shader never draws the raw
    /// heightfield: its vertex stage nudges breaking crests forward, stands the
    /// face up under a lip and chops every vertex toward the crests, so the
    /// plateau edge on screen can sit tenths of a metre from the cell that owns
    /// it. The lip roots on the surface that is drawn, or the weld opens into a
    /// seam where the curl floats off (or sinks into) the water it grows out of.
    ///
    /// Samples the cache the way the GPU samples its textures -- texel centres
    /// at (i + 0.5) / width, clamped -- which is not how
    /// <see cref="WaveGridDescriptor.CellToWorld"/> lays cells out; the two part
    /// by up to half a cell toward the walls of the pool.
    ///
    /// Mirrors WaterSurface.shader's Vert and WaveSurfaceDisplacement.hlsl
    /// (WaveLipNudge, WaveChopOffset). Change one side, change the other.
    /// </summary>
    public readonly ref struct DrawnWaterField
    {
        private readonly WaveGridDescriptor _grid;
        private readonly ReadOnlySpan<Vector4> _hydrodynamics;
        private readonly ReadOnlySpan<Vector4> _breakers;
        private readonly ReadOnlySpan<float> _rollers;

        public DrawnWaterField(
            in WaveGridDescriptor grid,
            ReadOnlySpan<Vector4> hydrodynamics,
            ReadOnlySpan<Vector4> breakers,
            ReadOnlySpan<float> rollers)
        {
            _grid = grid;
            _hydrodynamics = hydrodynamics;
            _breakers = breakers;
            _rollers = rollers;
        }

        /// <summary>False for <c>default</c>: nothing to root on.</summary>
        public bool IsValid => _grid.Width >= 2 && _grid.Height >= 2 &&
                               _hydrodynamics.Length == _grid.CellCount &&
                               _breakers.Length == _grid.CellCount &&
                               _rollers.Length == _grid.CellCount;

        /// <summary>The drawn vertex whose undisplaced position is
        /// <paramref name="world"/> (x, z). The face arguments stand in for the
        /// face-column pixel over it (crest z, face length, remap strength) --
        /// the shader blends neighbouring columns, this takes one. The default
        /// leaves the face alone, which is exact anywhere behind a crest.</summary>
        public DrawnWaterSample Sample(
            Vector2 world,
            float faceCrestZ = 0f,
            float faceLength = 0f,
            float faceStrength = 0f)
        {
            var uv = UV(world);
            var fx = uv.x * _grid.Width - 0.5f;
            var fz = uv.y * _grid.Height - 0.5f;

            var eta = Hydro(fx, fz);
            var roller = 0.4f * Roller(fx, fz) + 0.15f * (
                Roller(fx + 1f, fz) + Roller(fx - 1f, fz) + Roller(fx, fz + 1f) + Roller(fx, fz - 1f));
            var left = Hydro(fx - 1f, fz) * 0.7f + Hydro(fx - 2f, fz) * 0.3f;
            var right = Hydro(fx + 1f, fz) * 0.7f + Hydro(fx + 2f, fz) * 0.3f;
            var back = Hydro(fx, fz - 1f) * 0.7f + Hydro(fx, fz - 2f) * 0.3f;
            var front = Hydro(fx, fz + 1f) * 0.7f + Hydro(fx, fz + 2f) * 0.3f;

            var position = new Vector3(
                _grid.Origin.x + uv.x * _grid.Size.x,
                eta,
                _grid.Origin.y + uv.y * _grid.Size.y);
            var breaker = Breaker(fx, fz);
            position += LipNudge(eta, breaker.x, new Vector2(breaker.z, breaker.w), roller);

            var remapWeight = 0f;
            var remapSlopeGain = 1f;
            if (faceStrength > 0.001f && faceLength > 0.05f)
            {
                var s = (position.z - faceCrestZ) / faceLength;
                if (s > 0f && s < 1f)
                {
                    var u = s * 2f;
                    var upper = s < 0.5f;
                    var g = upper ? 0.3f * u * u * u : 0.3f + 0.7f * (s - 0.5f) * 2f;
                    var dgds = upper ? 1.8f * u * u : 1.4f;
                    remapWeight = faceStrength;
                    position.z = Mathf.LerpUnclamped(position.z, faceCrestZ + faceLength * g, remapWeight);
                    remapSlopeGain = Mathf.LerpUnclamped(1f, 1f / Mathf.Max(dgds, 0.08f), remapWeight);
                }
            }

            // The shader's cell is extent / texture size, not the grid's cell.
            var cellWorld = new Vector2(_grid.Size.x / _grid.Width, _grid.Size.y / _grid.Height);
            var chop = ChopOffset(eta, left, right, back, front, cellWorld, remapWeight, out var gradient);
            position.x += chop.x;
            position.z += chop.y;

            var normalGradient = new Vector2(gradient.x, gradient.y * remapSlopeGain);
            var maxShadingSlope = Mathf.LerpUnclamped(1.8f, 6f, remapWeight);
            normalGradient *= Mathf.Min(1f, maxShadingSlope / Mathf.Max(normalGradient.magnitude, 1e-5f));
            return new DrawnWaterSample
            {
                Position = position,
                Normal = new Vector3(-normalGradient.x, 1f, -normalGradient.y).normalized,
                Gradient = gradient
            };
        }

        /// <summary>The heightfield under <paramref name="world"/>, sampled as the GPU samples it.</summary>
        public float RawEta(Vector2 world)
        {
            var uv = UV(world);
            return Hydro(uv.x * _grid.Width - 0.5f, uv.y * _grid.Height - 0.5f);
        }

        /// <summary>WaveSurfaceDisplacement.hlsl WaveLipNudge.</summary>
        public static Vector3 LipNudge(float eta, float breakerMask, Vector2 breakDirection, float roller)
        {
            var lip = breakerMask * HlslSmoothStep(0f, 0.06f, roller);
            var crestMask = Mathf.Clamp01(eta * 3f);
            var amount = lip * crestMask;
            return new Vector3(breakDirection.x * amount * 0.25f, amount * 0.1f, breakDirection.y * amount * 0.25f);
        }

        /// <summary>WaveSurfaceDisplacement.hlsl WaveChopOffset.</summary>
        public static Vector2 ChopOffset(
            float eta,
            float etaLeft,
            float etaRight,
            float etaBack,
            float etaFront,
            Vector2 cellWorld,
            float remapWeight,
            out Vector2 gradient)
        {
            gradient = new Vector2(
                (etaRight - etaLeft) / Mathf.Max(cellWorld.x * 2f, 0.001f),
                (etaFront - etaBack) / Mathf.Max(cellWorld.y * 2f, 0.001f));

            var chop = 4f * (1f - remapWeight);
            var d2x = Mathf.Abs(etaRight + etaLeft - 2f * eta) / Mathf.Max(cellWorld.x * cellWorld.x, 1e-4f);
            var d2z = Mathf.Abs(etaFront + etaBack - 2f * eta) / Mathf.Max(cellWorld.y * cellWorld.y, 1e-4f);
            var curvature = Mathf.Max(d2x, d2z);
            const float FoldLimit = 1.2f;
            var foldDamping = FoldLimit / (FoldLimit + chop * curvature);
            chop *= foldDamping;
            gradient *= foldDamping;

            var offset = gradient * (chop * Mathf.Clamp01(Mathf.Abs(eta) * 2f));
            var maxOffset = 0.5f * Mathf.Abs(eta);
            return offset * Mathf.Min(1f, maxOffset / Mathf.Max(offset.magnitude, 1e-4f));
        }

        /// <summary>HLSL smoothstep, which Mathf.SmoothStep is not.</summary>
        public static float HlslSmoothStep(float edge0, float edge1, float x)
        {
            var t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private Vector2 UV(Vector2 world)
        {
            return new Vector2(
                Mathf.Clamp01((world.x - _grid.Origin.x) / _grid.Size.x),
                Mathf.Clamp01((world.y - _grid.Origin.y) / _grid.Size.y));
        }

        private void Corners(float fx, float fz, out int x0, out int z0, out float tx, out float tz)
        {
            fx = Mathf.Clamp(fx, 0f, _grid.Width - 1f);
            fz = Mathf.Clamp(fz, 0f, _grid.Height - 1f);
            x0 = Mathf.Min((int)fx, _grid.Width - 2);
            z0 = Mathf.Min((int)fz, _grid.Height - 2);
            tx = fx - x0;
            tz = fz - z0;
        }

        private float Hydro(float fx, float fz)
        {
            Corners(fx, fz, out var x0, out var z0, out var tx, out var tz);
            var row = z0 * _grid.Width;
            var next = row + _grid.Width;
            return Mathf.Lerp(
                Mathf.Lerp(_hydrodynamics[row + x0].w, _hydrodynamics[row + x0 + 1].w, tx),
                Mathf.Lerp(_hydrodynamics[next + x0].w, _hydrodynamics[next + x0 + 1].w, tx),
                tz);
        }

        private float Roller(float fx, float fz)
        {
            Corners(fx, fz, out var x0, out var z0, out var tx, out var tz);
            var row = z0 * _grid.Width;
            var next = row + _grid.Width;
            return Mathf.Lerp(
                Mathf.Lerp(_rollers[row + x0], _rollers[row + x0 + 1], tx),
                Mathf.Lerp(_rollers[next + x0], _rollers[next + x0 + 1], tx),
                tz);
        }

        private Vector4 Breaker(float fx, float fz)
        {
            Corners(fx, fz, out var x0, out var z0, out var tx, out var tz);
            var row = z0 * _grid.Width;
            var next = row + _grid.Width;
            return Vector4.Lerp(
                Vector4.Lerp(_breakers[row + x0], _breakers[row + x0 + 1], tx),
                Vector4.Lerp(_breakers[next + x0], _breakers[next + x0 + 1], tx),
                tz);
        }
    }
}
