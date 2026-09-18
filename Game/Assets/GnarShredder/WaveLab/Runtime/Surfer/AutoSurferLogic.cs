using UnityEngine;

namespace GnarShredder.WaveLab
{
    public enum SurferPhase
    {
        Waiting = 0,
        Paddling = 1,
        Riding = 2,
        Recovering = 3
    }

    /// <summary>
    /// Pure decision core for the demo surfer: wait seaward of the break, paddle
    /// when a wave approaches, ride angled along the face, paddle back out after
    /// stalling. Headings are XZ world directions; +Z is shoreward.
    /// </summary>
    public static class AutoSurferLogic
    {
        public const float CatchWaveHeight = 0.18f;
        public const float RideSpeed = 2.2f;
        public const float StallSpeed = 0.8f;
        public const float FaceAngleDegrees = 38f;
        public const float RecoveredDistance = 2f;
        public const float DriftedDistance = 6f;

        public struct Decision
        {
            public SurferPhase Phase;
            public float Paddle;
            public Vector2 TargetHeading;
        }

        /// <param name="faceSign">+1 rides toward +X (right point), -1 toward -X (left point), 0 straight in.</param>
        /// <param name="offsetFromStart">Board XZ position minus the take-off spot; recovery paddles this to zero.</param>
        public static Decision Decide(
            SurferPhase phase,
            in WaveSample center,
            in WaveSample seaward,
            float speed,
            float faceSign,
            Vector2 offsetFromStart)
        {
            var homeHeading = offsetFromStart.sqrMagnitude > 1e-4f ? -offsetFromStart.normalized : Vector2.down;
            switch (phase)
            {
                case SurferPhase.Paddling:
                    if (speed >= RideSpeed)
                    {
                        return new Decision { Phase = SurferPhase.Riding, Paddle = 0f, TargetHeading = FaceHeading(faceSign) };
                    }

                    if (WaveHeightAt(seaward) < CatchWaveHeight * 0.4f && WaveHeightAt(center) < CatchWaveHeight * 0.4f)
                    {
                        return new Decision { Phase = SurferPhase.Waiting, Paddle = 0f, TargetHeading = Vector2.up };
                    }

                    return new Decision { Phase = SurferPhase.Paddling, Paddle = 1f, TargetHeading = Vector2.up };

                case SurferPhase.Riding:
                    if (speed < StallSpeed)
                    {
                        return new Decision { Phase = SurferPhase.Recovering, Paddle = 0.7f, TargetHeading = homeHeading };
                    }

                    return new Decision { Phase = SurferPhase.Riding, Paddle = 0f, TargetHeading = FaceHeading(faceSign) };

                case SurferPhase.Recovering:
                    if (offsetFromStart.magnitude <= RecoveredDistance)
                    {
                        return new Decision { Phase = SurferPhase.Waiting, Paddle = 0f, TargetHeading = Vector2.up };
                    }

                    return new Decision { Phase = SurferPhase.Recovering, Paddle = 0.7f, TargetHeading = homeHeading };

                default: // Waiting
                    if (offsetFromStart.magnitude > DriftedDistance)
                    {
                        return new Decision { Phase = SurferPhase.Recovering, Paddle = 0.7f, TargetHeading = homeHeading };
                    }

                    if (WaveHeightAt(seaward) > CatchWaveHeight)
                    {
                        return new Decision { Phase = SurferPhase.Paddling, Paddle = 1f, TargetHeading = Vector2.up };
                    }

                    return new Decision { Phase = SurferPhase.Waiting, Paddle = 0f, TargetHeading = Vector2.up };
            }
        }

        /// <summary>Rotate an XZ heading clockwise about +Y into the swell frame.</summary>
        public static Vector2 RotateHeading(Vector2 heading, float degrees)
        {
            var angle = degrees * Mathf.Deg2Rad;
            return new Vector2(heading.x * Mathf.Cos(angle) + heading.y * Mathf.Sin(angle),
                -heading.x * Mathf.Sin(angle) + heading.y * Mathf.Cos(angle));
        }

        public static Vector2 FaceHeading(float faceSign)
        {
            var radians = faceSign * FaceAngleDegrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
        }

        private static float WaveHeightAt(in WaveSample sample)
        {
            return sample.IsValid ? sample.SurfaceHeight : 0f;
        }
    }
}
