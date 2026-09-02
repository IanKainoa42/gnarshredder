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

        public static Vector3 HydrodynamicForce(
            in WaveSample sample,
            Vector3 bodyVelocity,
            Vector3 boardForward,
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
            // Rail grip stiffens with along-board speed: at trim the board locks
            // onto its line and steering carves it instead of skidding it.
            var speedAlong = Mathf.Abs(Vector3.Dot(bodyVelocity, forward));
            var force = along * tuning.ForwardDrag + lateral * (tuning.LateralGrip + tuning.CarveGrip * speedAlong);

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

        public static bool IsBrokenWater(BreakerPhase phase)
        {
            return phase == BreakerPhase.Active || phase == BreakerPhase.Collapsing || phase == BreakerPhase.Bore;
        }
    }
}
