using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Breaking water as particle emitters: wherever the roller runs, sparks
    /// leave the surface with the flow and the break direction; every crest
    /// moving fast enough throws them forward off its own face, and every
    /// drawn lip column throws a curtain of them from the crest to the trough.
    /// All fly ballistically and die when they fall back through the surface.
    /// Reads only the completed snapshot and the lip columns; the simulation
    /// never sees it.
    /// </summary>
    public sealed class SplashParticleRenderer : IDisposable
    {
        public const int Capacity = 65536;
        private const int Stride = 8 * sizeof(float);
        private const int LipStride = 8 * sizeof(float);

        private readonly ComputeShader _compute;
        private readonly Material _material;
        private readonly GraphicsBuffer _particles;
        private readonly GraphicsBuffer _counter;
        private readonly GraphicsBuffer _lipColumns;
        private readonly float[] _lipData;
        private readonly Bounds _bounds;
        private readonly int _emitKernel;
        private readonly int _emitCrestKernel;
        private readonly int _emitLipKernel;
        private readonly int _updateKernel;
        private uint _frame;
        private bool _disposed;

        public SplashParticleRenderer(WaveGridDescriptor grid)
        {
            Grid = grid;
            _compute = Resources.Load<ComputeShader>("SplashParticles");
            var baseMaterial = Resources.Load<Material>("SplashParticles");
            if (baseMaterial == null)
            {
                var shader = Shader.Find("GnarShredder/WaveLab/SplashParticles");
                _material = shader != null ? new Material(shader) : null;
            }
            else
            {
                _material = new Material(baseMaterial);
            }

            if (_compute != null)
            {
                _emitKernel = _compute.FindKernel("Emit");
                _emitCrestKernel = _compute.FindKernel("EmitCrest");
                _emitLipKernel = _compute.FindKernel("EmitLip");
                _updateKernel = _compute.FindKernel("Update");
            }

            _particles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Capacity, Stride);
            _particles.SetData(new float[Capacity * 8]);
            _counter = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, sizeof(uint));
            _counter.SetData(new uint[1]);
            _lipColumns = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, grid.Width), LipStride);
            _lipData = new float[Mathf.Max(1, grid.Width) * 8];
            _bounds = new Bounds(Vector3.zero, new Vector3(grid.Size.x + 10f, 30f, grid.Size.y + 10f));
            CrestRate = EnvFloat("WAVELAB_CREST_RATE", CrestRate);
            CrestFroude = EnvFloat("WAVELAB_CREST_FROUDE", CrestFroude);
        }

        public WaveGridDescriptor Grid { get; }

        public bool IsReady => _compute != null && _material != null;

        public const float DefaultEmitRate = 10f;
        public const float DefaultLipRate = 0f;
        public const float DefaultCrestRate = 0f;
        public const bool DefaultShowParticles = true;

        public static float GlobalEmitRate = DefaultEmitRate;
        public static float GlobalLipRate = DefaultLipRate;
        public static float GlobalCrestRate = DefaultCrestRate;
        private static float _showParticles = 1f;

        public static float ShowParticlesValue
        {
            get => _showParticles;
            set => _showParticles = value;
        }

        public static bool ShowParticles
        {
            get => _showParticles >= 0.5f;
            set => _showParticles = value ? 1f : 0f;
        }

        public static void ResetToDefaults()
        {
            GlobalEmitRate = DefaultEmitRate;
            GlobalLipRate = DefaultLipRate;
            GlobalCrestRate = DefaultCrestRate;
            ShowParticles = DefaultShowParticles;
        }

        /// <summary>Particles per second from one fully breaking cell.</summary>
        public float EmitRate
        {
            get => GlobalEmitRate;
            set => GlobalEmitRate = value;
        }

        /// <summary>Particles per second from one lip column at full curl.</summary>
        public float LipRate
        {
            get => GlobalLipRate;
            set => GlobalLipRate = value;
        }

        /// <summary>Particles per second from one crest cell at full strength.
        /// Override with WAVELAB_CREST_RATE.</summary>
        public float CrestRate
        {
            get => GlobalCrestRate;
            set => GlobalCrestRate = value;
        }

        /// <summary>Froude number a crest reaches before it throws anything.
        /// Deliberately under the classifier's onset so the curl starts while
        /// the face is still steepening. Override with WAVELAB_CREST_FROUDE.</summary>
        public float CrestFroude { get; set; } = 0.22f;

        /// <summary>Crest height and face drop a peak needs to count as a lip.</summary>
        public float CrestMinEta { get; set; } = 0.15f;

        public float CrestMinFace { get; set; } = 0.2f;

        /// <summary>Cells ignored at every wall: the paddle row and the sponge
        /// seams hold a permanently steep, permanently fast cell.</summary>
        public int CrestEdgeCells { get; set; } = 6;

        /// <param name="deltaTime">Simulation seconds advanced this frame; zero
        /// freezes the sparks with the water.</param>
        /// <param name="lip">Whose columns throw the curtain; null for none.</param>
        public void Render(WaveFieldSnapshot snapshot, Camera camera, float deltaTime, BarrelLipRenderer lip = null)
        {
            if (_disposed || !IsReady || !snapshot.IsValid || !ShowParticles)
            {
                return;
            }

            if (deltaTime > 0f)
            {
                _frame++;
                _compute.SetInts("_GridSize", Grid.Width, Grid.Height);
                _compute.SetVector("_GridOrigin", new Vector4(Grid.Origin.x, Grid.Origin.y, 0f, 0f));
                _compute.SetVector("_CellSize", new Vector4(Grid.CellSize.x, Grid.CellSize.y, 0f, 0f));
                _compute.SetInt("_Capacity", Capacity);
                _compute.SetFloat("_DeltaTime", Mathf.Min(deltaTime, 0.1f));
                _compute.SetInt("_Frame", (int)_frame);

                if (EmitRate > 0f)
                {
                    _compute.SetFloat("_EmitRate", EmitRate);
                    _compute.SetFloat("_RollerThreshold", 0.01f);
                    _compute.SetFloat("_DryDepth", GpuNearshoreSolver.DryDepth);

                    _compute.SetBuffer(_emitKernel, "_Particles", _particles);
                    _compute.SetBuffer(_emitKernel, "_Counter", _counter);
                    _compute.SetTexture(_emitKernel, "_Hydrodynamics", snapshot.Hydrodynamics);
                    _compute.SetTexture(_emitKernel, "_BreakerState", snapshot.BreakerState);
                    _compute.SetTexture(_emitKernel, "_RollerEnergy", snapshot.RollerEnergy);
                    _compute.Dispatch(_emitKernel, (Grid.Width + 7) / 8, (Grid.Height + 7) / 8, 1);
                }

                if (CrestRate > 0f)
                {
                    _compute.SetFloat("_CrestRate", CrestRate);
                    _compute.SetFloat("_CrestFroude", CrestFroude);
                    _compute.SetFloat("_CrestMinEta", CrestMinEta);
                    _compute.SetFloat("_CrestMinFace", CrestMinFace);
                    _compute.SetInt("_CrestEdgeCells", CrestEdgeCells);
                    _compute.SetBuffer(_emitCrestKernel, "_Particles", _particles);
                    _compute.SetBuffer(_emitCrestKernel, "_Counter", _counter);
                    _compute.SetTexture(_emitCrestKernel, "_Hydrodynamics", snapshot.Hydrodynamics);
                    // Breaker and roller are what SurfaceOffset needs to land a spark
                    // on the drawn surface instead of the raw cell; unbound they read
                    // as zero, which silently puts the spray back where it was.
                    _compute.SetTexture(_emitCrestKernel, "_BreakerState", snapshot.BreakerState);
                    _compute.SetTexture(_emitCrestKernel, "_RollerEnergy", snapshot.RollerEnergy);
                    _compute.Dispatch(_emitCrestKernel, (Grid.Width + 7) / 8, (Grid.Height + 7) / 8, 1);
                }

                if (LipRate > 0f && lip != null && lip.IsReady)
                {
                    PackLip(lip);
                    _lipColumns.SetData(_lipData);
                    _compute.SetInt("_LipCount", Grid.Width);
                    _compute.SetFloat("_LipRate", LipRate);
                    _compute.SetBuffer(_emitLipKernel, "_Particles", _particles);
                    _compute.SetBuffer(_emitLipKernel, "_Counter", _counter);
                    _compute.SetBuffer(_emitLipKernel, "_LipColumns", _lipColumns);
                    // EmitLip floors its forward throw at wave celerity, which
                    // it reads off the trough depth at the emitting column.
                    _compute.SetTexture(_emitLipKernel, "_Hydrodynamics", snapshot.Hydrodynamics);
                    _compute.Dispatch(_emitLipKernel, (Grid.Width + 63) / 64, 1, 1);
                }

                _compute.SetBuffer(_updateKernel, "_Particles", _particles);
                _compute.SetTexture(_updateKernel, "_Hydrodynamics", snapshot.Hydrodynamics);
                _compute.Dispatch(_updateKernel, (Capacity + 63) / 64, 1, 1);
            }

            _material.SetBuffer("_Particles", _particles);
            Graphics.DrawProcedural(
                _material,
                _bounds,
                MeshTopology.Triangles,
                Capacity * 6,
                1,
                camera,
                null,
                ShadowCastingMode.Off,
                false);
        }

        /// <summary>One emitter per grid column: world x, crest z, crest eta,
        /// drawn curl (zero where no strip is drawn), face length, trough eta,
        /// travel direction.</summary>
        private void PackLip(BarrelLipRenderer lip)
        {
            var columns = lip.Columns;
            for (var x = 0; x < Grid.Width; x++)
            {
                var column = columns[x];
                var offset = x * 8;
                var curl = column.HasLip ? lip.DrawnCurl(x) : 0f;
                _lipData[offset] = Grid.CellToWorld(x, 0).x;
                _lipData[offset + 1] = column.CrestZ;
                _lipData[offset + 2] = column.Eta;
                _lipData[offset + 3] = curl;
                _lipData[offset + 4] = column.FaceLength;
                _lipData[offset + 5] = column.TroughEta;
                _lipData[offset + 6] = column.Direction.x;
                _lipData[offset + 7] = column.Direction.y;
            }
        }

        private static float EnvFloat(string name, float fallback)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            return !string.IsNullOrEmpty(raw) &&
                   float.TryParse(raw, System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out var value)
                ? value
                : fallback;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _particles.Release();
            _counter.Release();
            _lipColumns.Release();
            if (_material != null)
            {
                UnityEngine.Object.Destroy(_material);
            }
        }
    }
}
