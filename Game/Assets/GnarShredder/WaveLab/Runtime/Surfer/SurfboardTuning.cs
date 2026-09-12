using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public struct SurfboardTuning
    {
        [Tooltip("Newtons applied upward per probe at full submersion.")]
        public float BuoyancyStrength;

        [Tooltip("Meters of submersion over which probe buoyancy ramps to full.")]
        public float ProbeSubmersionRange;

        [Tooltip("Vertical damping per probe while submerged (N·s/m).")]
        public float VerticalDamping;

        [Tooltip("Drag against sideways slip through the water (N·s/m). High values make the board carve.")]
        public float LateralGrip;

        [Tooltip("Drag along the board's long axis (N·s/m). Sets paddle responsiveness (tau = mass/drag) and, with PaddleThrust, terminal paddle speed.")]
        public float ForwardDrag;

        [Tooltip("Newtons of shoreward push per unit roller energy inside broken water. Solver roller energies peak near 0.1, so this is large.")]
        public float RollerPush;

        [Tooltip("Newtons of forward thrust at full paddle effort.")]
        public float PaddleThrust;

        [Tooltip("Yaw torque at full steer input (N·m).")]
        public float SteerTorque;

        [Tooltip("Torque righting the board toward world-up (N·m at 90° tilt). Prevents stable capsize.")]
        public float RightingTorque;

        [Tooltip("Upward planing lift per (m/s)² of horizontal speed while submerged (N·s²/m²). Makes the board rise and free up at trim speed.")]
        public float PlaningLift;

        [Tooltip("Multiplier on PaddleThrust while sprint-paddling (Shift).")]
        public float SprintThrust;

        [Tooltip("Multiplier on SteerTorque while sitting — dangling legs work as a pivot paddle.")]
        public float SitPivotBoost;

        [Tooltip("Extra linear drag while sitting (N·s/m) — the seated body is a sea anchor.")]
        public float SitDrag;

        [Tooltip("Extra lateral grip per m/s of along-board speed (N·s²/m²). The rail bites harder the faster the board moves, so turns carve instead of drifting.")]
        public float CarveGrip;

        [Tooltip("Extra steer torque per m/s of along-board speed (N·m·s/m) — rail pressure grows with speed, saturating at CarveSpeedReference.")]
        public float CarveSteer;

        [Tooltip("Speed at which rail pressure is half saturated (m/s). Past a few m/s a board holds a tighter line rather than turning faster.")]
        public float CarveSpeedReference;

        [Tooltip("Where the standing rider's feet sit along the board (m from centre). Negative = aft, back foot over the fins. A surfer stands behind centre; standing on the middle of the board lets the tail break loose.")]
        public float StanceOffset;

        [Tooltip("Max longitudinal displacement of rider center of mass along the board (m). Positive = nose/glide, negative = tail/pivot.")]
        public float MaxLongitudinalShift;

        [Tooltip("Max lateral displacement of rider center of mass across the board (m).")]
        public float MaxLateralShift;

        [Tooltip("Rate at which rider weight shifts between stances (1/s).")]
        public float WeightShiftRate;

        [Tooltip("Fractional reduction of along-board drag at full planing speed (0 to 1). Frees up the board to glide effortlessly once picked up by a wave.")]
        public float PlaningDragRelief;

        [Tooltip("Centripetal carve force per unit bank angle and speed squared (N·s²/m²). Provides true rail hydrodynamics.")]
        public float RailCarveForce;

        [Tooltip("Extra yaw torque multiplier when weight is shifted fully back onto the tail.")]
        public float TailPivotBoost;

        [Tooltip("Extra braking drag when weight is shifted fully back onto the tail (N·s/m).")]
        public float TailDrag;

        [Tooltip("How strongly the board rights itself to the local wave surface normal vs world up (0 = world up, 1 = wave normal).")]
        public float WaveNormalAlignment;

        [Tooltip("Speed through the water along the hull (m/s) at which the fins reach full directional authority. Below it they are progressively back-flowed and stall; at or below zero they hold no line at all. Raise it to make the drop looser, lower it to make the board track through the catch.")]
        public float FinStallSpeed;

        public static SurfboardTuning Default => new SurfboardTuning
        {
            // Equilibrium sink = ProbeSubmersionRange * weight / (probes * strength)
            // ≈ 0.10 m — the deck rides awash instead of hiding under the surface.
            BuoyancyStrength = 300f,
            ProbeSubmersionRange = 0.18f,
            VerticalDamping = 140f,
            LateralGrip = 220f,
            ForwardDrag = 45f,
            RollerPush = 1200f,
            // These are Ian's own device tuning, adopted 2026-09-11 from the
            // clipboard export, so a Reset lands on the feel he rides rather
            // than on the shipped numbers he has overridden for weeks.
            // Terminal paddle speed = PaddleThrust / ForwardDrag ≈ 1.7 m/s, a
            // strong surfer's paddle. Ian's 45 is held out of the default set:
            // it lands at 1.0 m/s, under the floor TerminalPaddleSpeedMatchesAStrongSurfer
            // defends, and it is still his on the device -- saved tuning wins.
            PaddleThrust = 75f,
            SteerTorque = 115f,
            RightingTorque = 175f,
            PlaningLift = 6f,
            // Held out with PaddleThrust for the same reason: Ian's 1.79 was
            // tuned against his 45, where it lands near 1.8 m/s. Riding it on
            // top of the shipped 75 gives ~3.0 m/s, a sprint nobody has felt.
            SprintThrust = 1.4f,
            SitPivotBoost = 1.7f,
            // Tau = mass/SitDrag ≈ 0.6 s: sitting sheds way quickly, which is
            // exactly what makes the pivot feel planted.
            SitDrag = 116f,
            // At 4 m/s these roughly double both grip and steer authority.
            CarveGrip = 40f,
            CarveSteer = 28f,
            CarveSpeedReference = 2.5f,
            StanceOffset = -0.40f,
            MaxLongitudinalShift = 0.181f,
            MaxLateralShift = 0.161f,
            WeightShiftRate = 14f,
            PlaningDragRelief = 0.55f,
            RailCarveForce = 24f,
            TailPivotBoost = 3.5f,
            TailDrag = 65f,
            WaveNormalAlignment = 0.85f,
            // A hair under terminal paddle speed: the fins are fully lit while
            // paddling on flat water and wash out as the crest starts to
            // overtake the hull.
            FinStallSpeed = 1.0f
        };
    }
}
