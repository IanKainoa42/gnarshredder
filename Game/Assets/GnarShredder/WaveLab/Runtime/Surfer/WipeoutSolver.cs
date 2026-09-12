using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Whether the rider keeps their feet. Four ways to be in trouble feed one
    /// balance budget that drains while the board asks more than the rider can
    /// give and refills while it does not, so no single spike throws anybody —
    /// a fall has to be held. Pure and static like <see cref="RiderPoseSolver"/>:
    /// this reads simulation state and changes none of it.
    /// </summary>
    public static class WipeoutSolver
    {
        /// <summary>Stress is normalised so 1 is the edge of what a rider holds
        /// indefinitely. Everything below costs nothing at all.</summary>
        public const float Tolerance = 1f;

        /// <summary>Balance lost per second at one full tolerable load past the
        /// edge. The drain goes as the *square* of the excess, and that curve is
        /// the whole design: a quarter over the limit costs a quarter of the
        /// meter per second and you ride out of it, while double the limit is
        /// gone in a quarter second and nothing saves you. A rider should never
        /// fall off a spike and should never survive a beating.</summary>
        public const float DrainRate = 4f;

        /// <summary>Composure comes back over two seconds of clean riding.</summary>
        public const float RecoverRate = 0.5f;

        /// <summary>How long the rider is in the water before remounting, from
        /// a stumble to a full beating. A clip has to hand the wave back almost
        /// at once or it reads as a punishment for nothing; going over the falls
        /// on a big one has to hold them under long enough to be worth
        /// avoiding.</summary>
        public const float MinRecoverySeconds = 1.4f;

        public static float MaxRecoverySeconds = DefaultMaxRecoverySeconds;

        public const float DefaultMaxRecoverySeconds = 4.2f;

        /// <summary>How long a fall stays in progress after the rider's pose
        /// stops being a standing one. The pose is re-derived from board speed
        /// every frame and drops to prone below <see
        /// cref="RiderPoseSolver.DropSpeed"/> — which is exactly what a bore
        /// running the board down does. Without this window the cause most
        /// likely to biff a rider would cancel its own stress the instant it
        /// bit, and hand back a full meter instead of taking one.</summary>
        public const float StandGraceSeconds = 0.4f;

        /// <summary>Carries the "weight is still on their feet" window. Held
        /// full while standing, counted down once the pose lets go.</summary>
        public static float StepGrace(float grace, bool standing, float deltaTime)
        {
            return standing ? StandGraceSeconds : Mathf.Max(0f, grace - deltaTime);
        }

        /// <summary>Degrees the board may lean off the water it is standing on
        /// before the rider is fighting it. A hard carve banks the rails well
        /// past vertical-to-gravity, which is why this is measured against the
        /// wave's own surface and not the sky.</summary>
        public const float LeanTolerance = 45f;

        public const float LeanSpan = 32f;

        /// <summary>Mean probe submersion. The board rests at about a quarter
        /// and planes lighter; three quarters under is the nose eating the
        /// flat, and it is a short trip from there to over the falls.</summary>
        public const float PearlTolerance = 0.72f;

        public const float PearlSpan = 0.22f;

        /// <summary>Roller energy under the board. The water shader ramps foam
        /// from 0.004 to 0.065, so this is deep inside living whitewater — a
        /// bore that has the board, not spray off a crest.</summary>
        public const float BoreTolerance = 0.03f;

        public const float BoreSpan = 0.05f;

        /// <summary>Rail load, |steer| times speed. Full lock at walking pace is
        /// free; full lock at speed is a rail the rider has to hold on to.</summary>
        public const float CarveTolerance = 6.5f;

        public const float CarveSpan = 5.5f;

        /// <summary>Weight given to every stress past the worst one. A rider
        /// pearling *and* on their ear is in more trouble than either alone,
        /// but not the sum of both — one mistake at a time is survivable.</summary>
        public const float StackedWeight = 0.5f;

        /// <summary>How far past a limit a value sits, in limits.</summary>
        private static float Excess(float value, float tolerance, float span)
        {
            return Mathf.Max(0f, (value - tolerance) / Mathf.Max(span, 1e-4f));
        }

        public static float LeanStress(Vector3 boardUp, Vector3 waterNormal)
        {
            var normal = waterNormal.sqrMagnitude > 1e-6f ? waterNormal : Vector3.up;
            return Excess(Vector3.Angle(boardUp, normal), LeanTolerance, LeanSpan);
        }

        public static float PearlStress(float submergedFraction)
        {
            return Excess(submergedFraction, PearlTolerance, PearlSpan);
        }

        public static float BoreStress(float rollerEnergy)
        {
            return Excess(rollerEnergy, BoreTolerance, BoreSpan);
        }

        public static float CarveStress(float steer, float speed)
        {
            return Excess(Mathf.Abs(steer) * speed, CarveTolerance, CarveSpan);
        }

        /// <summary>The load on the rider right now, in tolerable-loads. The
        /// worst single cause counts in full and the rest at
        /// <see cref="StackedWeight"/>.</summary>
        public static float Stress(
            Vector3 boardUp, Vector3 waterNormal, float submergedFraction,
            float rollerEnergy, float steer, float speed)
        {
            var lean = LeanStress(boardUp, waterNormal);
            var pearl = PearlStress(submergedFraction);
            var bore = BoreStress(rollerEnergy);
            var carve = CarveStress(steer, speed);
            var total = lean + pearl + bore + carve;
            var worst = Mathf.Max(Mathf.Max(lean, pearl), Mathf.Max(bore, carve));
            return worst + (total - worst) * StackedWeight;
        }

        /// <summary>Advances the balance budget. Recovery is flat, so a rider
        /// who keeps clipping the limit never fully banks their composure back.</summary>
        public static float Step(float balance, float stress, float deltaTime)
        {
            var excess = Mathf.Max(0f, stress - Tolerance);
            var rate = excess > 0f ? -excess * excess * DrainRate : RecoverRate;
            return Mathf.Clamp01(balance + rate * deltaTime);
        }

        /// <summary>Seconds of this stress a rider on a full meter survives, or
        /// infinity where they survive it forever. Diagnostic, and how the
        /// tests state what "hard to fall" is supposed to mean.</summary>
        public static float SecondsToFall(float stress)
        {
            var excess = Mathf.Max(0f, stress - Tolerance);
            return excess > 0f ? 1f / (excess * excess * DrainRate) : float.PositiveInfinity;
        }

        // --- The lip on the body -------------------------------------------
        //
        // Deliberately not a stress. The square-law drain above exists so that
        // no spike throws a rider, and a barrel landing on somebody's chest is
        // precisely the spike that must. It also sits outside the crouch
        // discount: folding up small is the most stable stance there is against
        // a rail or a bore, and no help at all against water landing on your
        // head.

        /// <summary>Severity at which the water simply takes the rider. No
        /// meter, no curve — it landed on them.</summary>
        public static float KnockdownSeverity = DefaultKnockdownSeverity;

        public const float DefaultKnockdownSeverity = 0.55f;

        /// <summary>Below this the lip is spray on the back and costs nothing.</summary>
        public static float StaggerSeverity = DefaultStaggerSeverity;

        public const float DefaultStaggerSeverity = 0.12f;

        /// <summary>Balance per second a hit just short of a knockdown costs. A
        /// rider is under a lip for about half a second — the landing zone is a
        /// couple of metres wide and the water arrives at several metres a
        /// second — so this is set so that half a second mid-band costs about
        /// two thirds of the meter: one clip is ridable, a second one on what is
        /// left is not. That is the whole point of a stagger.</summary>
        public const float StaggerDrain = 2.6f;

        /// <summary>Severity that counts as the worst hit in the ocean. Caps how
        /// violent a tumble can get, so an outlier column cannot fling a rider
        /// across the pool.</summary>
        public const float SeverityCeiling = 1.2f;

        /// <summary>The impact a fall off the balance meter alone carries — a
        /// pearl, a rail, a bore. Keeps those tumbles at the weight they have
        /// always had instead of downgrading them to a stumble.</summary>
        public const float BaseImpact = 0.3f;

        /// <summary>Did that hit take them outright?</summary>
        public static bool Knockdown(float severity)
        {
            return severity >= KnockdownSeverity;
        }

        /// <summary>A hit that breaks the stance without ending the ride. The
        /// rider drops into the crouch and can ride out of it.</summary>
        public static bool Staggers(float severity)
        {
            return severity > StaggerSeverity && severity < KnockdownSeverity;
        }

        /// <summary>Balance after a frame under a lip that did not take them
        /// outright. Zero at a knockdown, untouched below a stagger.</summary>
        public static float StepLipHit(float balance, float severity, float deltaTime)
        {
            if (Knockdown(severity))
            {
                return 0f;
            }

            var span = Mathf.Max(KnockdownSeverity - StaggerSeverity, 1e-4f);
            var share = (severity - StaggerSeverity) / span;
            if (share <= 0f)
            {
                return Mathf.Clamp01(balance);
            }

            return Mathf.Clamp01(balance - share * StaggerDrain * deltaTime);
        }

        /// <summary>How hard that hit was, 0 to 1 — the single number every
        /// part of the tumble is scaled by.</summary>
        public static float Impact(float severity)
        {
            return Mathf.Clamp01(severity / Mathf.Max(SeverityCeiling, 1e-4f));
        }

        public static float RecoveryFor(float impact)
        {
            return Mathf.Lerp(MinRecoverySeconds, MaxRecoverySeconds, Mathf.Clamp01(impact));
        }

        /// <summary>How hard the rider is thrown off the board, m/s.</summary>
        public const float MinThrowSpeed = 1f;

        public static float MaxThrowSpeed = DefaultMaxThrowSpeed;

        public const float DefaultMaxThrowSpeed = 5f;

        public static float ThrowFor(float impact)
        {
            return Mathf.Lerp(MinThrowSpeed, MaxThrowSpeed, Mathf.Clamp01(impact));
        }

        /// <summary>How far the hit picks them up off the deck, m/s.</summary>
        public const float MinLiftSpeed = 0.8f;

        public const float MaxLiftSpeed = 3.2f;

        public static float LiftFor(float impact)
        {
            return Mathf.Lerp(MinLiftSpeed, MaxLiftSpeed, Mathf.Clamp01(impact));
        }

        /// <summary>Tumble rate, degrees per second.</summary>
        public const float MinSpinDegrees = 220f;

        public static float MaxSpinDegrees = DefaultMaxSpinDegrees;

        public const float DefaultMaxSpinDegrees = 900f;

        public static float SpinFor(float impact)
        {
            return Mathf.Lerp(MinSpinDegrees, MaxSpinDegrees, Mathf.Clamp01(impact));
        }

        public static void ResetToDefaults()
        {
            KnockdownSeverity = DefaultKnockdownSeverity;
            StaggerSeverity = DefaultStaggerSeverity;
            MaxRecoverySeconds = DefaultMaxRecoverySeconds;
            MaxThrowSpeed = DefaultMaxThrowSpeed;
            MaxSpinDegrees = DefaultMaxSpinDegrees;
        }
    }
}
