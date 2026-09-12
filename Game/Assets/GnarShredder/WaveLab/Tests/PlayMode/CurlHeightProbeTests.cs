using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// "The five-metre curls are not as tall as I expect." Two ceilings can do
    /// that, and they look identical from the outside: the MaxRadius clamp
    /// pinning both swells to one tube, or MeasureFace running out of reach on
    /// the taller wave and under-reporting its face. This probe separates them.
    /// It runs at the Lip Height the complaint was made at, counts how many lip
    /// columns sit pinned at the clamp, and re-measures the same simulated wave
    /// through several face-search reaches -- one sim per swell, since the reach
    /// only changes the measurement, never the water.
    /// Explicit: it prints numbers, it gates nothing.
    /// </summary>
    [Explicit("Diagnostic probe: logs curl geometry against swell height.")]
    public sealed class CurlHeightProbeTests
    {
        /// <summary>Ian's saved Lip Height. Every earlier probe ran at the 0.5
        /// default, where the clamp never bites -- which is exactly why it read
        /// clean while the device did not.</summary>
        private const float RiddenRadiusPerFace = 0.88f;

        private static readonly float[] Reaches = { 12f, 18f, 24f };

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator CurlGeometryAgainstSwellHeight()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);

            BarrelLipBuilder.RadiusPerFace = RiddenRadiusPerFace;
            foreach (var swell in new[] { 3f, 5f })
            {
                yield return Probe(root, swell);
            }

            BarrelLipBuilder.ResetToDefaults();
        }

        private static IEnumerator Probe(WaveLabController root, float swell)
        {
            root.SetSwellHeight(swell);
            var grid = root.Grid;
            var reaches = Reaches.Length;
            var columns = new LipColumn[reaches][];
            var peakFace = new float[reaches];
            var peakRadius = new float[reaches];
            var lipColumns = new int[reaches];
            var pinned = new int[reaches];
            var pegged = new int[reaches];

            for (var r = 0; r < reaches; r++)
            {
                columns[r] = new LipColumn[grid.Width];
            }

            for (var frame = 0; frame < 2400; frame++)
            {
                yield return null;
                if (frame < 240)
                {
                    continue;
                }

                var cache = root.Query.Cache;
                if (!cache.HasData)
                {
                    continue;
                }

                for (var r = 0; r < reaches; r++)
                {
                    BarrelLipBuilder.FaceSearchDistance = Reaches[r];
                    BarrelLipBuilder.ExtractColumns(
                        grid, cache.Hydrodynamics, cache.Bathymetry, cache.Breakers, cache.Rollers, columns[r]);

                    for (var x = 0; x < columns[r].Length; x++)
                    {
                        if (!columns[r][x].HasLip)
                        {
                            continue;
                        }

                        lipColumns[r]++;
                        peakRadius[r] = Mathf.Max(peakRadius[r], columns[r][x].Radius);
                        peakFace[r] = Mathf.Max(peakFace[r], columns[r][x].Eta - columns[r][x].TroughEta);
                        if (columns[r][x].Radius >= BarrelLipBuilder.MaxRadius - 0.01f)
                        {
                            pinned[r]++;
                        }

                        if (columns[r][x].FaceLength > Reaches[r] - 0.1f)
                        {
                            pegged[r]++;
                        }
                    }
                }
            }

            BarrelLipBuilder.FaceSearchDistance = BarrelLipBuilder.DefaultFaceSearchDistance;
            for (var r = 0; r < reaches; r++)
            {
                var peggedPercent = lipColumns[r] > 0 ? 100f * pegged[r] / lipColumns[r] : 0f;
                var pinnedPercent = lipColumns[r] > 0 ? 100f * pinned[r] / lipColumns[r] : 0f;
                Debug.Log($"PROBE swell={swell:F1} reach={Reaches[r]:F0} lipFace={peakFace[r]:F3} " +
                          $"radius={peakRadius[r]:F3} lipCols={lipColumns[r]} " +
                          $"pinned={pinnedPercent:F1}% pegged={peggedPercent:F1}% " +
                          $"radiusPerFace={BarrelLipBuilder.RadiusPerFace:F2} maxRadius={BarrelLipBuilder.MaxRadius:F2}");
            }
        }
    }
}
