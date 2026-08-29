using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public readonly struct WaveSample
    {
        public WaveSample(
            bool isValid,
            float surfaceHeight,
            Vector3 surfaceNormal,
            Vector2 horizontalVelocity,
            float verticalVelocity,
            Vector3 acceleration,
            float depth,
            Vector3 bathymetryNormal,
            BreakerPhase breakerPhase,
            Vector2 breakerDirection,
            float rollerEnergy,
            bool hasCrestSheet,
            Vector3 crestVelocity)
        {
            IsValid = isValid;
            SurfaceHeight = surfaceHeight;
            SurfaceNormal = surfaceNormal;
            HorizontalVelocity = horizontalVelocity;
            VerticalVelocity = verticalVelocity;
            Acceleration = acceleration;
            Depth = depth;
            BathymetryNormal = bathymetryNormal;
            BreakerPhase = breakerPhase;
            BreakerDirection = breakerDirection;
            RollerEnergy = rollerEnergy;
            HasCrestSheet = hasCrestSheet;
            CrestVelocity = crestVelocity;
        }

        public bool IsValid { get; }

        public float SurfaceHeight { get; }

        public Vector3 SurfaceNormal { get; }

        public Vector2 HorizontalVelocity { get; }

        public float VerticalVelocity { get; }

        public Vector3 Acceleration { get; }

        public float Depth { get; }

        public Vector3 BathymetryNormal { get; }

        public BreakerPhase BreakerPhase { get; }

        public Vector2 BreakerDirection { get; }

        public float RollerEnergy { get; }

        public bool HasCrestSheet { get; }

        public Vector3 CrestVelocity { get; }

        public static WaveSample Invalid => new WaveSample(
            false,
            0f,
            Vector3.up,
            Vector2.zero,
            0f,
            Vector3.zero,
            0f,
            Vector3.up,
            BreakerPhase.None,
            Vector2.zero,
            0f,
            false,
            Vector3.zero);
    }
}
