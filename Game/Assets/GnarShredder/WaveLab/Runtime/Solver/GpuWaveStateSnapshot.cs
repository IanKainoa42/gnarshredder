using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Everything the solver carries from one public tick to the next, copied
    /// GPU-to-GPU so a run can be rewound and re-stepped bit for bit. The wave
    /// maker is analytic in time and the dispersion scratch is rewritten every
    /// substep, so the state is four textures and three scalars: the
    /// hydrodynamic field, the breaker lifecycle and its history, the roller
    /// energy, and the tick, the CFL speed and the substep count that decide
    /// how the next tick is cut up. Same device, same sequence — the replay
    /// re-runs the wave instead of storing it.
    /// </summary>
    public sealed class GpuWaveStateSnapshot : IDisposable
    {
        private bool _disposed;

        public GpuWaveStateSnapshot(WaveGridDescriptor grid)
        {
            Grid = grid;
            State = Create(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Snapshot State");
            BreakerState = Create(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Snapshot Breaker State");
            BreakerHistory = Create(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Snapshot Breaker History");
            RollerEnergy = Create(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Snapshot Roller Energy");
        }

        public WaveGridDescriptor Grid { get; }

        public RenderTexture State { get; }

        public RenderTexture BreakerState { get; }

        public RenderTexture BreakerHistory { get; }

        public RenderTexture RollerEnergy { get; }

        /// <summary>False until the first capture; a restore from an empty
        /// snapshot would hand the solver uninitialised memory.</summary>
        public bool HasData { get; private set; }

        public long Tick { get; private set; }

        public float MaximumSpeed { get; private set; }

        public int LastSubstepCount { get; private set; }

        public bool IsDisposed => _disposed;

        internal void Capture(GpuWaveState state, long tick, float maximumSpeed, int lastSubstepCount)
        {
            ThrowIfDisposed();
            Graphics.CopyTexture(state.Current, State);
            Graphics.CopyTexture(state.BreakerState, BreakerState);
            Graphics.CopyTexture(state.BreakerHistory, BreakerHistory);
            Graphics.CopyTexture(state.RollerEnergy, RollerEnergy);
            Tick = tick;
            MaximumSpeed = maximumSpeed;
            LastSubstepCount = lastSubstepCount;
            HasData = true;
        }

        internal void RestoreInto(GpuWaveState state)
        {
            ThrowIfDisposed();
            if (!HasData)
            {
                throw new InvalidOperationException("Snapshot has never been captured.");
            }

            // Always land in buffer A: which of the pair is "current" is
            // bookkeeping, not state, and the caller selects A alongside.
            Graphics.CopyTexture(State, state.StateA);
            Graphics.CopyTexture(BreakerState, state.BreakerState);
            Graphics.CopyTexture(BreakerHistory, state.BreakerHistory);
            Graphics.CopyTexture(RollerEnergy, state.RollerEnergy);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Release(State);
            Release(BreakerState);
            Release(BreakerHistory);
            Release(RollerEnergy);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GpuWaveStateSnapshot));
            }
        }

        private static RenderTexture Create(int width, int height, GraphicsFormat format, string name)
        {
            var descriptor = new RenderTextureDescriptor(width, height)
            {
                graphicsFormat = format,
                depthBufferBits = 0,
                dimension = UnityEngine.Rendering.TextureDimension.Tex2D,
                enableRandomWrite = true,
                msaaSamples = 1,
                volumeDepth = 1,
                sRGB = false
            };
            var texture = new RenderTexture(descriptor) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            if (!texture.Create())
            {
                throw new InvalidOperationException($"Could not create GPU texture '{name}'.");
            }

            return texture;
        }

        private static void Release(RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(texture);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
