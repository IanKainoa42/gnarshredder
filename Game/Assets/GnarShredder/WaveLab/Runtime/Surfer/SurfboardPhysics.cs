using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Pure force math for the surfboard. Kept free of UnityEngine state so
    /// EditMode tests can exercise it; <see cref="SurfboardBody"/> applies the
    /// results to its rigidbody. Reads wave data exclusively through
    /// <see cref="WaveSample"/> — never solver internals.
    /// </summary>
    public static class SurfboardPhysics
    {
        /// <summary>
        /// How much the rider's fore/aft position changes fin bite, per metre off centre.
        /// Aft (negative z) presses the fins down, forward lifts them out.
        /// </summary>
        private const float FinEngagementPerMetre = 2f;

        /// <summary>0 when the probe is at or above the water surface, 1 at full submersion.</summary>
        public static float SubmergedFraction(in WaveSample sample, Vector3 probePosition, in SurfboardTuning tuning)
        {
            if (!sample.IsValid)
            {
                return 0f;
            }

            var submersion = sample.SurfaceHeight - probePosition.y;
            if (submersion <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(submersion / Mathf.Max(0.01f, tuning.ProbeSubmersionRange));
        }

        public static Vector3 BuoyancyForce(in WaveSample sample, Vector3 probePosition, Vector3 probeVelocity, in SurfboardTuning tuning)
        {
            var fraction = SubmergedFraction(sample, probePosition, tuning);
            if (fraction <= 0f)
            {
                return Vector3.zero;
            }

            // Buoyancy acts along the water-surface normal (the hydrostatic pressure
            // gradient) — its horizontal component is what carries a board down a
            // wave face. Purely vertical buoyancy can never catch an unbroken wave.
            var normal = sample.SurfaceNormal.sqrMagnitude > 1e-6f ? sample.SurfaceNormal.normalized : Vector3.up;
            var relativeVertical = probeVelocity.y - sample.VerticalVelocity;
            var force = normal * (fraction * tuning.BuoyancyStrength);
            force.y -= relativeVertical * tuning.VerticalDamping * fraction;
            return force;
        }

        /// <summary>
        /// Calculates the dynamic local center-of-mass resulting from rider weight shift.
        /// Positive Y in weightShift shifts weight forward (nose/glide); negative Y shifts back (tail/pivot/stall).
        /// X shifts weight laterally onto the left (-1) or right (+1) rail.
        ///
        /// While standing, the weight shift is measured from the stance, not from board centre:
        /// a surfer's feet sit behind the middle of the board with the back foot over the fins.
        /// Standing dead centre is what lets the tail slide out, because it shortens the lever
        /// the fins work on (see <see cref="ComputeFinTorque"/>). Prone and seated poses keep the
        /// body centred, so the offset only applies once the rider is up.
        /// </summary>
        public static Vector3 ComputeCenterOfMass(
            Vector2 weightShift,
            in SurfboardTuning tuning,
            float stanceBlend,
            float baseY = -0.25f)
        {
            var clampedX = Mathf.Clamp(weightShift.x, -1f, 1f);
            var clampedZ = Mathf.Clamp(weightShift.y, -1f, 1f);
            var stance = tuning.StanceOffset * Mathf.Clamp01(stanceBlend);
            return new Vector3(
                clampedX * tuning.MaxLateralShift,
                baseY,
                stance + clampedZ * tuning.MaxLongitudinalShift);
        }

        /// <summary>
        /// Torque righting the board. Rather than fighting the wave face by righting toward world-up,
        /// this blends between the local water surface normal and world-up. On a wave face, this naturally
        /// aligns the board with the descending slope for the entry glide and prevents nose-high stall.
        /// </summary>
        public static Vector3 ComputeRightingTorque(
            Vector3 boardUp,
            in WaveSample sample,
            in SurfboardTuning tuning)
        {
            var surfaceNormal = (sample.IsValid && sample.SurfaceNormal.sqrMagnitude > 1e-4f)
                ? sample.SurfaceNormal.normalized
                : Vector3.up;

            var targetNormal = Vector3.Lerp(Vector3.up, surfaceNormal, tuning.WaveNormalAlignment).normalized;
            return Vector3.Cross(boardUp, targetNormal) * tuning.RightingTorque;
        }

        public static Vector3 HydrodynamicForce(
            in WaveSample sample,
            Vector3 bodyVelocity,
            Vector3 boardForward,
            float submergedFraction,
            in SurfboardTuning tuning)
        {
            return HydrodynamicForce(
                sample, bodyVelocity, boardForward, Vector3.up, Vector2.zero, submergedFraction, tuning);
        }

        public static Vector3 HydrodynamicForce(
            in WaveSample sample,
            Vector3 bodyVelocity,
            Vector3 boardForward,
            Vector3 boardUp,
            Vector2 weightShift,
            float submergedFraction,
            in SurfboardTuning tuning)
        {
            if (!sample.IsValid || submergedFraction <= 0f)
            {
                return Vector3.zero;
            }

            var water = new Vector3(sample.HorizontalVelocity.x, 0f, sample.HorizontalVelocity.y);
            var relative = water - bodyVelocity;
            relative.y = 0f;

            var forward = new Vector3(boardForward.x, 0f, boardForward.z);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var along = Vector3.Dot(relative, forward) * forward;
            var lateral = relative - along;

            var speedAlong = Mathf.Abs(Vector3.Dot(bodyVelocity, forward));

            // Planing drag relief: engages as speed exceeds paddle speed (> 2.2 m/s)
            // when the wave picks up and planes the hull toward trim speed (~3.5 m/s).
            // Prevents paddle strokes on flat water from artificially hydroplaning.
            var planing = Mathf.Clamp01((speedAlong - 2.2f) / 1.3f);
            var forwardDragCoeff = tuning.ForwardDrag * (1f - tuning.PlaningDragRelief * planing);

            // Longitudinal weight shift modifies along-axis resistance:
            // Leaning forward (weightShift.y > 0) streamlines the entry glide on the wave face.
            // Leaning back (weightShift.y < 0) sinks the tail, inducing deliberate rocker/tail braking.
            if (weightShift.y > 0f)
            {
                forwardDragCoeff *= (1f - 0.25f * Mathf.Clamp01(weightShift.y) * Mathf.Max(0.2f, planing));
            }
            else if (weightShift.y < 0f)
            {
                forwardDragCoeff += Mathf.Clamp01(-weightShift.y) * tuning.TailDrag;
            }

            var force = along * forwardDragCoeff + lateral * (tuning.LateralGrip + tuning.CarveGrip * speedAlong);

            // Rail hydrodynamic carving: when the board is rolled/banked, water flowing
            // across the immersed curved rail generates centripetal carving force in the
            // direction of the bank.
            var surfaceNormal = sample.SurfaceNormal.sqrMagnitude > 1e-4f ? sample.SurfaceNormal.normalized : Vector3.up;
            var boardRight = Vector3.Cross(boardUp, forward);
            boardRight = boardRight.sqrMagnitude > 1e-6f ? boardRight.normalized : Vector3.right;
            var rollTilt = -Vector3.Dot(boardRight, surfaceNormal);
            if (Mathf.Abs(rollTilt) > 0.02f && speedAlong > 0.5f)
            {
                var railPush = boardRight * (rollTilt * tuning.RailCarveForce * speedAlong * speedAlong);
                force += railPush;
            }

            if (IsBrokenWater(sample.BreakerPhase))
            {
                var push = new Vector3(sample.BreakerDirection.x, 0f, sample.BreakerDirection.y);
                force += push * (sample.RollerEnergy * tuning.RollerPush);
            }

            return force * submergedFraction;
        }

        /// <summary>Speed-squared planing lift while submerged, capped below body weight so it trims the board up without launching it.</summary>
        public static Vector3 PlaningLift(in WaveSample sample, Vector3 bodyVelocity, float submergedFraction, in SurfboardTuning tuning)
        {
            if (!sample.IsValid || submergedFraction <= 0f)
            {
                return Vector3.zero;
            }

            var horizontal = new Vector3(bodyVelocity.x, 0f, bodyVelocity.z);
            var lift = horizontal.sqrMagnitude * tuning.PlaningLift * submergedFraction;
            return Vector3.up * Mathf.Min(lift, 450f);
        }

        /// <summary>
        /// Hydrodynamic restoring and damping yaw torque produced by surfboard fins at the tail.
        /// When the board yaws or drifts at an angle to the water flow, the fins generate a weathervane
        /// restoring torque that aligns the board with its travel through the water. When spinning, the fins damp the yaw
        /// rate so the board carves in a controlled arc without spinning out.
        /// </summary>
        public static Vector3 ComputeFinTorque(
            Vector3 boardForward,
            Vector3 bodyVelocity,
            Vector3 angularVelocity,
            in WaveSample sample,
            float submergedFraction,
            in SurfboardTuning tuning,
            float centerOfMassZ = 0f,
            float tailLeverArm = 0.70f)
        {
            if (!sample.IsValid || submergedFraction <= 0f)
            {
                return Vector3.zero;
            }

            var forward = new Vector3(boardForward.x, 0f, boardForward.z);
            if (forward.sqrMagnitude < 1e-6f)
            {
                return Vector3.zero;
            }
            forward.Normalize();

            // Relative horizontal water velocity
            var water = new Vector3(sample.HorizontalVelocity.x, 0f, sample.HorizontalVelocity.y);
            var relativeVelocity = water - bodyVelocity;
            relativeVelocity.y = 0f;

            var speedAlong = Mathf.Abs(Vector3.Dot(relativeVelocity, forward));

            // Fin effectiveness scales with speed along the hull, and with how hard the
            // rider's weight presses the fins into the water. The fins sit at a fixed point
            // on the tail -- that geometry never moves -- but weight over the tail sinks
            // them and they hold, while standing forward lifts them and the tail lets go.
            // This is the link between where the rider stands and whether the board spins out.
            var finEngagement = Mathf.Clamp(1f - centerOfMassZ * FinEngagementPerMetre, 0.25f, 2f);
            var finGrip = (tuning.LateralGrip * 0.45f + tuning.CarveGrip * speedAlong) * finEngagement;

            // Tail drag acts behind the center of mass: r = -forward * lever.
            // Its moment turns the nose toward travel THROUGH the water. The
            // opposite sign amplifies small heading errors as a wave accelerates us.
            var flowAlignment = Vector3.Cross(-forward, relativeVelocity).y;

            // A weathervane is stable nose-first and UNSTABLE tail-first, and
            // catching a wave is exactly the tail-first case: crest orbital flow
            // runs shoreward faster than a paddling board, so the water overtakes
            // the hull from astern and the same moment drives the tail out
            // instead of pulling it back. Physically the fins are then sitting in
            // the hull's own wake, back-flowed: they make drag, not a restoring
            // couple. Ramp the restoring term out as the board stops driving
            // forward through the water rather than cutting it at the crossover,
            // which would read as a twitch right at the drop. Rate damping is
            // deliberately left ungated below — a stalled fin still resists a
            // tail sweeping sideways. The ramp width is a feel dial, not a
            // constant: it governs how loose the board is on the drop.
            var driveThroughWater = Vector3.Dot(bodyVelocity - water, forward);
            var stallSpeed = Mathf.Max(0.01f, tuning.FinStallSpeed);
            var finAuthority = Mathf.Clamp01(driveThroughWater / stallSpeed);
            var lever = tailLeverArm;
            var restoringTorque = flowAlignment * finGrip * lever * finAuthority;

            // 2. Yaw rate damping: tail sweeps sideways at omega_yaw * lever,
            // producing a strong counter-torque against rapid spinning.
            var dampingTorque = -angularVelocity.y * finGrip * (lever * lever);

            var netYawTorque = (restoringTorque + dampingTorque) * submergedFraction;
            return Vector3.up * netYawTorque;
        }

        /// <summary>
        /// The push a pump stroke is worth. A surfer pumping loads the board at
        /// the bottom of each small turn and unweights at the top, and the face
        /// hands back the height lost in between as speed: the gain is gravity
        /// working through the rail, which is why it takes three things at once.
        /// A sloped face under the board (flat water gives nothing, so shaking
        /// the device in the flats is worth nothing), a rail in the water
        /// (straight-line bouncing is worth <see cref="ControlTuning.PumpRailFloor"/>
        /// of a carved pump), and a board still slower than the wave (the push
        /// runs out over the last 30% below the limit, so a pump catches the
        /// section but never outruns it). Forward along the board, never
        /// backward, and nothing for a board sliding tail first.
        /// </summary>
        public static Vector3 PumpForce(
            float pump,
            in WaveSample sample,
            Vector3 bodyVelocity,
            Vector3 boardForward,
            float steer,
            float submergedFraction)
        {
            if (pump <= 0f || !sample.IsValid || submergedFraction <= 0f)
            {
                return Vector3.zero;
            }

            var forward = new Vector3(boardForward.x, 0f, boardForward.z);
            if (forward.sqrMagnitude < 1e-6f)
            {
                return Vector3.zero;
            }
            forward.Normalize();

            var speedAlong = Vector3.Dot(bodyVelocity, forward);
            if (speedAlong < 0f)
            {
                return Vector3.zero;
            }

            var normal = sample.SurfaceNormal.sqrMagnitude > 1e-6f ? sample.SurfaceNormal.normalized : Vector3.up;
            var slope = Mathf.Sqrt(normal.x * normal.x + normal.z * normal.z);
            var face = Mathf.Clamp01(slope / Mathf.Max(0.01f, ControlTuning.PumpSlopeReference));
            if (face <= 0f)
            {
                return Vector3.zero;
            }

            var rail = Mathf.Lerp(Mathf.Clamp01(ControlTuning.PumpRailFloor), 1f, Mathf.Clamp01(Mathf.Abs(steer)));

            // Shallow-water celerity: the speed the wave itself carries a board.
            var celerity = Mathf.Sqrt(9.81f * Mathf.Max(0.05f, sample.Depth));
            var limit = celerity * Mathf.Max(0.01f, ControlTuning.PumpSpeedLimit);
            var fade = Mathf.Clamp01((limit - speedAlong) / (0.3f * limit));

            return forward * (ControlTuning.PumpForce * Mathf.Clamp01(pump) * face * rail * fade);
        }

        public static bool IsBrokenWater(BreakerPhase phase)
        {
            return phase == BreakerPhase.Active || phase == BreakerPhase.Collapsing || phase == BreakerPhase.Bore;
        }
    }
}
