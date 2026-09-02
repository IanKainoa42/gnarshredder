using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Draws the overturning-lip particle sheets as camera-facing droplets —
    /// the visual curtain of a breaking wave. Reads only the completed
    /// crest-sheet state; never touches the simulation.
    /// </summary>
    public sealed class CrestSheetRenderer : IDisposable
    {
        private readonly Material _material;
        private readonly Bounds _bounds;

        public CrestSheetRenderer(WaveGridDescriptor grid)
        {
            // Player builds strip unreferenced shaders, so the material must come
            // from the shipped Resources asset; Shader.Find is editor-only fallback.
            var baseMaterial = Resources.Load<Material>("CrestSheet");
            if (baseMaterial == null)
            {
                var shader = Shader.Find("GnarShredder/WaveLab/CrestSheet");
                baseMaterial = shader != null ? new Material(shader) : null;
            }
            else
            {
                baseMaterial = new Material(baseMaterial);
            }

            _material = baseMaterial;
            _bounds = new Bounds(
                Vector3.zero,
                new Vector3(grid.Size.x + 10f, 20f, grid.Size.y + 10f));
        }

        public bool IsReady => _material != null;

        public void Render(CrestSheetSystem sheets, Camera camera)
        {
            if (_material == null || sheets == null || sheets.ActiveVertexCount <= 0)
            {
                return;
            }

            _material.SetBuffer("_CrestVertices", sheets.ActiveBuffer);
            Graphics.DrawProcedural(
                _material,
                _bounds,
                MeshTopology.Triangles,
                sheets.ActiveVertexCount * 6,
                1,
                camera,
                null,
                ShadowCastingMode.Off,
                false);
        }

        public void Dispose()
        {
            if (_material != null)
            {
                UnityEngine.Object.Destroy(_material);
            }
        }
    }
}
