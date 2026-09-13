using System;
using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Owns the overturning-lip mesh: smooths the per-column crest state over
    /// time (so the barrel peels instead of flickering) and rebuilds the curl
    /// surface each sim step via <see cref="BarrelLipBuilder"/>. Reads only the
    /// completed wave-field cache; never touches the simulation.
    /// </summary>
    public sealed class BarrelLipRenderer : IDisposable
    {
        /// <summary>Fast attack, slow release. The curl ramps in over about a
        /// twentieth of a second and relaxes over a third of one: a lip that
        /// eased in as slowly as it eases out spent most of a breaker's whole
        /// <see cref="BreakerParameters.ActiveDuration"/> — a quarter second —
        /// still growing, so it was always a stub of the tube it should have
        /// been and always arrived after the crest had already thrown. The
        /// slow release is the half that stops the tube popping off. Flicker
        /// between neighbouring columns is handled in space by the two
        /// <c>SmoothAlongCrest</c> passes, not by this envelope, which is why
        /// the attack can be this quick without the barrel chattering.</summary>
        private const float GrowRate = 20f;
        private const float DecayRate = 3f;

        /// <summary>A target crest further than this from the column's current
        /// one is a different breaker (the ledge lip taking a column the beach
        /// shorebreak held), not the same crest advancing: a crest moves well
        /// under a metre per update. Lerping across the gap slid the tube
        /// across the pool from the old crest to the new one.</summary>
        private const float NewCrestJump = 4f;

        private readonly WaveGridDescriptor _grid;
        private readonly LipColumn[] _target;
        private readonly LipColumn[] _current;
        private readonly LipColumn[] _smoothed;
        private readonly LipColumn[] _smoothedTwice;
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Vector2> _uv2s = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();
        private readonly Color[] _facePixels;
        private readonly float[] _crestLeads;

        private Mesh _mesh;
        private Texture2D _faceColumns;
        private Material _material;
        private GameObject _object;
        private MeshRenderer _meshRenderer;

        public BarrelLipRenderer(WaveGridDescriptor grid, Transform parent)
        {
            _grid = grid;
            _target = new LipColumn[grid.Width];
            _current = new LipColumn[grid.Width];
            _smoothed = new LipColumn[grid.Width];
            _smoothedTwice = new LipColumn[grid.Width];
            _facePixels = new Color[grid.Width];
            _crestLeads = new float[grid.Width];

            // Player builds strip unreferenced shaders, so the material must come
            // from the shipped Resources asset; Shader.Find is editor-only fallback.
            var baseMaterial = Resources.Load<Material>("BarrelLip");
            if (baseMaterial == null)
            {
                var shader = Shader.Find("GnarShredder/WaveLab/BarrelLip");
                _material = shader != null ? new Material(shader) : null;
            }
            else
            {
                _material = new Material(baseMaterial);
            }

            if (_material == null)
            {
                return;
            }

            _mesh = new Mesh { name = "Barrel Lip" };
            _mesh.MarkDynamic();
            // One texel per grid column: crest z, face length, remap strength,
            // trough eta. The water shader reads it to stand the face up under
            // the lip. Bilinear across x so neighbouring columns blend rather
            // than tear at the lateral ends of a strip.
            _faceColumns = new Texture2D(grid.Width, 1, TextureFormat.RGBAFloat, false, true)
            {
                name = "Barrel Face Columns",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            BarrelLipBuilder.WriteFaceColumns(_smoothedTwice, _facePixels);
            _faceColumns.SetPixels(_facePixels);
            _faceColumns.Apply(false, false);
            _object = new GameObject("Barrel Lip");
            _object.transform.SetParent(parent, false);
            var filter = _object.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            var renderer = _object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _meshRenderer = renderer;
        }

        public bool IsReady => _mesh != null;

        /// <summary>Per-column face description for the water surface's face
        /// remap; null when the lip cannot render.</summary>
        public Texture FaceColumns => _faceColumns;

        /// <summary>The columns the mesh was built from this frame — smoothed
        /// and led to the present, one per grid column. Read-only.</summary>
        public IReadOnlyList<LipColumn> Columns => _smoothedTwice;

        /// <summary>The curl actually drawn in column x: zero where no strip is
        /// drawn, feathered to zero over the last columns of a strip.</summary>
        public float DrawnCurl(int x) => _facePixels[x].b;

        /// <summary>The lip column standing over a world position, if one is
        /// drawn there — so a rider can only be felled by a barrel the player
        /// actually watched land on them. <paramref name="crest"/> is the world x
        /// of that column paired with its crest z.
        ///
        /// The drawn curl gates this but deliberately does not replace the
        /// column's own: <see cref="BarrelLipBuilder.WriteFaceColumns"/> fades
        /// the strength to zero over the last three columns of every strip, and
        /// that fade exists to stop the water shader's bilinear read tearing
        /// wedges off the strip ends. It is a rendering artefact, not thinner
        /// water. Handing it to the rider would make the lip three times weaker
        /// exactly at the shoulder of the barrel — which is where it is ridden.
        /// A strip shorter than <see cref="BarrelLipBuilder.MinStripColumns"/>
        /// is not drawn at all, so it fells nobody either.</summary>
        public bool TryDrawnColumn(Vector3 world, out LipColumn column, out Vector2 crest)
        {
            column = default;
            crest = new Vector2(world.x, world.z);
            if (_mesh == null)
            {
                return false;
            }

            var cell = _grid.WorldToCell(new Vector2(world.x, world.z));
            if (cell.x < 0 || cell.x >= _grid.Width)
            {
                return false;
            }

            if (!BarrelLipBuilder.DrawsLip(_facePixels, cell.x))
            {
                return false;
            }

            column = _smoothedTwice[cell.x];
            crest = new Vector2(_grid.CellToWorld(cell.x, 0).x, column.CrestZ);
            return column.HasLip;
        }

        private static float _globalMeshVisible = 1f;

        public static float MeshVisibleValue
        {
            get => _globalMeshVisible;
            set => _globalMeshVisible = value;
        }

        public static bool GlobalMeshVisible
        {
            get => _globalMeshVisible >= 0.5f;
            set => _globalMeshVisible = value ? 1f : 0f;
        }

        /// <summary>Show or hide the lip mesh. The face-column texture keeps
        /// updating either way, so the water still stands its face up under a
        /// lip that something else is drawing.</summary>
        public void SetMeshVisible(bool visible)
        {
            GlobalMeshVisible = visible;
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = visible;
            }
        }

        public int VertexCount => _mesh == null ? 0 : _mesh.vertexCount;

        public Bounds MeshBounds => _mesh == null ? default : _mesh.bounds;

        /// <summary>Anchor of the most developed curl column this frame — the
        /// camera target for captures and diagnostics.</summary>
        public Vector3 StrongestLipPosition { get; private set; }

        public float StrongestLipRadius { get; private set; }

        public float StrongestLipCurl { get; private set; }

        public Vector2 StrongestLipDirection { get; private set; }

        /// <param name="cacheAge">Simulation seconds between the field in the
        /// cache and the field on screen. The cache is an async readback, four
        /// requests deep, so it lands several frames stale; the lip roots on
        /// where the crest is now, not where it was then.</param>
        public void UpdateFromCache(WaveFieldCache cache, float deltaTime, float cacheAge = 0f)
        {
            if (_mesh == null || cache == null || !cache.HasData)
            {
                return;
            }

            BarrelLipBuilder.ExtractColumns(_grid, cache.HydrodynamicsSpan, cache.BathymetrySpan, cache.BreakersSpan, cache.RollersSpan, _target);
            BridgeSingleGaps(_target);

            // The readback shows a crest that has since moved on. Lead every
            // column by its crest's shallow-water speed over the cache's age,
            // so the lip sits on the crest the water shader is drawing now —
            // behind it by a metre or two was the "lip shifted behind the
            // wave" look.
            var lead = float.IsNaN(cacheAge) ? 0f : Mathf.Clamp(cacheAge, 0f, MaxCacheLead);
            if (lead > 0f)
            {
                for (var x = 0; x < _target.Length; x++)
                {
                    if (_target[x].HasLip)
                    {
                        _target[x].CrestZ += _target[x].Direction.y * CrestSpeed(cache, x, _target[x]) * lead;
                    }
                }
            }

            var grow = 1f - Mathf.Exp(-GrowRate * Mathf.Max(1e-4f, deltaTime));
            var decay = 1f - Mathf.Exp(-DecayRate * Mathf.Max(1e-4f, deltaTime));
            for (var x = 0; x < _current.Length; x++)
            {
                var target = _target[x];
                var current = _current[x];
                if (target.HasLip)
                {
                    if (!current.HasLip || Mathf.Abs(target.CrestZ - current.CrestZ) > NewCrestJump)
                    {
                        // New crest column (or another breaker took the column):
                        // snap geometry, ramp the curl in from the draw
                        // threshold. Seeding at zero cost a frame or two below
                        // BarrelLipBuilder.MinCurl in which the column was not
                        // drawn at all, so the lip appeared a beat behind the
                        // break that made it; starting level with the threshold
                        // draws the smallest visible tube on the first frame.
                        current = target;
                        current.Curl = Mathf.Min(target.Curl, BarrelLipBuilder.MinCurl);
                    }

                    // Carry the column with the crest before easing onto the
                    // target: a plain low-pass trails a moving crest by its
                    // speed over the grow time, a metre on the shelf.
                    current.CrestZ += current.Direction.y * CrestSpeed(cache, x, current) * deltaTime;
                    current.CrestZ = Mathf.Lerp(current.CrestZ, target.CrestZ, grow);
                    current.Eta = Mathf.Lerp(current.Eta, target.Eta, grow);
                    current.Radius = Mathf.Lerp(current.Radius, target.Radius, grow);
                    current.Curl = Mathf.Lerp(current.Curl, target.Curl, grow);
                    current.FaceLength = Mathf.Lerp(current.FaceLength, target.FaceLength, grow);
                    current.TroughEta = Mathf.Lerp(current.TroughEta, target.TroughEta, grow);
                    var direction = Vector2.Lerp(current.Direction, target.Direction, grow);
                    current.Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : target.Direction;
                }
                else if (current.HasLip)
                {
                    // Crest left this column: let the curl relax instead of popping off.
                    current.Curl = Mathf.Lerp(current.Curl, 0f, decay);
                    if (current.Curl < 0.02f)
                    {
                        current = default;
                    }
                }

                _current[x] = current;
            }

            // Two smoothing passes: one pass still leaves per-column CrestZ steps
            // that emit shear walls running down the face — the "lip rotated 90
            // degrees into the wave" artifact.
            SmoothAlongCrest(_current, _smoothed);
            SmoothAlongCrest(_smoothed, _smoothedTwice);

            var strongest = -1f;
            StrongestLipCurl = 0f;
            StrongestLipRadius = 0f;
            for (var x = 0; x < _smoothedTwice.Length; x++)
            {
                var column = _smoothedTwice[x];
                var score = column.HasLip ? column.Curl * column.Radius : -1f;
                if (score > strongest)
                {
                    strongest = score;
                    StrongestLipPosition = new Vector3(
                        _grid.CellToWorld(x, 0).x, column.Eta, column.CrestZ);
                    StrongestLipRadius = column.Radius;
                    StrongestLipCurl = column.Curl;
                    StrongestLipDirection = column.Direction;
                }
            }

            // Both lip roots weld onto the water as drawn: this cache, run
            // forward by the same lead the columns were given above.
            for (var x = 0; x < _smoothedTwice.Length; x++)
            {
                var column = _smoothedTwice[x];
                _crestLeads[x] = column.HasLip && lead > 0f
                    ? column.Direction.y * CrestSpeed(cache, x, column) * lead
                    : 0f;
            }

            var water = new DrawnWaterField(_grid, cache.HydrodynamicsSpan, cache.BreakersSpan, cache.RollersSpan);
            BarrelLipBuilder.BuildMesh(
                _grid, _smoothedTwice, _vertices, _normals, _uvs, _triangles, _uv2s, water, _crestLeads);
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetUVs(1, _uv2s);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();

            BarrelLipBuilder.WriteFaceColumns(_smoothedTwice, _facePixels);
            _faceColumns.SetPixels(_facePixels);
            _faceColumns.Apply(false, false);

            if (_material != null)
            {
                _material.SetVector("_GridOrigin", new Vector4(_grid.Origin.x, _grid.Origin.y, 0f, 0f));
                _material.SetVector("_GridExtent", new Vector4(_grid.Size.x, _grid.Size.y, 0f, 0f));
                _material.SetVector("_GridSize", new Vector4(_grid.Width, _grid.Height, 0f, 0f));
            }

            if (_meshRenderer != null && _meshRenderer.enabled != GlobalMeshVisible)
            {
                _meshRenderer.enabled = GlobalMeshVisible;
            }
        }

        public void Dispose()
        {
            if (_object != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_object);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_object);
                }

                _object = null;
            }

            if (_mesh != null)
            {
                UnityEngine.Object.Destroy(_mesh);
                _mesh = null;
            }

            if (_faceColumns != null)
            {
                UnityEngine.Object.Destroy(_faceColumns);
                _faceColumns = null;
            }

            if (_material != null)
            {
                UnityEngine.Object.Destroy(_material);
                _material = null;
            }
        }

        /// <summary>Ceiling on the readback lead. A cache older than this is a
        /// stall, not a lag, and leading by it would run the lip up the beach.</summary>
        private const float MaxCacheLead = 0.5f;

        private const float Gravity = 9.81f;

        /// <summary>Shallow-water crest speed at the column's crest. Accounts for
        /// finite-amplitude bore celerity √(g·d·(1 + 1.35·η/d)) so the lip on
        /// steepening shorebreak and small shallow waves does not lag behind
        /// the moving crest.</summary>
        private float CrestSpeed(WaveFieldCache cache, int x, in LipColumn column)
        {
            var cell = _grid.WorldToCell(new Vector2(_grid.CellToWorld(x, 0).x, column.CrestZ));
            var still = cache.Bathymetry[cell.y * _grid.Width + cell.x];
            var depth = Mathf.Max(0.05f, still);
            var relativeHeight = Mathf.Clamp(column.Eta / depth, 0f, 2f);
            return Mathf.Sqrt(Gravity * depth * (1f + 1.35f * relativeHeight));
        }

        // A single column dropping out of the classifier for a frame shreds the
        // curtain into fragments; a real lip is continuous, so one-column holes
        // between coherent neighbors are interpolated shut.
        private static void BridgeSingleGaps(LipColumn[] columns)
        {
            for (var x = 1; x < columns.Length - 1; x++)
            {
                if (columns[x].HasLip || !columns[x - 1].HasLip || !columns[x + 1].HasLip)
                {
                    continue;
                }

                var left = columns[x - 1];
                var right = columns[x + 1];
                if (Mathf.Abs(left.CrestZ - right.CrestZ) > BarrelLipBuilder.MaxNeighborZGap)
                {
                    continue;
                }

                columns[x] = new LipColumn
                {
                    HasLip = true,
                    CrestZ = (left.CrestZ + right.CrestZ) * 0.5f,
                    Eta = (left.Eta + right.Eta) * 0.5f,
                    Radius = (left.Radius + right.Radius) * 0.5f,
                    Curl = (left.Curl + right.Curl) * 0.5f,
                    FaceLength = (left.FaceLength + right.FaceLength) * 0.5f,
                    TroughEta = (left.TroughEta + right.TroughEta) * 0.5f,
                    Direction = (left.Direction + right.Direction).normalized
                };
            }
        }

        // Three-tap average along the crest so per-column jitter doesn't read
        // as a serrated lip.
        private static void SmoothAlongCrest(LipColumn[] source, LipColumn[] destination)
        {
            for (var x = 0; x < source.Length; x++)
            {
                var column = source[x];
                if (!column.HasLip)
                {
                    destination[x] = column;
                    continue;
                }

                var crestZ = column.CrestZ;
                var radius = column.Radius;
                var eta = column.Eta;
                var curl = column.Curl;
                var faceLength = column.FaceLength;
                var troughEta = column.TroughEta;
                var direction = column.Direction;
                var taps = 1;
                if (x > 0 && source[x - 1].HasLip &&
                    Mathf.Abs(source[x - 1].CrestZ - column.CrestZ) <= BarrelLipBuilder.MaxNeighborZGap)
                {
                    crestZ += source[x - 1].CrestZ;
                    radius += source[x - 1].Radius;
                    eta += source[x - 1].Eta;
                    curl += source[x - 1].Curl;
                    faceLength += source[x - 1].FaceLength;
                    troughEta += source[x - 1].TroughEta;
                    direction += source[x - 1].Direction;
                    taps++;
                }

                if (x < source.Length - 1 && source[x + 1].HasLip &&
                    Mathf.Abs(source[x + 1].CrestZ - column.CrestZ) <= BarrelLipBuilder.MaxNeighborZGap)
                {
                    crestZ += source[x + 1].CrestZ;
                    radius += source[x + 1].Radius;
                    eta += source[x + 1].Eta;
                    curl += source[x + 1].Curl;
                    faceLength += source[x + 1].FaceLength;
                    troughEta += source[x + 1].TroughEta;
                    direction += source[x + 1].Direction;
                    taps++;
                }

                column.CrestZ = crestZ / taps;
                column.Radius = radius / taps;
                column.Eta = eta / taps;
                // Curl too: columns ramp in at different frames, and unsmoothed
                // per-column curl pleats the strip into chevrons.
                column.Curl = curl / taps;
                column.FaceLength = faceLength / taps;
                column.TroughEta = troughEta / taps;
                // Per-column direction jitter zigzags the strip's leading edge
                // into a herringbone; average it along the crest with the rest.
                column.Direction = direction.sqrMagnitude > 1e-6f
                    ? direction.normalized
                    : column.Direction;
                destination[x] = column;
            }
        }
    }
}
