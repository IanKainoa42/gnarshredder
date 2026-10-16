using System;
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

        /// <summary>World z of the shoreward edge of the crest plateau — where
        /// the face starts dropping and the lip roots.</summary>
        public float CrestZ;

        /// <summary>Surface height at <see cref="CrestZ"/>.</summary>
        public float Eta;

        /// <summary>Vertical semi-axis of the tube.</summary>
        public float Radius;

        /// <summary>0..1 strength of the lip. Every drawn column throws the
        /// full profile; the curl, faded over the last
        /// <see cref="BarrelLipBuilder.FaceFeatherColumns"/> of a strip, scales
        /// the tube about the plateau edge, so a strip shrinks to a point at its
        /// ends instead of un-throwing into a flat wedge. The same faded curl is
        /// the water shader's face-remap strength.</summary>
        public float Curl;

        /// <summary>Horizontal distance from <see cref="CrestZ"/> to the
        /// trough ahead of the face, metres along the travel direction.</summary>
        public float FaceLength;

        /// <summary>Surface height at that trough.</summary>
        public float TroughEta;

        public Vector2 Direction;
    }

    /// <summary>
    /// Builds a real overturning-lip surface from the cached wave field. The
    /// water heightfield is single-valued and can never fold over itself, so
    /// the barrel is a separate mesh: for each grid column the strongest
    /// breaking cell anchors a curl that rises out of the drawn water at the
    /// plateau edge, jacks above it, throws forward along an ellipse and
    /// plunges onto the trough, with a skin over its back that runs down to
    /// the water behind the crest.
    /// The same per-column face measurements also drive the water surface's
    /// face remap (<see cref="WriteFaceColumns"/>), so the wall under the lip
    /// stands up vertical instead of sloping away as a mound. Pure geometry —
    /// reads sim state only, writes nothing back.
    /// </summary>
    public static class BarrelLipBuilder
    {
        public const int ProfileSteps = 20;

        public const float DefaultMaxSweepDegrees = 315f;
        public const float DefaultThrowFraction = 1.30f;
        public const float DefaultMaxAspect = 2.5f;
        public const float DefaultMinAspect = 1.6f;
        public const float DefaultRadiusPerFace = 0.52f;
        public const float DefaultRunTaperEnd = 14f;

        /// <summary>Ellipse angle the sweep is measured from, 195°. The lip used
        /// to root there, on the face under the crest, hiding its seam in the
        /// water; it now rises out of the drawn surface at the plateau edge, and
        /// this angle only keeps the throw -- and uv.y along it, which the
        /// plunge foam and shredding key on -- where they always were.</summary>
        public const float RootAngle = 195f * Mathf.Deg2Rad;

        /// <summary>Rows in the skin over the back of the lip, from the water
        /// behind the crest up to the apex.</summary>
        public const int BackSkinSteps = 8;

        /// <summary>How far behind the plateau edge the back skin roots, in
        /// horizontal throws. It arrives level at the apex, as the tube does,
        /// and must bend over it no tighter than the tube's inner wall: a
        /// smooth ramp off the water much shorter than 1.45 throws dips
        /// through the lip it is covering.</summary>
        public const float BackSkinReach = 1.6f;

        /// <summary>Rows of each column's inner wall: the back of the tube from
        /// the apex down to where it roots in the drawn face at
        /// <see cref="RootAngle"/>, the last row diving past it.</summary>
        public const int InnerWallSteps = 10;

        /// <summary>The inner wall's last row dives this far past
        /// <see cref="RootAngle"/> under the drawn face, so its seam lies under
        /// the water rather than on it.</summary>
        public const float InnerWallOverlap = 8f * Mathf.Deg2Rad;

        /// <summary>How far outside the ellipse, as a share of its radii, that
        /// last row sits: the drawn face lies on the ellipse there, so outside
        /// it is under the water.</summary>
        public const float InnerWallDive = 0.05f;

        private static float _maxSweepDegrees = DefaultMaxSweepDegrees;

        /// <summary>How far around the ellipse a fully thrown lip sweeps from
        /// the root in degrees (default 290°). Sets <see cref="MaxSweep"/>.</summary>
        public static float MaxSweepDegrees
        {
            get => _maxSweepDegrees;
            set
            {
                _maxSweepDegrees = value;
                MaxSweep = value * Mathf.Deg2Rad;
            }
        }

        /// <summary>How far around the ellipse a fully thrown lip sweeps from
        /// the root: 290° by default, over the top and down to -90° — plunging
        /// directly into the water surface of the trough.</summary>
        public static float MaxSweep = DefaultMaxSweepDegrees * Mathf.Deg2Rad;

        /// <summary>Tube centre sits this many horizontal semi-axes ahead of
        /// the plateau edge, so the apex and the plunge both land that far out.</summary>
        public const float CentreForward = 1.20f;

        public const float MinCurl = 0.03f;
        public const float MinRadius = 0.25f;

        /// <summary>Runaway guard on the vertical semi-axis, not a size setting.
        /// It was 4.2, which a 5 m swell reaches at a Lip Height of 0.75 and
        /// under -- so at the top of that dial a 5 m wave and a 3 m wave threw
        /// exactly the same tube, both pinned here. Raised clear of the top of
        /// the swell slider at the top of the dial so the curl grows with the
        /// wave over the whole range instead of flattening out partway up
        /// it.</summary>
        public const float MaxRadius = 9.0f;

        /// <summary>Horizontal semi-axis as a fraction of the measured face
        /// length. Face length is the run of the shoaling slope, not the size of
        /// the wave on it, so tying the throw tightly to it lets a long gentle
        /// face fling a lip half the pool long. Kept well under 1 so the slope
        /// only shades the throw the wave height already sets.</summary>
        public static float ThrowFraction = DefaultThrowFraction;

        /// <summary>Bounds on the horizontal semi-axis relative to the vertical
        /// one: never rounder than 1.6:1, heaving out to 3.35:1 for cavernous
        /// barrels.</summary>
        public static float MinAspect = DefaultMinAspect;
        public static float MaxAspect = DefaultMaxAspect;

        /// <summary>Crest z jumps beyond this between neighbor columns split the strip.
        /// Kept tight: bridging bigger offsets builds shear walls running down the
        /// face that read as a lip rotated 90 degrees into the wave.</summary>
        public const float MaxNeighborZGap = 2f;

        /// <summary>Strips narrower than this draw nothing: no tube, no face
        /// remap, no spray, and so no knockdown. Seven is the narrowest strip
        /// whose middle column reaches full strength under the
        /// <see cref="FaceFeatherColumns"/> fade (0, ⅓, ⅔, 1, ⅔, ⅓, 0) — a
        /// shorter run only ever drew a ⅓–⅔ bump. In columns, so about 2.2 m
        /// on the Mac grid and 2.6 m on mobile.</summary>
        public const int MinStripColumns = 4;

        /// <summary>Two breaker cells in one column further apart than this
        /// along z are two crests (the ledge lip and the wave behind it, or a
        /// bore ahead of it), never one crest peeling: a crest at 45 degrees
        /// to the grid drifts under two metres across the whole coherence
        /// window. Looser than <see cref="MaxNeighborZGap"/> on purpose, since
        /// it is measured against columns up to six cells away.</summary>
        public const float SameCrestDistance = 3f;

        /// <summary>How far either side of a column its neighbours vote on
        /// which crest the column belongs to. The lip watch showed the raw
        /// columns alternating between two breakers — runs of three to seven
        /// on the wave in front, single columns where the scorer preferred a
        /// cell on the wave behind — and every such column split the strip
        /// twice. Wide enough that a run of two strays loses the vote.</summary>
        public const int CoherenceHalfWindow = 6;

        /// <summary>Holes in a strip up to this many columns are interpolated
        /// shut; on the Mac grid that is 1.25 m of crest. The classifier drops
        /// two- to five-column runs mid-lip every few frames, and one-column
        /// bridging left the rest as tears in the sheet.</summary>
        public const int MaxBridgeColumns = 4;

        /// <summary>Half width of the curl and radius box filter, in columns.
        /// Nine columns is about 2.8 m of crest: the tube's thickness and
        /// throw vary over that scale, the classifier's per-column strength
        /// does not, and the two three-tap passes left its steps as pleats.</summary>
        public const int WideSmoothHalfWidth = 4;

        /// <summary>A real breaker sheds roller energy; phase-flagged cells with
        /// none (transient flags on deep-water swell fronts) draw no lip.</summary>
        public const float MinRollerEnergy = 0.001f;

        /// <summary>Depth-limited breaking only: lips exist where shoaling makes
        /// the wave break, never on wave-maker fronts crossing the 7 m basin.
        /// This is the floor of that gate -- a 3 m swell breaks near 4 m of
        /// water, so it sits above that.</summary>
        public const float MaxBreakingDepth = 12.0f;

        /// <summary>A flat ceiling was the whole reason the biggest waves threw
        /// no curl. Breaking depth scales with the wave: a 5 m swell breaks
        /// near 6.5 m of water, so 4.5 m rejected every one of its breaking
        /// cells and the lip only appeared once the wave had been ground down
        /// into the shallows -- by which point its face was no taller than a
        /// 3 m swell's. Depth is admitted against the crest standing in it
        /// instead, which lets the ceiling grow with the swell while still
        /// rejecting the deep-basin fronts the flat gate existed to reject:
        /// those carry a crest far too low for their depth.</summary>
        public const float BreakingDepthPerCrest = 3.5f;

        /// <summary>The reef scales with the swell, and a deeper reef breaks in
        /// deeper water. Both halves of the gate above are metres measured on
        /// the reference 7 m basin, so they travel with it -- without this the
        /// scaled basin would reject every breaking cell it just created.</summary>
        public const float DefaultBreakingDepthScale = 1f;

        public static float BreakingDepthScale = DefaultBreakingDepthScale;

        /// <summary>A pitching crest stands above still water. Swash-zone bores
        /// sit at eta~0; anchoring curls there hides the whole profile under the
        /// surface and paints flat ribbons across the shallows.</summary>
        public const float MinCrestEta = 0.2f;

        /// <summary>Columns this close to the lateral walls never lip: the
        /// sidewall/sponge seam holds a permanently "breaking" cell that pins a
        /// fake curl to the edge of the pool.</summary>
        public const int EdgeMarginColumns = 2;

        /// <summary>The trough of a breaking wave sits up to a dozen meters
        /// shoreward of the crest; a short probe under-measures the face. A
        /// bigger swell has a longer face, so this reach is a live setting the
        /// probe can sweep -- too short and the biggest waves report a face no
        /// taller than a small one's, too long and the probe walks into the
        /// next wave's trough and over-measures every wave.</summary>
        public const float DefaultFaceSearchDistance = 12f;

        public static float FaceSearchDistance = DefaultFaceSearchDistance;

        private const int FaceSearchSteps = 16;

        /// <summary>The classifier flags the actively breaking cell, which rides
        /// the bore front partway down the face; the curl must hang from the
        /// crest peak behind it, so we probe this far seaward for the eta max.</summary>
        private const float CrestSearchDistance = 6f;

        private const int CrestSearchSteps = 8;

        /// <summary>How far seaward of the crest we look for the water deep
        /// enough that the wave had not yet broken there.</summary>
        private const float RunSearchDistance = 16f;

        private const int RunSearchSteps = 20;

        /// <summary>Distance a breaker has travelled past its breaking depth
        /// over which the lip fades out: throwing for the first few metres,
        /// then a collapsed lip and whitewater. Every cell along a bore front is
        /// "Active" for its 0.25 s, so phase alone paints a lip down the whole
        /// broken length of the wave; the run since breaking is what separates
        /// the pocket from a bore that has been running across the shelf.</summary>
        public const float RunTaperStart = 3f;

        public static float RunTaperEnd = DefaultRunTaperEnd;

        /// <summary>Vertical semi-axis per metre of face. The tube stands two
        /// radii off the trough, so this is half the height the lip reaches:
        /// 0.5 puts the top of the throw level with the crest that threw it.
        /// Anything larger draws a lip taller than its own wave.</summary>
        public static float RadiusPerFace = DefaultRadiusPerFace;

        public static void ResetToDefaults()
        {
            MaxSweepDegrees = DefaultMaxSweepDegrees;
            ThrowFraction = DefaultThrowFraction;
            MinAspect = DefaultMinAspect;
            MaxAspect = DefaultMaxAspect;
            RadiusPerFace = DefaultRadiusPerFace;
            RunTaperEnd = DefaultRunTaperEnd;
            FaceSearchDistance = DefaultFaceSearchDistance;
            BreakingDepthScale = DefaultBreakingDepthScale;
        }

        /// <summary>Solver crests are flat-topped: eta holds near the peak for
        /// meters shoreward before the face drops. The lip must hang from the
        /// shoreward edge of that plateau — anchoring at the eta max puts it at
        /// the BACK of the mound, floating over flat water.</summary>
        private const float PlateauEdgeFraction = 0.85f;

        public static void ExtractColumns(
            in WaveGridDescriptor grid,
            ReadOnlySpan<Vector4> hydrodynamics,
            ReadOnlySpan<float> bathymetry,
            ReadOnlySpan<Vector4> breakers,
            ReadOnlySpan<float> rollers,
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
                    // Cheapest rejection first. A cell with no breaker can never
                    // win the column and 99% of the grid has none, so reading
                    // hydrodynamics before that test paid for the whole grid:
                    // it cost 9 of the 10 ms this stage spent per frame.
                    var curl = PhaseCurl(WaveFieldCache.DecodePhase(breakers[index]));
                    if (curl <= 0f)
                    {
                        continue;
                    }

                    var roller = rollers[index];
                    if (roller < MinRollerEnergy)
                    {
                        continue;
                    }

                    var cell = hydrodynamics[index];
                    var ceiling = BreakingDepthScale *
                                  Mathf.Max(MaxBreakingDepth, cell.w * BreakingDepthPerCrest);
                    if (cell.x > ceiling)
                    {
                        continue;
                    }

                    var score = curl * (0.5f + roller);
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

                var anchor = new Vector2(grid.CellToWorld(x, 0).x, crestZ);
                MeasureFace(grid, hydrodynamics, anchor, direction, eta, out var troughEta, out var faceLength);
                var faceHeight = Mathf.Max(0f, eta - troughEta);
                var run = RunSinceBreaking(grid, bathymetry, anchor, direction, eta);
                var freshness = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RunTaperStart, RunTaperEnd, run));
                // Only a real face throws a lip: the curl ramps in over
                // 0.3-0.9 m of face height, so knee-high crumblers stay bald
                // instead of ringing the pool with flat collars. And only a
                // fresh break throws one: past the run taper it is whitewater.
                var strength = bestCurl * freshness *
                               Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, faceHeight));
                if (strength < MinCurl)
                {
                    // Not a lip column at all. Reporting it as one with a
                    // sub-threshold curl let old shelf bores seed the renderer's
                    // smoothed state with their shoreward crest, so the next
                    // fresh lip in the column slid in from the beach instead of
                    // pitching out where it broke.
                    continue;
                }

                columns[x] = new LipColumn
                {
                    HasLip = true,
                    CrestZ = crestZ,
                    Eta = eta,
                    Radius = Mathf.Clamp(faceHeight * RadiusPerFace, MinRadius, MaxRadius),
                    Curl = strength,
                    FaceLength = faceLength,
                    TroughEta = troughEta,
                    Direction = direction
                };
            }
        }

        /// <summary>Along-crest continuity, run on the raw columns before the
        /// time envelope: columns whose crest disagrees with most of their
        /// neighbours are handed to those neighbours, then any hole up to
        /// <see cref="MaxBridgeColumns"/> wide between columns on one crest is
        /// interpolated shut. A real lip is one sheet; the per-column scorer
        /// tears it whenever a second breaker shares the column or a cell
        /// drops out of the classifier for a frame.</summary>
        /// <param name="scratch">Work buffer at least as long as
        /// <paramref name="columns"/>; overwritten.</param>
        public static void KnitAlongCrest(LipColumn[] columns, LipColumn[] scratch)
        {
            RejectStrayCrests(columns, scratch);
            BridgeGaps(columns);
        }

        /// <summary>Majority vote over <see cref="CoherenceHalfWindow"/>
        /// columns each side: a lip column that fewer neighbours share a
        /// crest with than disagree with is cleared, so the bridge can fill
        /// it from the crest its neighbours are on. Ties keep the column; a
        /// true one-to-one alternation has no majority to hand it to.</summary>
        private static void RejectStrayCrests(LipColumn[] columns, LipColumn[] scratch)
        {
            System.Array.Copy(columns, scratch, columns.Length);
            for (var x = 0; x < columns.Length; x++)
            {
                if (!scratch[x].HasLip)
                {
                    continue;
                }

                var agree = 0;
                var disagree = 0;
                var first = Mathf.Max(0, x - CoherenceHalfWindow);
                var last = Mathf.Min(columns.Length - 1, x + CoherenceHalfWindow);
                for (var k = first; k <= last; k++)
                {
                    if (k == x || !scratch[k].HasLip)
                    {
                        continue;
                    }

                    if (Mathf.Abs(scratch[k].CrestZ - scratch[x].CrestZ) <= SameCrestDistance)
                    {
                        agree++;
                    }
                    else
                    {
                        disagree++;
                    }
                }

                if (disagree > agree)
                {
                    columns[x] = default;
                }
            }
        }

        /// <summary>Interpolates every field across holes of one to
        /// <see cref="MaxBridgeColumns"/> columns whose two ends sit on the
        /// same crest. A hole between two crests, or one wider than that, stays
        /// a hole and splits the strip as before.</summary>
        private static void BridgeGaps(LipColumn[] columns)
        {
            var x = 0;
            while (x < columns.Length)
            {
                if (columns[x].HasLip || x == 0 || !columns[x - 1].HasLip)
                {
                    x++;
                    continue;
                }

                var end = x;
                while (end < columns.Length && !columns[end].HasLip)
                {
                    end++;
                }

                var gap = end - x;
                if (end >= columns.Length || gap > MaxBridgeColumns)
                {
                    x = end;
                    continue;
                }

                var left = columns[x - 1];
                var right = columns[end];
                if (Mathf.Abs(left.CrestZ - right.CrestZ) > SameCrestDistance)
                {
                    x = end;
                    continue;
                }

                for (var i = 0; i < gap; i++)
                {
                    var t = (i + 1f) / (gap + 1f);
                    var direction = Vector2.Lerp(left.Direction, right.Direction, t);
                    columns[x + i] = new LipColumn
                    {
                        HasLip = true,
                        CrestZ = Mathf.Lerp(left.CrestZ, right.CrestZ, t),
                        Eta = Mathf.Lerp(left.Eta, right.Eta, t),
                        Radius = Mathf.Lerp(left.Radius, right.Radius, t),
                        Curl = Mathf.Lerp(left.Curl, right.Curl, t),
                        FaceLength = Mathf.Lerp(left.FaceLength, right.FaceLength, t),
                        TroughEta = Mathf.Lerp(left.TroughEta, right.TroughEta, t),
                        Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : left.Direction
                    };
                }

                x = end;
            }
        }

        /// <summary>Box-filters curl and radius over up to
        /// <paramref name="halfWidth"/> columns each side, walking outward
        /// only while the columns stay on one crest — the same neighbour rule
        /// <see cref="BuildMesh"/> splits strips by — so a strip's thickness
        /// never bleeds across a split. Position fields are left to the tight
        /// three-tap passes: the crest must stay on the wave.</summary>
        public static void SmoothCurlAndRadius(LipColumn[] source, LipColumn[] destination, int halfWidth)
        {
            for (var x = 0; x < source.Length; x++)
            {
                var column = source[x];
                if (!column.HasLip)
                {
                    destination[x] = column;
                    continue;
                }

                var curl = column.Curl;
                var radius = column.Radius;
                var taps = 1;
                for (var k = x - 1; k >= 0 && k >= x - halfWidth && Joined(source, k, k + 1); k--)
                {
                    curl += source[k].Curl;
                    radius += source[k].Radius;
                    taps++;
                }

                for (var k = x + 1; k < source.Length && k <= x + halfWidth && Joined(source, k - 1, k); k++)
                {
                    curl += source[k].Curl;
                    radius += source[k].Radius;
                    taps++;
                }

                column.Curl = curl / taps;
                column.Radius = radius / taps;
                destination[x] = column;
            }
        }

        private static bool Joined(LipColumn[] columns, int a, int b)
        {
            return columns[a].HasLip && columns[b].HasLip &&
                   Mathf.Abs(columns[a].CrestZ - columns[b].CrestZ) <= MaxNeighborZGap;
        }

        /// <summary>Each strip writes its columns' tubes, root to plunge
        /// (<see cref="ProfileSteps"/> + 1 rows each), then its columns' back
        /// skins, water to apex (<see cref="BackSkinSteps"/> + 1 rows each),
        /// then its columns' inner walls, apex to the drawn face
        /// (<see cref="InnerWallSteps"/> + 1 rows each). Face, roof and curtain
        /// are one loop: the water's face remap pulls the face onto the same
        /// ellipse the wall roots in.</summary>
        /// <param name="water">The field the water shader is drawing. Both lip
        /// roots weld onto it; the default leaves them on the columns' own
        /// crest, over flat water at crest height.</param>
        /// <param name="crestLeads">World z each column's crest was led past the
        /// field in <paramref name="water"/>, so the weld reads that stale field
        /// where the crest actually was.</param>
        public static void BuildMesh(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            List<Vector2> uv2s = null,
            DrawnWaterField water = default,
            float[] crestLeads = null)
        {
            vertices.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();
            uv2s?.Clear();

            var stripStart = -1;
            for (var x = 0; x <= columns.Length; x++)
            {
                var valid = IsLipColumn(columns, x);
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
                    EmitStrip(grid, columns, stripStart, x - 1, vertices, normals, uvs, triangles, uv2s, water, crestLeads);
                }

                stripStart = splits ? x : -1;
            }
        }

        /// <summary>Horizontal semi-axis of a column's tube.</summary>
        public static float HorizontalRadius(in LipColumn column)
        {
            var min = Mathf.Min(MinAspect, MaxAspect);
            var max = Mathf.Max(MinAspect, MaxAspect);
            return Mathf.Clamp(
                column.FaceLength * ThrowFraction,
                column.Radius * min,
                column.Radius * max);
        }

        /// <summary>
        /// Packs the per-column face for the water shader: two rows of one
        /// pixel per grid column, <paramref name="pixels"/> holding both. Row 0:
        /// r = crest z, g = face length, b = remap strength (the curl, zero
        /// where no lip is drawn), a = trough eta. Row 1: r = the tube's
        /// horizontal radius, g = its vertical radius, b = crest eta. The
        /// shader pulls the face onto the tube's back wall from these;
        /// <see cref="DrawnWaterField.FaceRemap"/> mirrors it.
        /// </summary>
        public static void WriteFaceColumns(LipColumn[] columns, Color[] pixels)
        {
            var width = columns.Length;
            for (var x = 0; x < width; x++)
            {
                var column = columns[x];
                var strength = IsDrawn(columns, x) ? column.Curl * FaceFeather(columns, x) : 0f;
                if (strength > 0f)
                {
                    var wobble = OrganicWobble(x);
                    pixels[x] = new Color(column.CrestZ, column.FaceLength, strength, column.TroughEta);
                    pixels[width + x] = new Color(HorizontalRadius(column) * wobble, column.Radius * wobble, column.Eta, 0f);
                }
                else
                {
                    pixels[x] = Color.clear;
                    pixels[width + x] = Color.clear;
                }
            }
        }

        /// <summary>Subtle undulation of the tube's radii along the crest, so
        /// the lip does not read as a lathe. A function of the column alone so
        /// the mesh and the water's face remap wobble together.</summary>
        public static float OrganicWobble(int x)
        {
            return 1f + 0.035f * Mathf.Sin(x * 0.125f) + 0.015f * Mathf.Sin(x * 0.31f);
        }

        /// <summary>Columns over which the face-remap strength fades to zero at
        /// each end of a strip (and at a jump to a different crest).</summary>
        public const int FaceFeatherColumns = 3;

        /// <summary>Is a lip drawn in column <paramref name="x"/>, per the face
        /// texture the mesh was written with? The gate gameplay asks before
        /// letting a lip land on anybody: the strength carries the
        /// <see cref="FaceFeatherColumns"/> fade, so the one column at each end
        /// of a strip that draws nothing hits nobody, nor does a strip shorter
        /// than <see cref="MinStripColumns"/>, while every column that
        /// draws something hits with its column's own curl. Reading the faded
        /// strength *as* the curl would make a barrel three times weaker exactly
        /// at its shoulder, which is where it is ridden.</summary>
        public static bool DrawsLip(Color[] facePixels, int x)
        {
            return facePixels != null && x >= 0 && x < facePixels.Length && facePixels[x].b > 0f;
        }

        /// <summary>
        /// The water shader samples the column texture bilinearly, so between a
        /// lip pixel and a clear one it reads a crest z and face length blended
        /// toward zero — a phantom face metres from the real one, at half
        /// strength. The vertices that phantom grabbed sheared into flat wedges
        /// running along the crest off every strip end. Fading the strength out
        /// over the last columns of the strip leaves that blend no weight.
        /// </summary>
        private static float FaceFeather(LipColumn[] columns, int x)
        {
            var run = FaceFeatherColumns;
            for (var step = 1; step <= FaceFeatherColumns; step++)
            {
                if (!SameCrest(columns, x - step + 1, x - step) || !SameCrest(columns, x + step - 1, x + step))
                {
                    run = step - 1;
                    break;
                }
            }

            return run / (float)FaceFeatherColumns;
        }

        /// <summary>A lip column on a strip at least <see cref="MinStripColumns"/>
        /// wide — the one gate the mesh, the face texture, the spray and the
        /// knockdown all read, so a short run vanishes from every one.</summary>
        private static bool IsDrawn(LipColumn[] columns, int x)
        {
            if (!IsLipColumn(columns, x))
            {
                return false;
            }

            var run = 1;
            for (var left = x; run < MinStripColumns && SameCrest(columns, left, left - 1); left--)
            {
                run++;
            }

            for (var right = x; run < MinStripColumns && SameCrest(columns, right, right + 1); right++)
            {
                run++;
            }

            return run >= MinStripColumns;
        }

        private static bool IsLipColumn(LipColumn[] columns, int x)
        {
            return x >= 0 && x < columns.Length && columns[x].HasLip && columns[x].Curl >= MinCurl;
        }

        /// <summary>Neighbours on one strip — the split rule
        /// <see cref="BuildMesh"/> segments by.</summary>
        private static bool SameCrest(LipColumn[] columns, int a, int b)
        {
            return IsLipColumn(columns, a) && IsLipColumn(columns, b) &&
                   Mathf.Abs(columns[a].CrestZ - columns[b].CrestZ) <= MaxNeighborZGap;
        }

        /// <summary>Samples per column profile, dense enough that rows placed
        /// along it by arc length stay on the curve.</summary>
        private const int RiseSamples = 12;
        private const int ThrowSamples = 24;
        private const int SkinSamples = 16;
        private const float HalfPi = Mathf.PI * 0.5f;

        /// <summary>The back skin clears the tube's inner wall by this share of
        /// the jack at the plateau edge, closing to nothing at the apex, and
        /// the water behind the crest by the smaller one. Shares, not metres,
        /// so a partial curl stays an exact scale of the full one.</summary>
        private const float SkinThicknessPerJack = 0.1f;
        private const float SkinClearancePerJack = 0.04f;

        private static readonly Vector2[] ProfilePoints = new Vector2[RiseSamples + ThrowSamples + 1];
        private static readonly float[] ProfileArc = new float[RiseSamples + ThrowSamples + 1];
        private static readonly float[] ProfileUv = new float[RiseSamples + ThrowSamples + 1];
        private static readonly float[] ProfileWeld = new float[RiseSamples + ThrowSamples + 1];
        private static readonly List<Vector3> SkinVertices = new List<Vector3>();
        private static readonly List<Vector3> SkinNormals = new List<Vector3>();
        private static readonly List<Vector2> SkinUvs = new List<Vector2>();
        private static readonly List<Vector2> SkinUv2s = new List<Vector2>();
        private static readonly List<Vector3> WallVertices = new List<Vector3>();
        private static readonly List<Vector3> WallNormals = new List<Vector3>();
        private static readonly List<Vector2> WallUvs = new List<Vector2>();
        private static readonly List<Vector2> WallUv2s = new List<Vector2>();

        private static void EmitStrip(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            int first,
            int last,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            List<Vector2> uv2s,
            in DrawnWaterField water,
            float[] crestLeads)
        {
            if (last - first + 1 < MinStripColumns)
            {
                return;
            }

            var rows = ProfileSteps + 1;
            var skinRows = BackSkinSteps + 1;
            var wallRows = InnerWallSteps + 1;
            var baseIndex = vertices.Count;
            var welded = water.IsValid;
            // The water's neon rungs fall every fourth cell.
            var rungX = 4f * Mathf.Max(grid.CellSize.x, 1e-4f);
            var rungZ = 4f * Mathf.Max(grid.CellSize.y, 1e-4f);
            SkinVertices.Clear();
            SkinNormals.Clear();
            SkinUvs.Clear();
            SkinUv2s.Clear();
            WallVertices.Clear();
            WallNormals.Clear();
            WallUvs.Clear();
            WallUv2s.Clear();
            for (var x = first; x <= last; x++)
            {
                var column = columns[x];
                var forward = new Vector3(column.Direction.x, 0f, column.Direction.y);
                var worldX = grid.CellToWorld(x, 0).x;
                var along = (x - first) / (float)Mathf.Max(1, last - first);
                var organicWobble = OrganicWobble(x);
                var a = HorizontalRadius(column) * organicWobble;
                var b = column.Radius * organicWobble;
                var cellX = (worldX - grid.Origin.x) / rungX;
                var crestCellY = (column.CrestZ - grid.Origin.y) / rungZ;

                // The curl scales the whole profile about the plateau edge —
                // the point where the tube leaves the water. Scaling the sweep
                // angle instead left partially-curled columns as short arcs
                // while their neighbours reached the trough, and the surface
                // joining them was a flat wedge several metres long along the
                // crest: the "triangles off the peak", one at each strip end.
                // The scale fades over the strip's last columns exactly as the
                // water's face remap and the splash sparks do: thrown at its
                // full curl, every strip end stood open like a cut pipe and a
                // three-column run was a full-height fin beside the barrel.
                var pivot = new Vector3(worldX, column.Eta, column.CrestZ);
                var faceStrength = IsDrawn(columns, x) ? column.Curl * FaceFeather(columns, x) : 0f;
                var scale = Mathf.Clamp01(faceStrength);

                // The weld. The pivot is the crest the columns measured, not
                // the one on screen: the shader nudges, stands up and chops that
                // surface, and the cache it was measured in is a readback the
                // crest has since run ahead of. Row 0 goes where the water is
                // drawn and the offset fades out by the apex, so the throw and
                // the plunge -- which the splash particles also trace -- stay put.
                var lead = crestLeads != null && x < crestLeads.Length ? crestLeads[x] : 0f;
                var weld = Vector3.zero;
                var rootNormal = Vector3.Normalize(Vector3.up * 0.85f + forward * 0.52f);
                if (welded)
                {
                    var cachedCrest = new Vector2(worldX, column.CrestZ - lead);
                    var drawn = water.Sample(
                        cachedCrest,
                        new Color(cachedCrest.y, column.FaceLength, faceStrength, column.TroughEta),
                        new Color(a, b, column.Eta, 0f));
                    weld = drawn.Position + new Vector3(0f, 0f, lead) - pivot;
                    // Shade from the plateau side: right at the edge the remap
                    // steepens the drawn normal twelvefold, and it flips between
                    // up and shoreward as the crest crosses cells.
                    rootNormal = water.Sample(cachedCrest).Normal;
                }

                // A column fading out folds onto the water it rises from. Its
                // crest is the last one the lip measured, which a decaying lip
                // keeps while the wave under it falls away: welded at the root
                // and shrunk to nothing above, it hung a needle up to 1.7 m
                // tall from the water to that crest.
                pivot += weld * (1f - scale);
                weld *= scale;

                var profileEnd = BuildFrontProfile(column, a, b, out var apexT);
                var profileArc = ProfileArc[profileEnd];
                // Read before EmitBackSkin: the skin reuses ProfilePoints.
                var apex = ProfilePoints[RiseSamples];
                var apexArc = ProfileArc[RiseSamples];
                var segment = 0;
                for (var row = 0; row < rows; row++)
                {
                    var fraction = row / (float)ProfileSteps;
                    var blend = Locate(profileEnd, fraction, ref segment);
                    var local = Vector2.LerpUnclamped(ProfilePoints[segment], ProfilePoints[segment + 1], blend);
                    var t = Mathf.LerpUnclamped(ProfileUv[segment], ProfileUv[segment + 1], blend);
                    var weldWeight = Mathf.LerpUnclamped(ProfileWeld[segment], ProfileWeld[segment + 1], blend);
                    vertices.Add(pivot + (forward * local.x + Vector3.up * local.y) * scale + weld * weldWeight);
                    normals.Add(BlendNormal(
                        rootNormal, ProfileNormal(profileEnd, segment, forward), Mathf.SmoothStep(0f, 1f, t / 0.20f)));
                    uvs.Add(new Vector2(along, t));
                    uv2s?.Add(new Vector2(cellX, RungCoordinate(crestCellY, profileArc * fraction * scale, fraction, rungZ)));
                }

                var apexFraction = profileArc > 1e-6f ? apexArc / profileArc : 0f;
                var apexCellY = RungCoordinate(crestCellY, apexArc * scale, apexFraction, rungZ);
                EmitBackSkin(
                    grid, column, water, pivot, forward, apex, scale, lead, along, apexT,
                    cellX, apexCellY, rungX, rungZ);
                EmitInnerWall(column, pivot, forward, a, b, scale, along, apexT, cellX, apexCellY, rungZ);
            }

            vertices.AddRange(SkinVertices);
            normals.AddRange(SkinNormals);
            uvs.AddRange(SkinUvs);
            uv2s?.AddRange(SkinUv2s);
            vertices.AddRange(WallVertices);
            normals.AddRange(WallNormals);
            uvs.AddRange(WallUvs);
            uv2s?.AddRange(WallUv2s);

            var stripColumns = last - first + 1;
            AddRowGrid(triangles, baseIndex, stripColumns, rows);
            AddRowGrid(triangles, baseIndex + stripColumns * rows, stripColumns, skinRows);
            AddRowGrid(triangles, baseIndex + stripColumns * (rows + skinRows), stripColumns, wallRows);
        }

        /// <summary>
        /// The inside of the tube: the back of the lip ellipse from its apex
        /// round to <see cref="RootAngle"/>, where the water's face remap has
        /// pulled the face onto the same ellipse, and one row on past it under
        /// that face. Before this the roof was the front strip's lid alone and
        /// the water stood as a wall at the plateau edge, so from inside the
        /// barrel was a D with a kink where the two met; the wall closes the
        /// loop face, roof, curtain in one curve. Scaled about the pivot by the
        /// curl exactly as the front strip and the remap are.
        /// </summary>
        private static void EmitInnerWall(
            in LipColumn column,
            Vector3 pivot,
            Vector3 forward,
            float a,
            float b,
            float scale,
            float along,
            float apexT,
            float cellX,
            float apexCellY,
            float rungZ)
        {
            var centre = new Vector2(a * CentreForward, column.TroughEta + b - column.Eta);
            var apex = centre + new Vector2(0f, b);
            var arc = 0f;
            var previous = apex;
            for (var row = 0; row <= InnerWallSteps; row++)
            {
                var fraction = row / (float)InnerWallSteps;
                var theta = row < InnerWallSteps
                    ? Mathf.LerpUnclamped(HalfPi, RootAngle, row / (float)(InnerWallSteps - 1))
                    : RootAngle + InnerWallOverlap;
                // The drawn face lies on the ellipse below the root, so the
                // dive row sits a little outside it: under the water, not
                // fighting it.
                var radial = row < InnerWallSteps ? 1f : 1f + InnerWallDive;
                var local = centre + new Vector2(a * Mathf.Cos(theta), b * Mathf.Sin(theta)) * radial;
                arc += Vector2.Distance(previous, local);
                previous = local;
                // The ellipse's inward normal: the visible side is the inside.
                var inward = -new Vector2(Mathf.Cos(theta) / a, Mathf.Sin(theta) / b).normalized;
                WallVertices.Add(pivot + (forward * local.x + Vector3.up * local.y) * scale);
                WallNormals.Add(forward * inward.x + Vector3.up * inward.y);
                WallUvs.Add(new Vector2(along, apexT * (1f - fraction)));
                WallUv2s.Add(new Vector2(cellX, apexCellY - arc * scale / rungZ));
            }
        }

        /// <summary>
        /// One column's tube at full throw, in (forward, up) metres from the
        /// plateau edge. The rise is the inner wall: out of the water at the
        /// edge, straight up the face the remap has stood vertical, and over
        /// level into the apex. The throw is the original ellipse from its apex
        /// to the plunge. Returns the last sample's index; the apex is sample
        /// <see cref="RiseSamples"/>.
        /// </summary>
        private static int BuildFrontProfile(in LipColumn column, float a, float b, out float apexT)
        {
            var centre = new Vector2(a * CentreForward, column.TroughEta + b - column.Eta);
            var sweep = Mathf.Max(MaxSweep, 1e-3f);
            // The curl-angle dial floors at 160°, past the apex; if it ever
            // stopped short, the throw would collapse onto the apex.
            var endTheta = Mathf.Min(RootAngle - sweep, HalfPi);
            apexT = Mathf.Clamp01((RootAngle - HalfPi) / sweep);
            var apex = new Vector2(centre.x, centre.y + b);
            for (var k = 0; k <= RiseSamples; k++)
            {
                var p = k / (float)RiseSamples;
                Vector2 point;
                if (apex.y > 0f)
                {
                    var phi = Mathf.PI - p * HalfPi;
                    point = new Vector2(apex.x * (1f + Mathf.Cos(phi)), apex.y * Mathf.Sin(phi));
                }
                else
                {
                    // An apex at or under its crest has no wall to climb: ease over.
                    point = new Vector2(apex.x * p, apex.y * p * p * (3f - 2f * p));
                }

                ProfilePoints[k] = point;
                ProfileUv[k] = apexT * p;
                ProfileWeld[k] = 1f - Mathf.SmoothStep(0f, 1f, p);
                ProfileArc[k] = k == 0 ? 0f : ProfileArc[k - 1] + Vector2.Distance(ProfilePoints[k - 1], point);
            }

            for (var k = 1; k <= ThrowSamples; k++)
            {
                var theta = Mathf.LerpUnclamped(HalfPi, endTheta, k / (float)ThrowSamples);
                var index = RiseSamples + k;
                ProfilePoints[index] = centre + new Vector2(a * Mathf.Cos(theta), b * Mathf.Sin(theta));
                ProfileUv[index] = (RootAngle - theta) / sweep;
                ProfileWeld[index] = 0f;
                ProfileArc[index] = ProfileArc[index - 1] + Vector2.Distance(ProfilePoints[index - 1], ProfilePoints[index]);
            }

            return RiseSamples + ThrowSamples;
        }

        /// <summary>
        /// The back of the lip. The tube alone is a sheet one vertex thick, and
        /// from behind the wave it stood on the crest like a fin. This skin
        /// roots on the drawn water behind the plateau edge, ramps up the back
        /// of the wave and meets the tube at its apex on the same tangent, so
        /// from behind, crest and throw read as one surface. A lip that does
        /// not stand above its crest (Lip Height 0.5 puts the apex level with
        /// it) has no fin to hide, and the skin collapses to a point rather
        /// than lie coplanar with the water and fight it.
        /// </summary>
        private static void EmitBackSkin(
            in WaveGridDescriptor grid,
            in LipColumn column,
            in DrawnWaterField water,
            Vector3 pivot,
            Vector3 forward,
            Vector2 apex,
            float scale,
            float lead,
            float along,
            float apexT,
            float apexCellX,
            float apexCellY,
            float rungX,
            float rungZ)
        {
            var skinRows = BackSkinSteps + 1;
            var throwS = apex.x * scale;
            var jackS = apex.y * scale;
            var gate = DrawnWaterField.HlslSmoothStep(0.05f, 0.25f, apex.y / Mathf.Max(apex.x, 1e-4f));
            if (gate <= 0f)
            {
                var apexWorld = pivot + forward * throwS + Vector3.up * jackS;
                for (var row = 0; row < skinRows; row++)
                {
                    SkinVertices.Add(apexWorld);
                    SkinNormals.Add(Vector3.up);
                    SkinUvs.Add(new Vector2(along, apexT));
                    SkinUv2s.Add(new Vector2(apexCellX, apexCellY));
                }

                return;
            }

            var reach = Mathf.Max(BackSkinReach * apex.x, 2f * apex.y) * scale;
            var behind = new Vector2(pivot.x, pivot.z) - column.Direction * reach;
            var welded = water.IsValid;
            var rootY = 0f;
            var rootSlope = 0f;
            var rootResidual = Vector3.zero;
            var rootNormal = Vector3.up;
            if (welded)
            {
                var drawn = water.Sample(new Vector2(behind.x, behind.y - lead));
                var root = drawn.Position + new Vector3(0f, 0f, lead);
                rootY = root.y - pivot.y;
                rootSlope = Mathf.Clamp(Vector2.Dot(drawn.Gradient, column.Direction), -0.5f, 1f);
                rootResidual = root - (pivot - forward * reach + Vector3.up * rootY);
                rootNormal = drawn.Normal;
            }

            // A Hermite ramp that leaves the water on its own slope and arrives
            // level at the apex, lifted wherever it would cut the tube's inner
            // wall or dip under the water behind the crest.
            var span = reach + throwS;
            for (var k = 0; k <= SkinSamples; k++)
            {
                var q = k / (float)SkinSamples;
                var q2 = q * q;
                var q3 = q2 * q;
                var offset = -reach + span * q;
                var y = rootY * (2f * q3 - 3f * q2 + 1f) +
                        rootSlope * span * (q3 - 2f * q2 + q) +
                        jackS * (3f * q2 - 2f * q3);
                if (k > 0)
                {
                    float floor;
                    if (offset >= 0f)
                    {
                        var towardApex = offset / Mathf.Max(throwS, 1e-4f) - 1f;
                        floor = jackS * Mathf.Sqrt(Mathf.Max(0f, 1f - towardApex * towardApex)) +
                                SkinThicknessPerJack * jackS * Mathf.Clamp01(-towardApex);
                    }
                    else
                    {
                        var ground = welded
                            ? water.RawEta(new Vector2(pivot.x + forward.x * offset, pivot.z + forward.z * offset - lead)) - pivot.y
                            : 0f;
                        floor = ground + SkinClearancePerJack * jackS * Mathf.SmoothStep(0f, 1f, q / 0.25f);
                    }

                    // Past the gate the ramp stands on its own; inside it the
                    // skin settles onto the floor as the jack falls away.
                    y = floor + gate * Mathf.Max(0f, y - floor);
                }

                ProfilePoints[k] = new Vector2(offset, y);
                ProfileWeld[k] = 1f - Mathf.SmoothStep(0f, 1f, q);
                ProfileArc[k] = k == 0 ? 0f : ProfileArc[k - 1] + Vector2.Distance(ProfilePoints[k - 1], ProfilePoints[k]);
            }

            var rootCellX = (behind.x - grid.Origin.x) / rungX;
            var rootCellY = (behind.y - grid.Origin.y) / rungZ;
            var segment = 0;
            for (var row = 0; row < skinRows; row++)
            {
                var fraction = row / (float)BackSkinSteps;
                var blend = Locate(SkinSamples, fraction, ref segment);
                var local = Vector2.LerpUnclamped(ProfilePoints[segment], ProfilePoints[segment + 1], blend);
                var weldWeight = Mathf.LerpUnclamped(ProfileWeld[segment], ProfileWeld[segment + 1], blend);
                SkinVertices.Add(pivot + forward * local.x + Vector3.up * local.y + rootResidual * weldWeight);
                SkinNormals.Add(BlendNormal(
                    rootNormal, ProfileNormal(SkinSamples, segment, forward), Mathf.SmoothStep(0f, 1f, fraction / 0.3f)));
                SkinUvs.Add(new Vector2(along, apexT * fraction));
                SkinUv2s.Add(new Vector2(
                    Mathf.LerpUnclamped(rootCellX, apexCellX, fraction),
                    Mathf.LerpUnclamped(rootCellY, apexCellY, fraction)));
            }
        }

        /// <summary>Walks <paramref name="segment"/> forward to the profile span
        /// holding <paramref name="fraction"/> of the arc; returns the blend
        /// within it.</summary>
        private static float Locate(int last, float fraction, ref int segment)
        {
            var target = ProfileArc[last] * fraction;
            while (segment < last - 1 && ProfileArc[segment + 1] < target)
            {
                segment++;
            }

            var span = ProfileArc[segment + 1] - ProfileArc[segment];
            return span > 1e-6f ? Mathf.Clamp01((target - ProfileArc[segment]) / span) : 0f;
        }

        /// <summary>Unit normal of a profile span, turned off its tangent to
        /// the outside of the tube -- and, on the back skin, up off the wave.</summary>
        private static Vector3 ProfileNormal(int last, int segment, Vector3 forward)
        {
            var tangent = ProfilePoints[segment + 1] - ProfilePoints[segment];
            for (var widen = 1; tangent.sqrMagnitude < 1e-12f && widen <= last; widen++)
            {
                tangent = ProfilePoints[Mathf.Min(last, segment + 1 + widen)] - ProfilePoints[Mathf.Max(0, segment - widen)];
            }

            if (tangent.sqrMagnitude < 1e-12f)
            {
                return Vector3.up;
            }

            tangent.Normalize();
            return forward * -tangent.y + Vector3.up * tangent.x;
        }

        /// <summary>Blends the water's normal at a weld into the profile's. The
        /// two can face opposite ways -- water up, the inner wall back toward
        /// the sea -- and a straight lerp between them passes through zero, so
        /// the blend bows through up.</summary>
        private static Vector3 BlendNormal(Vector3 water, Vector3 profile, float blend)
        {
            return Vector3.Normalize(
                Vector3.LerpUnclamped(water, profile, blend) + Vector3.up * (2f * blend * (1f - blend)));
        }

        /// <summary>Neon rung coordinate along a profile: starts on the water's
        /// own rung at the root, advances one rung per rung spacing of arc
        /// there, and tightens toward the plunge as the throw accelerates.</summary>
        private static float RungCoordinate(float rootCell, float arc, float fraction, float rungSpacing)
        {
            return rootCell + arc / rungSpacing * (1f + 0.85f * fraction * fraction);
        }

        private static void AddRowGrid(List<int> triangles, int baseIndex, int columnCount, int rows)
        {
            for (var x = 0; x < columnCount - 1; x++)
            {
                for (var row = 0; row < rows - 1; row++)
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
            ReadOnlySpan<Vector4> hydrodynamics,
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
            ReadOnlySpan<Vector4> hydrodynamics,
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

        /// <summary>
        /// Probes shoreward from the plateau edge for the trough: the lowest
        /// surface within reach, and how far away it sits. The first probe to
        /// reach the minimum wins, so flat water ahead reads as a short face.
        /// </summary>
        private static void MeasureFace(
            in WaveGridDescriptor grid,
            ReadOnlySpan<Vector4> hydrodynamics,
            Vector2 anchor,
            Vector2 direction,
            float crestEta,
            out float troughEta,
            out float faceLength)
        {
            troughEta = crestEta;
            faceLength = FaceSearchDistance / FaceSearchSteps;
            for (var step = 1; step <= FaceSearchSteps; step++)
            {
                var distance = FaceSearchDistance * step / FaceSearchSteps;
                var probe = anchor + direction * distance;
                if (!grid.Contains(probe))
                {
                    break;
                }

                var sample = SampleEta(grid, hydrodynamics, probe);
                if (sample < troughEta)
                {
                    troughEta = sample;
                    faceLength = distance;
                }
            }
        }

        /// <summary>
        /// Distance the breaker has run past its breaking depth: probes seaward
        /// from the anchor for the first still-water depth at which the crest's
        /// onset ratio (2 eta / total depth, the classifier's H/d proxy) would
        /// not yet have tripped. A crest sitting right at that depth just broke;
        /// one many metres shoreward of it is a bore that broke a while ago.
        /// </summary>
        private static float RunSinceBreaking(
            in WaveGridDescriptor grid,
            ReadOnlySpan<float> bathymetry,
            Vector2 anchor,
            Vector2 direction,
            float crestEta)
        {
            var breakDepth = Mathf.Max(0f, crestEta) * (2f / BreakerParameters.Default.OnsetRatio - 1f);
            for (var step = 0; step <= RunSearchSteps; step++)
            {
                var distance = RunSearchDistance * step / RunSearchSteps;
                var probe = anchor - direction * distance;
                if (!grid.Contains(probe))
                {
                    break;
                }

                if (SampleDepth(grid, bathymetry, probe) >= breakDepth)
                {
                    return distance;
                }
            }

            return RunSearchDistance;
        }

        private static float SampleDepth(
            in WaveGridDescriptor grid,
            ReadOnlySpan<float> bathymetry,
            Vector2 world)
        {
            var local = world - grid.Origin;
            var fx = Mathf.Clamp(local.x / grid.CellSize.x, 0f, grid.Width - 1f);
            var fz = Mathf.Clamp(local.y / grid.CellSize.y, 0f, grid.Height - 1f);
            var x0 = Mathf.Min((int)fx, grid.Width - 2);
            var z0 = Mathf.Min((int)fz, grid.Height - 2);
            var tx = fx - x0;
            var tz = fz - z0;
            var bottom = Mathf.Lerp(bathymetry[z0 * grid.Width + x0], bathymetry[z0 * grid.Width + x0 + 1], tx);
            var top = Mathf.Lerp(bathymetry[(z0 + 1) * grid.Width + x0], bathymetry[(z0 + 1) * grid.Width + x0 + 1], tx);
            return Mathf.Lerp(bottom, top, tz);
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
