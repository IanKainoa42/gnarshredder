using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// "The five-metre curls are not as tall as I expect." The MaxRadius clamp
    /// was one ceiling and is gone; the basin was the other. Breaking is depth
    /// limited at H ~ 0.78 d, so on a fixed 7 m / 3 m reef a 5 m swell cannot
    /// throw a taller face than a 3 m swell -- it only breaks further out. The
    /// reef now scales with the swell, and this probe is what says whether that
    /// actually buys face height: it sweeps the swell dial at the Lip Height the
    /// complaint was made at and logs the tallest face each one throws.
    /// Explicit: it prints numbers, it gates nothing.
    /// </summary>
    [Explicit("Diagnostic probe: logs curl geometry against swell height.")]
    public sealed class CurlHeightProbeTests
    {
        /// <summary>Ian's saved Lip Height. Every earlier probe ran at the 0.5
        /// default, where the clamp never bites -- which is exactly why it read
        /// clean while the device did not.</summary>
        private const float RiddenRadiusPerFace = 0.88f;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator CurlGeometryAgainstSwellHeight()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);

            BarrelLipBuilder.RadiusPerFace = RiddenRadiusPerFace;
            foreach (var swell in new[] { 2.2f, 3f, 5f })
            {
                yield return Probe(root, swell);
            }

            BarrelLipBuilder.ResetToDefaults();
        }

        private static IEnumerator Probe(WaveLabController root, float swell)
        {
            root.SetSwellHeight(swell);

            // The controller sets the depth gate and the face reach when it
            // rebuilds; read them back rather than imposing our own, or the
            // probe measures a basin the game never runs.
            var scale = BathymetryGenerator.ReefScaleFor(swell);
            var grid = root.Grid;
            var columns = new LipColumn[grid.Width];

            var peakFace = 0f;
            var peakRadius = 0f;
            var peakCrest = 0f;
            var lipColumns = 0;
            var pinned = 0;
            var peakSubsteps = 0;

            for (var frame = 0; frame < 1800; frame++)
            {
                yield return null;
                if (frame < 240)
                {
                    continue;
                }

                peakSubsteps = Mathf.Max(peakSubsteps, root.Solver != null ? root.Solver.LastSubstepCount : 0);
                var cache = root.Query.Cache;
                if (!cache.HasData)
                {
                    continue;
                }

                BarrelLipBuilder.ExtractColumns(
                    grid, cache.HydrodynamicsSpan, cache.BathymetrySpan, cache.BreakersSpan, cache.RollersSpan, columns);

                for (var x = 0; x < columns.Length; x++)
                {
                    if (!columns[x].HasLip)
                    {
                        continue;
                    }

                    lipColumns++;
                    peakRadius = Mathf.Max(peakRadius, columns[x].Radius);
                    peakCrest = Mathf.Max(peakCrest, columns[x].Eta);
                    peakFace = Mathf.Max(peakFace, columns[x].Eta - columns[x].TroughEta);
                    if (columns[x].Radius >= BarrelLipBuilder.MaxRadius - 0.01f)
                    {
                        pinned++;
                    }
                }
            }

            var pinnedPercent = lipColumns > 0 ? 100f * pinned / lipColumns : 0f;
            Debug.Log($"PROBE swell={swell:F1} scale={scale:F2} " +
                      $"lipFace={peakFace:F3} radius={peakRadius:F3} crest={peakCrest:F3} " +
                      $"substeps={peakSubsteps} lipCols={lipColumns} pinned={pinnedPercent:F1}% " +
                      $"reach={BarrelLipBuilder.FaceSearchDistance:F1} depthScale={BarrelLipBuilder.BreakingDepthScale:F2}");
        }
    }
}
