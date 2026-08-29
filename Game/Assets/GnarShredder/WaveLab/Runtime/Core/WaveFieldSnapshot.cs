using UnityEngine;

namespace GnarShredder.WaveLab
{
    public readonly struct WaveFieldSnapshot
    {
        public WaveFieldSnapshot(
            long tick,
            RenderTexture hydrodynamics,
            RenderTexture bathymetry,
            RenderTexture breakerState,
            RenderTexture rollerEnergy,
            RenderTexture crestState,
            GraphicsBuffer faultBuffer)
        {
            Tick = tick;
            Hydrodynamics = hydrodynamics;
            Bathymetry = bathymetry;
            BreakerState = breakerState;
            RollerEnergy = rollerEnergy;
            CrestState = crestState;
            FaultBuffer = faultBuffer;
        }

        public long Tick { get; }

        public RenderTexture Hydrodynamics { get; }

        public RenderTexture Bathymetry { get; }

        public RenderTexture BreakerState { get; }

        public RenderTexture RollerEnergy { get; }

        public RenderTexture CrestState { get; }

        public GraphicsBuffer FaultBuffer { get; }

        public bool IsValid => Hydrodynamics != null && Bathymetry != null;
    }
}
