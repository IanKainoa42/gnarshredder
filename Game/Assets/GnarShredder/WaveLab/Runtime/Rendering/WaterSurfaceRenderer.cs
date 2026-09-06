using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class WaterSurfaceRenderer : IDisposable
    {
        // 512 across the 120 x 150 m pool keeps the render cell (0.23 x 0.29 m)
        // under the 0.3125 m solver cell, as 256 did for the 60 x 120 m pool.
        public const int GridResolution = 512;

        private readonly Mesh _mesh;
        private readonly Material _material;
        private bool _disposed;

        public WaterSurfaceRenderer(WaveGridDescriptor grid, Material material)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }

            Grid = grid;
            _material = material;
            _mesh = BuildGrid();
        }

        public WaveGridDescriptor Grid { get; }

        public Mesh Mesh => _mesh;

        /// <param name="faceColumns">Optional per-column breaking-face texture
        /// from <see cref="BarrelLipRenderer.FaceColumns"/>; the shader stands
        /// the face up under the lip where it is present.</param>
        public void Render(WaveFieldSnapshot snapshot, Camera camera = null, Texture faceColumns = null)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(WaterSurfaceRenderer));
            }

            if (!snapshot.IsValid)
            {
                return;
            }

            _material.SetTexture("_Hydrodynamics", snapshot.Hydrodynamics);
            _material.SetTexture("_BreakerState", snapshot.BreakerState);
            _material.SetTexture("_RollerEnergy", snapshot.RollerEnergy);
            _material.SetVector("_GridOrigin", new Vector4(Grid.Origin.x, Grid.Origin.y, 0f, 0f));
            _material.SetVector("_GridExtent", new Vector4(Grid.Size.x, Grid.Size.y, 0f, 0f));
            _material.SetVector("_GridSize", new Vector4(Grid.Width, Grid.Height, 0f, 0f));
            _material.SetTexture("_FaceColumns", faceColumns != null ? faceColumns : Texture2D.blackTexture);
            _material.SetFloat("_FaceRemapEnabled", faceColumns != null ? 1f : 0f);
            Graphics.DrawMesh(_mesh, Matrix4x4.identity, _material, 0, camera);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(_mesh);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(_mesh);
            }
        }

        private Mesh BuildGrid()
        {
            var vertices = new Vector3[GridResolution * GridResolution];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[(GridResolution - 1) * (GridResolution - 1) * 6];
            for (var z = 0; z < GridResolution; z++)
            {
                for (var x = 0; x < GridResolution; x++)
                {
                    var index = z * GridResolution + x;
                    var uv = new Vector2(
                        x / (float)(GridResolution - 1),
                        z / (float)(GridResolution - 1));
                    vertices[index] = new Vector3(uv.x, 0f, uv.y);
                    uvs[index] = uv;
                }
            }

            var triangle = 0;
            for (var z = 0; z < GridResolution - 1; z++)
            {
                for (var x = 0; x < GridResolution - 1; x++)
                {
                    var lowerLeft = z * GridResolution + x;
                    var lowerRight = lowerLeft + 1;
                    var upperLeft = lowerLeft + GridResolution;
                    var upperRight = upperLeft + 1;
                    indices[triangle++] = lowerLeft;
                    indices[triangle++] = upperRight;
                    indices[triangle++] = upperLeft;
                    indices[triangle++] = lowerLeft;
                    indices[triangle++] = lowerRight;
                    indices[triangle++] = upperRight;
                }
            }

            var mesh = new Mesh { name = "Static Wave Surface Grid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(
                new Vector3(Grid.Origin.x + Grid.Size.x * 0.5f, 0f, Grid.Origin.y + Grid.Size.y * 0.5f),
                new Vector3(Grid.Size.x, 20f, Grid.Size.y));
            return mesh;
        }
    }
}
