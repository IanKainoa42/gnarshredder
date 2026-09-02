using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Fixed scale reference for reading wave size: tide-staff poles with
    /// alternating 0.5 m red/white bands down both sides of the pool, a black
    /// marker band on each pole at still-water level, and a thin datum rail at
    /// y = 0 linking them — the surface rising above or dropping below the rail
    /// is the wave's amplitude, read directly. Purely visual, no colliders.
    /// </summary>
    public sealed class GaugePoleRig : MonoBehaviour
    {
        public const float BandHeight = 0.5f;
        public const float PoleBottom = -2f;
        public const float PoleTop = 3f;

        private static readonly float[] Stations = { 0.4f, 0.55f, 0.7f, 0.85f };

        private readonly List<Material> _materials = new List<Material>();

        public static GaugePoleRig Build(Transform parent, WaveGridDescriptor grid)
        {
            var root = new GameObject("Gauge Poles");
            root.transform.SetParent(parent, false);
            var rig = root.AddComponent<GaugePoleRig>();
            rig.BuildPoles(grid);
            return rig;
        }

        public void OnDestroy()
        {
            foreach (var material in _materials)
            {
                if (material == null)
                {
                    continue;
                }

                if (Application.isPlaying)
                {
                    Destroy(material);
                }
                else
                {
                    DestroyImmediate(material);
                }
            }

            _materials.Clear();
        }

        private void BuildPoles(WaveGridDescriptor grid)
        {
            var red = StickRider.CreateMaterial(new Color(0.85f, 0.15f, 0.1f));
            var white = StickRider.CreateMaterial(new Color(0.95f, 0.95f, 0.92f));
            var black = StickRider.CreateMaterial(new Color(0.05f, 0.05f, 0.05f));
            _materials.Add(red);
            _materials.Add(white);
            _materials.Add(black);

            var sides = new[] { grid.Origin.x + 2f, grid.Origin.x + grid.Size.x - 2f };
            foreach (var x in sides)
            {
                foreach (var fraction in Stations)
                {
                    BuildPole(new Vector3(x, 0f, grid.Origin.y + grid.Size.y * fraction), red, white, black);
                }

                var railLength = grid.Size.y * (Stations[Stations.Length - 1] - Stations[0]);
                var railCenterZ = grid.Origin.y + grid.Size.y * (Stations[0] + Stations[Stations.Length - 1]) * 0.5f;
                var rail = CreateBar("Datum Rail", black);
                rail.transform.SetParent(transform, false);
                rail.transform.localPosition = new Vector3(x, 0f, railCenterZ);
                rail.transform.localScale = new Vector3(0.05f, 0.05f, railLength);
            }
        }

        private void BuildPole(Vector3 basePosition, Material red, Material white, Material black)
        {
            var pole = new GameObject("Gauge Pole");
            pole.transform.SetParent(transform, false);
            pole.transform.localPosition = basePosition;

            var bandCount = Mathf.RoundToInt((PoleTop - PoleBottom) / BandHeight);
            for (var band = 0; band < bandCount; band++)
            {
                var bottom = PoleBottom + band * BandHeight;
                var segment = CreateBar("Band", band % 2 == 0 ? red : white);
                segment.transform.SetParent(pole.transform, false);
                segment.transform.localPosition = new Vector3(0f, bottom + BandHeight * 0.5f, 0f);
                segment.transform.localScale = new Vector3(0.14f, BandHeight, 0.14f);
            }

            var marker = CreateBar("Still Water Marker", black);
            marker.transform.SetParent(pole.transform, false);
            marker.transform.localPosition = Vector3.zero;
            marker.transform.localScale = new Vector3(0.22f, 0.07f, 0.22f);
        }

        private static GameObject CreateBar(string name, Material material)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            // The surfboard is the only collider in the scene; the poles must not
            // add contacts for it to hit.
            var collider = bar.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(collider);
                }
                else
                {
                    DestroyImmediate(collider);
                }
            }

            bar.GetComponent<MeshRenderer>().sharedMaterial = material;
            return bar;
        }
    }
}
