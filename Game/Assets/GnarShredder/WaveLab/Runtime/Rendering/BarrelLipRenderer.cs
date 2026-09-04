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
        private const float GrowRate = 6f;
        private const float DecayRate = 3f;

        private readonly WaveGridDescriptor _grid;
        private readonly LipColumn[] _target;
        private readonly LipColumn[] _current;
        private readonly LipColumn[] _smoothed;
        private readonly LipColumn[] _smoothedTwice;
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();
        private readonly Color[] _facePixels;

        private Mesh _mesh;
        private Texture2D _faceColumns;
        private Material _material;
        private GameObject _object;

        public BarrelLipRenderer(WaveGridDescriptor grid, Transform parent)
        {
            _grid = grid;
            _target = new LipColumn[grid.Width];
            _current = new LipColumn[grid.Width];
            _smoothed = new LipColumn[grid.Width];
            _smoothedTwice = new LipColumn[grid.Width];
            _facePixels = new Color[grid.Width];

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
        }

        public bool IsReady => _mesh != null;

        /// <summary>Per-column face description for the water surface's face
        /// remap; null when the lip cannot render.</summary>
        public Texture FaceColumns => _faceColumns;

        public int VertexCount => _mesh == null ? 0 : _mesh.vertexCount;

        public Bounds MeshBounds => _mesh == null ? default : _mesh.bounds;

        /// <summary>Anchor of the most developed curl column this frame — the
        /// camera target for captures and diagnostics.</summary>
        public Vector3 StrongestLipPosition { get; private set; }

        public float StrongestLipRadius { get; private set; }

        public float StrongestLipCurl { get; private set; }

        public Vector2 StrongestLipDirection { get; private set; }

        public void UpdateFromCache(WaveFieldCache cache, float deltaTime)
        {
            if (_mesh == null || cache == null || !cache.HasData)
            {
                return;
            }

            BarrelLipBuilder.ExtractColumns(_grid, cache.Hydrodynamics, cache.Bathymetry, cache.Breakers, cache.Rollers, _target);
            BridgeSingleGaps(_target);

            var grow = 1f - Mathf.Exp(-GrowRate * Mathf.Max(1e-4f, deltaTime));
            var decay = 1f - Mathf.Exp(-DecayRate * Mathf.Max(1e-4f, deltaTime));
            for (var x = 0; x < _current.Length; x++)
            {
                var target = _target[x];
                var current = _current[x];
                if (target.HasLip)
                {
                    if (!current.HasLip)
                    {
                        // New crest column: snap geometry, ramp the curl in from zero.
                        current = target;
                        current.Curl = 0f;
                    }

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

            BarrelLipBuilder.BuildMesh(_grid, _smoothedTwice, _vertices, _normals, _uvs, _triangles);
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();

            BarrelLipBuilder.WriteFaceColumns(_smoothedTwice, _facePixels);
            _faceColumns.SetPixels(_facePixels);
            _faceColumns.Apply(false, false);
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
