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
        /// full profile; the curl scales the tube about the plateau edge, so a
        /// strip shrinks to a point at its ends instead of un-throwing into a
        /// flat wedge. Also the water shader's face-remap strength.</summary>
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
    /// breaking cell anchors an elliptical curl that roots on the face below
    /// the crest, jacks above it, throws forward and plunges onto the trough.
    /// The same per-column face measurements also drive the water surface's
    /// face remap (<see cref="WriteFaceColumns"/>), so the wall under the lip
    /// stands up vertical instead of sloping away as a mound. Pure geometry —
    /// reads sim state only, writes nothing back.
    /// </summary>
    public static class BarrelLipBuilder
    {
        public const int ProfileSteps = 20;

        public const float DefaultMaxSweepDegrees = 290f;
        public const float DefaultThrowFraction = 0.87f;
        public const float DefaultMaxAspect = 2.68f;
        public const float DefaultMinAspect = 1.6f;
        public const float DefaultRadiusPerFace = 0.5f;
        public const float DefaultRunTaperEnd = 9f;

        /// <summary>Ellipse angle where the lip roots: 200°, on the face just
        /// below and behind the plateau edge, so the seam hides under the crest.</summary>
        public const float RootAngle = 200f * Mathf.Deg2Rad;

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
        /// the plateau edge. With the 200° root that buries the root ~0.2 a
        /// behind the edge.</summary>
        public const float CentreForward = 0.92f;

        public const float MinCurl = 0.08f;
        public const float MinRadius = 0.25f;

        /// <summary>Runaway guard on the vertical semi-axis, not a size setting.
        /// It was 4.2, which a 5 m swell reaches at a Lip Height of 0.75 and
        /// under -- so at the top of that dial a 5 m wave and a 3 m wave threw
        /// exactly the same tube, both pinned here. Raised clear of the top of
        /// the swell slider at the top of the dial so the curl grows with the
        /// wave over the whole range instead of flattening out partway up
        /// it.</summary>
        public const float MaxRadius = 6.5f;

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

        public const int MinStripColumns = 3;

        /// <summary>A real breaker sheds roller energy; phase-flagged cells with
        /// none (transient flags on deep-water swell fronts) draw no lip.</summary>
        public const float MinRollerEnergy = 0.003f;

        /// <summary>Depth-limited breaking only: lips exist where shoaling makes
        /// the wave break, never on wave-maker fronts crossing the 7 m basin.
        /// This is the floor of that gate -- a 3 m swell breaks near 4 m of
        /// water, so it sits above that.</summary>
        public const float MaxBreakingDepth = 4.5f;

        /// <summary>A flat ceiling was the whole reason the biggest waves threw
        /// no curl. Breaking depth scales with the wave: a 5 m swell breaks
        /// near 6.5 m of water, so 4.5 m rejected every one of its breaking
        /// cells and the lip only appeared once the wave had been ground down
        /// into the shallows -- by which point its face was no taller than a
        /// 3 m swell's. Depth is admitted against the crest standing in it
        /// instead, which lets the ceiling grow with the swell while still
        /// rejecting the deep-basin fronts the flat gate existed to reject:
        /// those carry a crest far too low for their depth.</summary>
        public const float BreakingDepthPerCrest = 2.5f;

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

        public static void BuildMesh(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            List<Vector2> uv2s = null)
        {
            vertices.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();
            uv2s?.Clear();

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
                    EmitStrip(grid, columns, stripStart, x - 1, vertices, normals, uvs, triangles, uv2s);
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
        /// Packs the per-column face for the water shader: r = crest z, g = face
        /// length, b = remap strength (the curl, zero where no lip is drawn),
        /// a = trough eta. One pixel per grid column.
        /// </summary>
        public static void WriteFaceColumns(LipColumn[] columns, Color[] pixels)
        {
            for (var x = 0; x < columns.Length; x++)
            {
                var column = columns[x];
                var strength = IsDrawn(columns, x) ? column.Curl * FaceFeather(columns, x) : 0f;
                pixels[x] = strength > 0f
                    ? new Color(column.CrestZ, column.FaceLength, strength, column.TroughEta)
                    : Color.clear;
            }
        }

        /// <summary>Columns over which the face-remap strength fades to zero at
        /// each end of a strip (and at a jump to a different crest).</summary>
        public const int FaceFeatherColumns = 3;

        /// <summary>Is a lip drawn in column <paramref name="x"/>, per the face
        /// texture the mesh was written with? The gate gameplay asks before
        /// letting a lip land on anybody: the strength carries the
        /// <see cref="FaceFeatherColumns"/> fade, so the one column at each end
        /// of a strip that draws nothing hits nobody, while every column that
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

        private static bool IsDrawn(LipColumn[] columns, int x)
        {
            return x >= 0 && x < columns.Length && columns[x].HasLip && columns[x].Curl >= MinCurl;
        }

        private static bool SameCrest(LipColumn[] columns, int a, int b)
        {
            return IsDrawn(columns, a) && IsDrawn(columns, b) &&
                   Mathf.Abs(columns[a].CrestZ - columns[b].CrestZ) <= MaxNeighborZGap;
        }

        private static void EmitStrip(
            in WaveGridDescriptor grid,
            LipColumn[] columns,
            int first,
            int last,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            List<Vector2> uv2s = null)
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
                var forward = new Vector3(column.Direction.x, 0f, column.Direction.y);
                var worldX = grid.CellToWorld(x, 0).x;
                var along = (x - first) / (float)Mathf.Max(1, last - first);
                // Subtle organic fluid undulation so the lip doesn't read as a lathe/extrusion
                var organicWobble = 1.0f + 0.035f * Mathf.Sin(along * Mathf.PI * 3.5f + worldX * 0.4f);
                var a = HorizontalRadius(column) * organicWobble;
                var b = column.Radius * organicWobble;
                var cellX = (worldX - grid.Origin.x) / Mathf.Max(grid.Size.x, 1e-4f) * (grid.Width - 1f) * 0.25f;
                var crestCellY = (column.CrestZ - grid.Origin.y) / Mathf.Max(grid.Size.y, 1e-4f) * (grid.Height - 1f) * 0.25f;

                // Tube centre: ahead of the plateau edge, bottom resting on the trough.
                var centre = new Vector3(worldX, column.TroughEta + b, column.CrestZ)
                             + forward * (a * CentreForward);
                // The curl scales the whole profile about the plateau edge —
                // the point where the tube leaves the water. Scaling the sweep
                // angle instead left partially-curled columns as short arcs
                // while their neighbours reached the trough, and the surface
                // joining them was a flat wedge several metres long along the
                // crest: the "triangles off the peak", one at each strip end.
                var pivot = new Vector3(worldX, column.Eta, column.CrestZ);
                var scale = Mathf.Clamp01(column.Curl);
                for (var row = 0; row < rows; row++)
                {
                    var t = row / (float)ProfileSteps;
                    var theta = RootAngle - t * MaxSweep;
                    var cos = Mathf.Cos(theta);
                    var sin = Mathf.Sin(theta);
                    var full = centre + forward * (a * cos) + Vector3.up * (b * sin);
                    vertices.Add(pivot + (full - pivot) * scale);
                    // Outward ellipse normal, smoothly blended with wave face normal at root (t <= 0.20)
                    var ellipseNormal = (forward * (cos / a) + Vector3.up * (sin / b)).normalized;
                    var rootBlend = Mathf.SmoothStep(0f, 1f, t / 0.20f);
                    var faceNormal = Vector3.Normalize(Vector3.up * 0.85f + forward * 0.52f);
                    var blendedNormal = Vector3.Normalize(Vector3.Lerp(faceNormal, ellipseNormal, rootBlend));
                    normals.Add(blendedNormal);
                    uvs.Add(new Vector2(along, t));
                    uv2s?.Add(new Vector2(cellX, crestCellY));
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
