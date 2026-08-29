using UnityEngine;

namespace GnarShredder.WaveLab
{
    public readonly struct SurfInputState
    {
        private const float SprintPaddleMultiplier = 1.75f;

        private SurfInputState(bool paddleHeld, bool popHeld, Vector2 steerRequest, float paddleMultiplier)
        {
            PaddleHeld = paddleHeld;
            PopHeld = popHeld;
            SteerRequest = steerRequest;
            PaddleMultiplier = paddleMultiplier;
        }

        public bool PaddleHeld { get; }

        public bool PopHeld { get; }

        public Vector2 SteerRequest { get; }

        public float PaddleMultiplier { get; }

        public static SurfInputState Create(bool paddleHeld, bool sprintHeld, bool popHeld, Vector2 trace)
        {
            var steerRequest = trace.sqrMagnitude > 1f ? trace.normalized : trace;
            var paddleMultiplier = !paddleHeld ? 0f : sprintHeld ? SprintPaddleMultiplier : 1f;
            return new SurfInputState(paddleHeld, popHeld, steerRequest, paddleMultiplier);
        }
    }
}
