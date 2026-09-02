using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Per-column description of the breaking crest used to build the
    /// overturning-lip mesh. One entry per grid column (x index).
    /// </summary>
    public struct LipColumn
    {
        public bool HasLip;
        public float CrestZ;
        public float Eta;
        public float Radius;
        public float Curl;
        public Vector2 Direction;
    }

    /// <summary>
    /// Builds a real overturning-lip surface from the cached wave field. The
    /// water heightfield is single-valued and can never fold over itself, so
    /// the barrel is a separate mesh: for each grid column the strongest
    /// breaking cell anchors a curl profile that throws forward over the trough
    /// and plunges, leaving a pocket behind it. Pure geometry — reads sim state
    /// only, writes nothing back.
    /// </summary>
    public static class BarrelLipBuilder
    {
        public const int ProfileSteps = 12;

        /// <summary>How far around the circle a fully thrown lip curls (~200°).</summary>
        public const float MaxCurlAngle = 3.5f;

        public const float MinCurl = 0.08f;
        public const float MinRadius = 0.25f;
        public const float MaxRadius = 1.8f;

        /// <summary>Crest z jumps beyond this between neighbor columns split the strip.
        /// Kept tight: bridging bigger offsets builds shear walls running down the
        /// face that read as a lip rotated 90 degrees into the wave.</summary>
        public const float MaxNeighborZGap = 2f;

        public const int MinStripColumns = 3;

        /// <summary>A real breaker sheds roller energy; phase-flagged cells with
        /// none (transient flags on deep-water swell fronts) draw no lip.</summary>
        public const float MinRollerEnergy = 0.003f;

        /// <summary>Depth-limited breaking only: lips exist where shoaling makes
        /// the wave break, never on wave-maker fronts crossing the deep basin.</summary>
        public const float MaxBreakingDepth = 3.5f;

        /// <summary>A pitching crest stands above still water. Swash-zone bores
        /// sit at eta~0; anchoring curls there hides the whole profile under the
        /// surface and paints flat ribbons across the shallows.</summary>
        public const float MinCrestEta = 0.2f;

        /// <summary>Columns this close to the lateral walls never lip: the
        /// sidewall/sponge seam holds a permanently "breaking" cell that pins a
        /// fake curl to the edge of the pool.</summary>
        public const int EdgeMarginColumns = 2;

        private const float AttachLift = 0.12f;

        /// <summary>The trough of a breaking wave sits up to a dozen meters
        /// shoreward of the crest; a short probe under-measures the face.</summary>
        private const float FaceSearchDistance = 12f;

        private const int FaceSearchSteps = 8;

        /// <summary>The classifier flags the actively breaking cell, which rides
        /// the bore front partway down the face; the curl must hang from the
        /// crest peak behind it, so we probe this far seaward for the eta max.</summary>
        private const float CrestSearchDistance = 6f;

        private const int CrestSearchSteps = 8;

        /// <summary>Solver crests are flat-topped: eta holds near the peak for
        /// meters shoreward before the face drops. The lip must hang from the
        /// shoreward edge of that plateau — anchoring at the eta max puts it at
        /// the BACK of the mound, floating over flat water.</summary>
        private const float PlateauEdgeFraction = 0.85f;

        /// <summary>Lip elements keep travelling with the wave while they fall,
        /// so the plunge point lands forward of the crest, over the trough.</summary>
        private const float ForwardThrow = 0.8f;

        /// <summary>The curl is an ellipse, not a circle: a thrown lip advances
        /// roughly twice as far as it drops. A circular profile dives into the
        /// face within a metre and the whole curl z-buffers away under the
        /// surface — the "flat collar" artifact.</summary>
        public const float ForwardAspect = 1.6f;

        /// <summary>Fraction of the radius the anchor pitches above the crest —
        /// the lip jacks up before it throws.</summary>
        private const float CurlLift = 0.3f;

        public static void ExtractColumns(
            in WaveGridDescriptor grid,
            IReadOnlyList<Vector4> hydrodynamics,
            IReadOnlyList<Vector4> breakers,
            IReadOnlyList<float> rollers,
            LipColumn[] columns)
        {
            for (var x = 0; x < grid.Width; x++)
            {
                columns[x] = default;
                if (x < EdgeMarginColumns || x >= grid.Width - EdgeMarginColumns)
                {
                    continue;
                }

                var bestScore = 0f;
                var bestZ = -1;
                var bestCurl = 0f;
                for (var z = 0; z < grid.Height; z++)
                {
                    var index = z * grid.Width + x;
                    var phase = (BreakerPhase)Mathf.Clamp(
                        Mathf.RoundToInt(breakers[index].y), 0, (int)BreakerPhase.Dissipated);
                    var curl = PhaseCurl(phase);
                    if (curl <= 0f || rollers[index] < MinRollerEnergy ||
                        hydrodynamics[index].x > MaxBreakingDepth)
                    {
                        continue;
                    }

                    var score = curl * (0.5f + rollers[index]);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestZ = z;
                        bestCurl = curl;
                    }
                }

                if (bestZ < 0)
                {
                    continue;
                }

                var crestIndex = bestZ * grid.Width + x;
                var direction = new Vector2(breakers[crestIndex].z, breakers[crestIndex].w);
                direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.up;
                var eta = hydrodynamics[crestIndex].w;
                var crestZ = grid.CellToWorld(x, bestZ).y;
                SeekCrestPeak(grid, hydrodynamics, x, bestZ, direction, ref crestZ, ref eta);
                if (eta < MinCrestEta)
                {
                    continue;
                }

                var faceHeight = FaceHeight(grid, hydrodynamics, x, bestZ, direction, eta);
                columns[x] = new LipColumn
                {
                    HasLip = true,
                    CrestZ = crestZ,
                    Eta = eta,
                    // Vertical radius ~ 70% of the face: the thrown lip of a
                    // plunging breaker spans most of the face height.
                    Radius = Mathf.Clamp(faceHeight * 0.7f, MinRadius, MaxRadius),
                    // Only a real face throws a lip: the curl ramps in over
                    // 0.3-0.9 m of face height, so knee-high crumblers stay bald
                    // instead of ringing the pool with flat collars.
                    Curl = bestCurl * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, faceHeight)),
                    Direction = direction
                };
            }
        }

        public static void BuildMesh(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles)
        {
            vertices.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();

            var stripStart = -1;
            for (var x = 0; x <= columns.Length; x++)
            {
                var valid = x < columns.Length && columns[x].HasLip && columns[x].Curl >= MinCurl;
                var splits = valid && stripStart >= 0 &&
                             Mathf.Abs(columns[x].CrestZ - columns[x - 1].CrestZ) > MaxNeighborZGap;
                if (valid && !splits)
                {
                    if (stripStart < 0)
                    {
                        stripStart = x;
                    }

                    continue;
                }

                if (stripStart >= 0)
                {
                    EmitStrip(grid, columns, stripStart, x - 1, vertices, normals, uvs, triangles);
                }

                stripStart = splits ? x : -1;
            }
        }

        private static void EmitStrip(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            int first,
            int last,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles)
        {
            if (last - first + 1 < MinStripColumns)
            {
                return;
            }

            var rows = ProfileSteps + 1;
            var baseIndex = vertices.Count;
            for (var x = first; x <= last; x++)
            {
                var column = columns[x];
                var lift = AttachLift + column.Radius * CurlLift * column.Curl;
                var anchor = new Vector3(grid.CellToWorld(x, 0).x, column.Eta + lift, column.CrestZ);
                var forward = new Vector3(column.Direction.x, 0f, column.Direction.y);
                var along = (x - first) / (float)Mathf.Max(1, last - first);
                for (var row = 0; row < rows; row++)
                {
                    var t = row / (float)ProfileSteps;
                    var theta = t * MaxCurlAngle * column.Curl;
                    var position = anchor
                                   + forward * (column.Radius * ForwardAspect * (Mathf.Sin(theta) + ForwardThrow * t))
                                   + Vector3.up * (column.Radius * (Mathf.Cos(theta) - 1f));
                    vertices.Add(position);
                    // Ellipse normal: (b·sinθ, a·cosθ) up to scale.
                    normals.Add((forward * Mathf.Sin(theta) + Vector3.up * (Mathf.Cos(theta) * ForwardAspect)).normalized);
                    uvs.Add(new Vector2(along, t));
                }
            }

            for (var x = 0; x < last - first; x++)
            {
                for (var row = 0; row < ProfileSteps; row++)
                {
                    var a = baseIndex + x * rows + row;
                    var b = a + rows;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(b + 1);
                }
            }
        }

        private static void SeekCrestPeak(
            in WaveGridDescriptor grid,
            IReadOnlyList<Vector4> hydrodynamics,
            int x,
            int z,
            Vector2 direction,
            ref float crestZ,
            ref float eta)
        {
            // Bilinear sampling at half-cell probe steps: nearest-cell reads
            // quantize CrestZ/Eta to the grid, and neighbor columns landing on
            // different cells serrate the strip into stair-steps.
            var fineSteps = CrestSearchSteps * 2;
            var world = grid.CellToWorld(x, z);
            var bestEta = eta;
            var bestPosition = world;
            for (var step = -fineSteps; step <= fineSteps; step++)
            {
                var probe = world + direction * (CrestSearchDistance * step / fineSteps);
                if (!grid.Contains(probe))
                {
                    continue;
                }

                var sample = SampleEta(grid, hydrodynamics, probe);
                if (sample > bestEta)
                {
                    bestEta = sample;
                    bestPosition = probe;
                }
            }

            // Walk from the peak to the shoreward edge of the crest plateau so
            // the lip hangs over the face.
            var anchorPosition = bestPosition;
            var anchorEta = bestEta;
            for (var step = 1; step <= fineSteps * 2; step++)
            {
                var probe = bestPosition + direction * (CrestSearchDistance * step / fineSteps);
                if (!grid.Contains(probe))
                {
                    break;
                }

                var sample = SampleEta(grid, hydrodynamics, probe);
                if (sample < bestEta * PlateauEdgeFraction)
                {
                    break;
                }

                anchorPosition = probe;
                anchorEta = sample;
            }

            crestZ = anchorPosition.y;
            eta = anchorEta;
        }

        private static float SampleEta(
            in WaveGridDescriptor grid,
            IReadOnlyList<Vector4> hydrodynamics,
            Vector2 world)
        {
            var local = world - grid.Origin;
            var fx = Mathf.Clamp(local.x / grid.CellSize.x, 0f, grid.Width - 1f);
            var fz = Mathf.Clamp(local.y / grid.CellSize.y, 0f, grid.Height - 1f);
            var x0 = Mathf.Min((int)fx, grid.Width - 2);
            var z0 = Mathf.Min((int)fz, grid.Height - 2);
            var tx = fx - x0;
            var tz = fz - z0;
            var bottom = Mathf.Lerp(
                hydrodynamics[z0 * grid.Width + x0].w,
                hydrodynamics[z0 * grid.Width + x0 + 1].w,
                tx);
            var top = Mathf.Lerp(
                hydrodynamics[(z0 + 1) * grid.Width + x0].w,
                hydrodynamics[(z0 + 1) * grid.Width + x0 + 1].w,
                tx);
            return Mathf.Lerp(bottom, top, tz);
        }

        private static float FaceHeight(
            in WaveGridDescriptor grid,
            IReadOnlyList<Vector4> hydrodynamics,
            int x,
            int z,
            Vector2 direction,
            float crestEta)
        {
            var world = grid.CellToWorld(x, z);
            var minEta = crestEta;
            for (var step = 1; step <= FaceSearchSteps; step++)
            {
                var probe = world + direction * (FaceSearchDistance * step / FaceSearchSteps);
                if (!grid.Contains(probe))
                {
                    break;
                }

                minEta = Mathf.Min(minEta, SampleEta(grid, hydrodynamics, probe));
            }

            return Mathf.Max(0f, crestEta - minEta);
        }

        // Onset deliberately excluded: it flags steepening swells that have not
        // broken yet, and drawing on them paints a false lip line across open
        // water. The curl belongs to the tracked breaker only.
        private static float PhaseCurl(BreakerPhase phase)
        {
            switch (phase)
            {
                case BreakerPhase.Active: return 1f;
                case BreakerPhase.Collapsing: return 0.55f;
                default: return 0f;
            }
        }
    }
}
