using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public readonly struct SurfboardTuning
    {
        public SurfboardTuning(
            float mass = 8f,
            float buoyancy = 260f,
            float verticalDamping = 36f,
            float currentCarry = 18f,
            float paddleThrust = 75f,
            float finGrip = 22f,
            float maximumSteerTorque = 24f,
            float maximumSampleAge = 0.25f)
        {
            Mass = mass;
            Buoyancy = buoyancy;
            VerticalDamping = verticalDamping;
            CurrentCarry = currentCarry;
            PaddleThrust = paddleThrust;
            FinGrip = finGrip;
            MaximumSteerTorque = maximumSteerTorque;
            MaximumSampleAge = maximumSampleAge;
        }

        public float Mass { get; }
        public float Buoyancy { get; }
        public float VerticalDamping { get; }
        public float CurrentCarry { get; }
        public float PaddleThrust { get; }
        public float FinGrip { get; }
        public float MaximumSteerTorque { get; }
        public float MaximumSampleAge { get; }

        public static SurfboardTuning Default => new SurfboardTuning();

        public SurfboardTuning Validated()
        {
            return new SurfboardTuning(
                Positive(Mass, 8f, 1f, 30f),
                Positive(Buoyancy, 260f, 1f, 2000f),
                Positive(VerticalDamping, 36f, 0.1f, 500f),
                Positive(CurrentCarry, 18f, 0f, 500f),
                Positive(PaddleThrust, 75f, 0f, 1000f),
                Positive(FinGrip, 22f, 0f, 500f),
                Positive(MaximumSteerTorque, 24f, 0.1f, 500f),
                Positive(MaximumSampleAge, 0.25f, 0.02f, 1f));
        }

        private static float Positive(float value, float fallback, float minimum, float maximum)
        {
            return float.IsFinite(value) ? Mathf.Clamp(value, minimum, maximum) : fallback;
        }
    }
}
