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

            // Peel budget: a surface peel can only curl the water rows already
            // inside the face, so what matters is how many render rows a
            // committed curl's face spans against the arc it has to wrap.
            var rowSpacing = (grid.CellToWorld(0, grid.Height - 1).y - grid.CellToWorld(0, 0).y) /
                             (WaterSurfaceRenderer.GridResolution - 1);
            var faceLengths = new System.Collections.Generic.List<float>();
            var radii = new System.Collections.Generic.List<float>();
            var arcs = new System.Collections.Generic.List<float>();
            var donorRows = new System.Collections.Generic.List<float>();

            // The clock runs on real time, so a frame count is not a duration:
            // once the post window fell from 39 ms to a few ms a frame, 1800
            // frames covered seconds of sim and no wave reached the reef. Warm
            // up and sample on sim time, rebasing if the swell change reset it.
            const float WarmupSeconds = 10f;
            const float SampleSeconds = 60f;
            var simStart = float.NaN;
            var lastSim = float.NaN;
            var wallStart = Time.realtimeSinceStartup;
            for (var frame = 0; Time.realtimeSinceStartup - wallStart < 240f; frame++)
            {
                yield return null;
                var cache = root.Query.Cache;
                if (!cache.HasData)
                {
                    continue;
                }

                if (float.IsNaN(simStart) || cache.SimTime < lastSim)
                {
                    simStart = cache.SimTime;
                }

                lastSim = cache.SimTime;
                var elapsed = cache.SimTime - simStart;
                if (elapsed >= WarmupSeconds + SampleSeconds)
                {
                    break;
                }

                if (elapsed < WarmupSeconds)
                {
                    continue;
                }

                peakSubsteps = Mathf.Max(peakSubsteps, root.Solver != null ? root.Solver.LastSubstepCount : 0);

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

                    if (frame % 5 == 0 && columns[x].Curl >= 0.5f)
                    {
                        var arc = CurlArcLength(columns[x]);
                        faceLengths.Add(columns[x].FaceLength);
                        radii.Add(columns[x].Radius);
                        arcs.Add(arc);
                        donorRows.Add(columns[x].FaceLength / rowSpacing);
                    }
                }
            }

            var pinnedPercent = lipColumns > 0 ? 100f * pinned / lipColumns : 0f;
            Debug.Log($"PROBE swell={swell:F1} scale={scale:F2} " +
                      $"lipFace={peakFace:F3} radius={peakRadius:F3} crest={peakCrest:F3} " +
                      $"substeps={peakSubsteps} lipCols={lipColumns} pinned={pinnedPercent:F1}% " +
                      $"reach={BarrelLipBuilder.FaceSearchDistance:F1} depthScale={BarrelLipBuilder.BreakingDepthScale:F2}");
            Debug.Log($"PEEL swell={swell:F1} sim={lastSim - simStart:F0}s rowSpacing={rowSpacing:F3} samples={faceLengths.Count} " +
                      $"faceLength(p10/p50/p90)={Percentiles(faceLengths)} " +
                      $"radius={Percentiles(radii)} arc={Percentiles(arcs)} " +
                      $"donorRows={Percentiles(donorRows)} lipMeshRows={BarrelLipBuilder.ProfileSteps + 1}");
        }

        /// <summary>Length of the drawn curl profile, walked exactly as EmitStrip
        /// walks it (ellipse about the plateau-edge pivot, scaled by Curl).</summary>
        private static float CurlArcLength(in LipColumn column)
        {
            var a = BarrelLipBuilder.HorizontalRadius(column);
            var b = column.Radius;
            var scale = Mathf.Clamp01(column.Curl);
            var length = 0f;
            var previous = Vector2.zero;
            for (var row = 0; row <= BarrelLipBuilder.ProfileSteps; row++)
            {
                var t = row / (float)BarrelLipBuilder.ProfileSteps;
                var theta = BarrelLipBuilder.RootAngle - t * BarrelLipBuilder.MaxSweep;
                var point = new Vector2(a * Mathf.Cos(theta), b * Mathf.Sin(theta)) * scale;
                if (row > 0)
                {
                    length += (point - previous).magnitude;
                }

                previous = point;
            }

            return length;
        }

        private static string Percentiles(System.Collections.Generic.List<float> values)
        {
            if (values.Count == 0)
            {
                return "n/a";
            }

            values.Sort();
            float At(float q) => values[Mathf.Clamp(Mathf.RoundToInt(q * (values.Count - 1)), 0, values.Count - 1)];
            return $"{At(0.1f):F2}/{At(0.5f):F2}/{At(0.9f):F2}";
        }
    }
}
