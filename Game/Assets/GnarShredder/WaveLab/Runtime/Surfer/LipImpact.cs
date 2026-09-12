using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>What the overturning lip is doing to the rider's body right now.
    /// Everything is measured, not guessed, so the fall decision and the
    /// severity of the tumble read the same numbers.</summary>
    public struct LipHit
    {
        /// <summary>The lip is on them at all.</summary>
        public bool Touches;

        /// <summary>Fraction of the rider's standing height the falling water
        /// covers. Spray round the ankles is a different event from a curtain
        /// landing on the chest, and this is the difference.</summary>
        public float BodyFraction;

        /// <summary>Face height of the wave throwing it, metres.</summary>
        public float WaveSize;

        /// <summary>How fast the water is arriving relative to the rider, m/s.
        /// Racing the section down the line takes the sting out of it.</summary>
        public float Closing;

        /// <summary>How deep into the throw the rider is standing: 1 right under
        /// where the lip lands, 0 clear of it.</summary>
        public float Proximity;

        /// <summary>The one number the wipeout reads. Roughly 0.5 is a barrel to
        /// the chest; a tenth of that is spray off the back.</summary>
        public float Severity;

        /// <summary>Unit world direction the water is travelling — where it
        /// shoves a rider it knocks off.</summary>
        public Vector3 Push;
    }

    /// <summary>
    /// Measures the lip against the rider's body. The wave heightfield is
    /// single-valued and cannot fold over itself, so in a barrel the surface
    /// height at the rider's own position is the *low* face below them: no
    /// height probe can ever tell that several tonnes of water is hanging
    /// overhead. The only description of the overturning water is the lip
    /// geometry in <see cref="LipColumn"/>, so that is what this reads — and
    /// specifically the columns the renderer actually drew, so the rider is
    /// felled by the barrel the player watched land on them.
    ///
    /// Pure and static like <see cref="WipeoutSolver"/>: reads state, changes
    /// none of it.
    /// </summary>
    public static class LipImpact
    {
        /// <summary>Face height that counts as a full-sized hit. Normalised
        /// here rather than in the severity so the dial reads in metres.</summary>
        public const float DefaultSizeReference = 1.8f;

        /// <summary>Closing speed that counts as a full-speed hit, m/s.</summary>
        public const float DefaultClosingReference = 6f;

        /// <summary>Metres ahead of the landing line the falling water still
        /// reaches, before the part that scales with the tube.</summary>
        public const float DefaultReach = 1.2f;

        /// <summary>Overall gain. One dial to make the whole ocean meaner.</summary>
        public const float DefaultBite = 1f;

        public static float SizeReference = DefaultSizeReference;
        public static float ClosingReference = DefaultClosingReference;
        public static float Reach = DefaultReach;
        public static float Bite = DefaultBite;

        /// <summary>Extra reach per metre of tube. A head-high lip throws a
        /// metre past where it lands; a double-overhead one throws further.</summary>
        public const float ReachPerRadius = 0.3f;

        /// <summary>How far *behind* the landing line the lip still clips a
        /// rider. Deliberately tight: back there they are inside the tube, and
        /// getting deep has to be the safe place or the barrel is a trap rather
        /// than a reward.</summary>
        public const float BehindReach = 0.5f;

        /// <summary>Share of a hit that lands regardless of how much of the body
        /// the water covers. A lip on the ankles at speed is still a lip.</summary>
        public const float BaseShare = 0.35f;

        /// <summary>Wave-size and closing-speed multipliers are clamped: a
        /// freak number out of the solver must not be able to multiply an
        /// ankle-slap into a knockdown.</summary>
        public const float MaxSizeFactor = 2.5f;

        public const float MinSpeedFactor = 0.35f;

        public const float MaxSpeedFactor = 1.6f;

        public static void ResetToDefaults()
        {
            SizeReference = DefaultSizeReference;
            ClosingReference = DefaultClosingReference;
            Reach = DefaultReach;
            Bite = DefaultBite;
        }

        /// <summary>
        /// Measures one lip column against a rider standing at
        /// <paramref name="riderPosition"/> with their feet at
        /// <paramref name="bodyBottom"/> and the top of their head at
        /// <paramref name="bodyTop"/>. <paramref name="crest"/> is the world
        /// position of the column's plateau edge (x of the column, z of the
        /// crest), and <paramref name="celerity"/> how fast the wave is running.
        /// </summary>
        public static LipHit Measure(
            in LipColumn column,
            Vector2 crest,
            Vector3 riderPosition,
            float bodyBottom,
            float bodyTop,
            Vector3 riderVelocity,
            float celerity)
        {
            var hit = default(LipHit);
            var curl = Mathf.Clamp01(column.Curl);
            if (!column.HasLip || curl < BarrelLipBuilder.MinCurl)
            {
                return hit;
            }

            var direction = column.Direction.sqrMagnitude > 1e-6f
                ? column.Direction.normalized
                : new Vector2(0f, 1f);
            hit.Push = new Vector3(direction.x, 0f, direction.y);

            // Where the lip lands, measured from the plateau edge along the way
            // the wave is travelling. The curl scales the whole profile about
            // that edge, so a half-thrown lip lands half as far out.
            var radius = BarrelLipBuilder.HorizontalRadius(column);
            var plunge = radius * BarrelLipBuilder.CentreForward * curl;
            var along = Vector2.Dot(new Vector2(riderPosition.x, riderPosition.z) - crest, direction);
            var offset = along - plunge;
            var window = offset < 0f ? BehindReach : Mathf.Max(Reach, 0f) + ReachPerRadius * radius;
            hit.Proximity = 1f - Mathf.Abs(offset) / Mathf.Max(window, 1e-3f);
            if (hit.Proximity <= 0f)
            {
                return hit;
            }

            // The falling curtain stands from the trough it lands in up to the
            // top of the tube. How much of the rider it covers is the overlap of
            // that with the body, in body heights.
            var waterBottom = column.TroughEta;
            var waterTop = Mathf.Max(column.Eta, column.TroughEta + 2f * column.Radius * curl);
            var height = Mathf.Max(bodyTop - bodyBottom, 1e-3f);
            var overlap = Mathf.Min(waterTop, bodyTop) - Mathf.Max(waterBottom, bodyBottom);
            hit.BodyFraction = Mathf.Clamp01(overlap / height);
            if (hit.BodyFraction <= 0f)
            {
                return hit;
            }

            hit.WaveSize = Mathf.Max(0f, column.Eta - column.TroughEta);
            var size = Mathf.Clamp(
                hit.WaveSize / Mathf.Max(SizeReference, 1e-3f), 0f, MaxSizeFactor);

            // A rider already running with the water takes less of it. This is
            // the whole reason outrunning a section works.
            hit.Closing = Mathf.Max(0f, celerity - Vector3.Dot(riderVelocity, hit.Push));
            var speed = Mathf.Clamp(
                hit.Closing / Mathf.Max(ClosingReference, 1e-3f), MinSpeedFactor, MaxSpeedFactor);

            hit.Severity = Mathf.Max(Bite, 0f) * hit.Proximity * curl * size * speed *
                           (BaseShare + (1f - BaseShare) * hit.BodyFraction);
            hit.Touches = hit.Severity > 0f;
            return hit;
        }
    }
}
