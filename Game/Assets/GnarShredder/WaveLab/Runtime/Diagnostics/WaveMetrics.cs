using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public sealed class WaveMetrics
    {
        public long PublicTick { get; private set; }

        public int SubstepCount { get; private set; }

        public float FrameTimeMilliseconds { get; private set; }

        public float ClockRemainder { get; private set; }

        public SolverFault Fault { get; private set; }

        public float VolumeError { get; private set; }

        public void Record(GpuNearshoreSolver solver, SimulationClock clock, float frameTimeMilliseconds)
        {
            if (solver == null)
            {
                throw new ArgumentNullException(nameof(solver));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            PublicTick = solver.Tick;
            SubstepCount = solver.LastSubstepCount;
            FrameTimeMilliseconds = Mathf.Max(0f, frameTimeMilliseconds);
            ClockRemainder = clock.Remainder;
            Fault = solver.Fault;
            VolumeError = 0f;
        }

        public void Reset()
        {
            PublicTick = 0;
            SubstepCount = 0;
            FrameTimeMilliseconds = 0f;
            ClockRemainder = 0f;
            Fault = SolverFault.None;
            VolumeError = 0f;
        }
    }
}
