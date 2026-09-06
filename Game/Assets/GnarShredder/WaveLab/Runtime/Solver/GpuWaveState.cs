using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace GnarShredder.WaveLab
{
    public sealed class GpuWaveState : IDisposable
    {
        private bool _stateAIsCurrent = true;

        public GpuWaveState(WaveGridDescriptor grid)
        {
            Grid = grid;
            StateA = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Wave State A");
            StateB = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Wave State B");
            StateScratch = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Wave State Scratch");
            PublishedState = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Published Wave State");
            Bathymetry = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Bathymetry");
            FluxX = CreateTexture(grid.Width + 1, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Wave Flux X");
            FluxZ = CreateTexture(grid.Width, grid.Height + 1, GraphicsFormat.R32G32B32A32_SFloat, "Wave Flux Z");
            AccelerationRhs = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Dispersion RHS");
            AccelerationA = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Dispersion A");
            AccelerationB = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Dispersion B");
            AccelerationSweep = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Dispersion Sweep");
            AccelerationSweep2 = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Dispersion Sweep 2");
            BreakerState = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Breaker State");
            BreakerHistory = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Breaker History");
            BreakerStateScratch = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Breaker State Scratch");
            BreakerHistoryScratch = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Breaker History Scratch");
            BreakerCandidateA = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Breaker Candidate A");
            BreakerCandidateB = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Breaker Candidate B");
            RollerEnergy = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Roller Energy");
            RollerScratch = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32_SFloat, "Roller Scratch");
            CrestState = CreateTexture(grid.Width, grid.Height, GraphicsFormat.R32G32B32A32_SFloat, "Crest State");
            FaultBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 4, sizeof(uint));
            FaultBuffer.name = "Wave Solver Fault";
        }

        public WaveGridDescriptor Grid { get; }

        public RenderTexture StateA { get; }

        public RenderTexture StateB { get; }

        /// <summary>Second Heun stage; never Current or Next.</summary>
        public RenderTexture StateScratch { get; }

        public RenderTexture Current => _stateAIsCurrent ? StateA : StateB;

        public RenderTexture Next => _stateAIsCurrent ? StateB : StateA;

        public RenderTexture PublishedState { get; }

        public RenderTexture Bathymetry { get; }

        public RenderTexture FluxX { get; }

        public RenderTexture FluxZ { get; }

        public RenderTexture AccelerationRhs { get; }

        public RenderTexture AccelerationA { get; }

        public RenderTexture AccelerationB { get; }

        public RenderTexture AccelerationSweep { get; }

        public RenderTexture AccelerationSweep2 { get; }

        public RenderTexture BreakerState { get; }

        public RenderTexture BreakerHistory { get; }

        public RenderTexture BreakerStateScratch { get; }

        public RenderTexture BreakerHistoryScratch { get; }

        public RenderTexture BreakerCandidateA { get; }

        public RenderTexture BreakerCandidateB { get; }

        public RenderTexture RollerEnergy { get; }

        public RenderTexture RollerScratch { get; }

        public RenderTexture CrestState { get; }

        public GraphicsBuffer FaultBuffer { get; }

        public void Swap()
        {
            _stateAIsCurrent = !_stateAIsCurrent;
        }

        public void SelectStateA()
        {
            _stateAIsCurrent = true;
        }

        public WaveFieldSnapshot Snapshot(long tick)
        {
            return new WaveFieldSnapshot(
                tick,
                PublishedState,
                Bathymetry,
                BreakerState,
                RollerEnergy,
                CrestState,
                FaultBuffer);
        }

        public void Dispose()
        {
            ReleaseTexture(StateA);
            ReleaseTexture(StateB);
            ReleaseTexture(StateScratch);
            ReleaseTexture(PublishedState);
            ReleaseTexture(Bathymetry);
            ReleaseTexture(FluxX);
            ReleaseTexture(FluxZ);
            ReleaseTexture(AccelerationRhs);
            ReleaseTexture(AccelerationA);
            ReleaseTexture(AccelerationB);
            ReleaseTexture(AccelerationSweep);
            ReleaseTexture(AccelerationSweep2);
            ReleaseTexture(BreakerState);
            ReleaseTexture(BreakerHistory);
            ReleaseTexture(BreakerStateScratch);
            ReleaseTexture(BreakerHistoryScratch);
            ReleaseTexture(BreakerCandidateA);
            ReleaseTexture(BreakerCandidateB);
            ReleaseTexture(RollerEnergy);
            ReleaseTexture(RollerScratch);
            ReleaseTexture(CrestState);
            FaultBuffer.Dispose();
        }

        private static RenderTexture CreateTexture(int width, int height, GraphicsFormat format, string name)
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

            var texture = new RenderTexture(descriptor)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!texture.Create())
            {
                throw new InvalidOperationException($"Could not create GPU texture '{name}'.");
            }

            return texture;
        }

        private static void ReleaseTexture(RenderTexture texture)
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
