using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public sealed class WaveMetrics
    {
        public long PublicTick { get; private set; }

        public int SubstepCount { get; private set; }

        /// <summary>Wall time of this frame's solver ticks.</summary>
        public float FrameTimeMilliseconds { get; private set; }

        /// <summary>Public ticks run this frame (0 when paused or ahead).</summary>
        public int TicksThisFrame { get; private set; }

        /// <summary>The display frame that contained them, smoothed over
        /// roughly the last second so the telemetry can be read.</summary>
        public float SmoothedDisplayMilliseconds { get; private set; }

        /// <summary>Solver time per frame, smoothed the same way.</summary>
        public float SmoothedFrameTimeMilliseconds { get; private set; }

        public float ClockRemainder { get; private set; }

        public SolverFault Fault { get; private set; }

        public float VolumeError { get; private set; }

        public void Record(GpuNearshoreSolver solver, SimulationClock clock, float frameTimeMilliseconds)
        {
            Record(solver, clock, frameTimeMilliseconds, 0, 0f);
        }

        public void Record(GpuNearshoreSolver solver, SimulationClock clock, float frameTimeMilliseconds, int ticksThisFrame, float displayMilliseconds)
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
            TicksThisFrame = Mathf.Max(0, ticksThisFrame);
            const float smoothing = 0.05f;
            SmoothedFrameTimeMilliseconds = Mathf.Lerp(SmoothedFrameTimeMilliseconds, FrameTimeMilliseconds, smoothing);
            SmoothedDisplayMilliseconds = Mathf.Lerp(SmoothedDisplayMilliseconds, Mathf.Max(0f, displayMilliseconds), smoothing);
            ClockRemainder = clock.Remainder;
            Fault = solver.Fault;
            VolumeError = 0f;
        }

        public void Reset()
        {
            PublicTick = 0;
            SubstepCount = 0;
            FrameTimeMilliseconds = 0f;
            TicksThisFrame = 0;
            SmoothedFrameTimeMilliseconds = 0f;
            SmoothedDisplayMilliseconds = 0f;
            ClockRemainder = 0f;
            Fault = SolverFault.None;
            VolumeError = 0f;
        }
    }
}
