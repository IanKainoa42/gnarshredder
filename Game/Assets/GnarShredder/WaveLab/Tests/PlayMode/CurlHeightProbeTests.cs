using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// "The five-metre curls are not as tall as I expect." The face measurably
    /// grew when the swell cap moved to 5 m; the tube apparently did not. This
    /// probe reports, per swell height, the tallest face in the basin and the
    /// tallest lip radius the renderer ever holds, which is enough to tell the
    /// two candidate ceilings apart: a radius pinned at MaxRadius is the clamp,
    /// and a radius well under it with a taller face is the face measurement.
    /// Explicit -- it prints numbers, it does not gate anything.
    /// </summary>
    [Explicit("Diagnostic probe: logs curl geometry against swell height.")]
    public sealed class CurlHeightProbeTests
    {
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator CurlGeometryAgainstSwellHeight()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);

            foreach (var swell in new[] { 3f, 5f })
            {
                yield return Probe(root, swell);
            }
        }

        private static IEnumerator Probe(WaveLabController root, float swell)
        {
            root.SetSwellHeight(swell);
            var peakFace = 0f;
            var peakRadius = 0f;
            var peakCurl = 0f;
            var peakLipFace = 0f;
            var lipColumns = 0;
            var peakRoller = 0f;
            var maxPhase = 0;
            var breakingCells = 0;
            var minBreakDepth = 999f;
            var energyOk = 0;
            var tooDeep = 0;
            var admitted = 0;
            var k2 = 0;
            var k25 = 0;
            var k3 = 0;
            var deepEtaMax = 0f;
            var peakFaceLength = 0f;
            var pegged = 0;
            LipColumn[] columns = null;
            var grid = root.Grid;

            for (var frame = 0; frame < 2400; frame++)
            {
                yield return null;
                if (frame < 240) { continue; }

                var cache = root.Query.Cache;
                if (cache.HasData)
                {
                    if (columns == null) { columns = new LipColumn[grid.Width]; }
                    BarrelLipBuilder.ExtractColumns(
                        grid, cache.Hydrodynamics, cache.Bathymetry, cache.Breakers, cache.Rollers, columns);
                    for (var i = 0; i < cache.Rollers.Count; i++)
                    {
                        peakRoller = Mathf.Max(peakRoller, cache.Rollers[i]);
                        var phase = Mathf.RoundToInt(cache.Breakers[i].y);
                        maxPhase = Mathf.Max(maxPhase, phase);
                        if (phase > 0 && phase < 5)
                        {
                            breakingCells++;
                            var depth = cache.Hydrodynamics[i].x;
                            minBreakDepth = Mathf.Min(minBreakDepth, depth);
                            if (cache.Rollers[i] >= 0.003f)
                            {
                                energyOk++;
                                var eta = cache.Hydrodynamics[i].w;
                                if (depth > 4.5f)
                                {
                                    tooDeep++;
                                    if (depth <= Mathf.Max(4.5f, eta * 2f)) { k2++; }
                                    if (depth <= Mathf.Max(4.5f, eta * 2.5f)) { k25++; }
                                    if (depth <= Mathf.Max(4.5f, eta * 3f)) { k3++; }
                                    deepEtaMax = Mathf.Max(deepEtaMax, eta);
                                }
                                else { admitted++; }
                            }
                        }
                    }

                    for (var x = 0; x < columns.Length; x++)
                    {
                        if (!columns[x].HasLip) { continue; }
                        lipColumns++;
                        peakRadius = Mathf.Max(peakRadius, columns[x].Radius);
                        peakCurl = Mathf.Max(peakCurl, columns[x].Curl);
                        peakLipFace = Mathf.Max(peakLipFace, columns[x].Eta - columns[x].TroughEta);
                        peakFaceLength = Mathf.Max(peakFaceLength, columns[x].FaceLength);
                        if (columns[x].FaceLength > 11.9f) { pegged++; }
                    }
                }
            }

            Debug.Log($"PROBE swell={swell:F2} basinFace={peakFace:F3} lipFace={peakLipFace:F3} " +
                      $"radius={peakRadius:F3} curl={peakCurl:F3} lipCols={lipColumns} " +
                      $"maxRadius={BarrelLipBuilder.MaxRadius:F2} radiusPerFace={BarrelLipBuilder.RadiusPerFace:F2} " +
                      $"peakRoller={peakRoller:F5} maxPhase={maxPhase} breakingCells={breakingCells} " +
                      $"minBreakDepth={minBreakDepth:F2} energyOk={energyOk} tooDeep={tooDeep} admitted={admitted} " +
                      $"k2={k2} k25={k25} k3={k3} deepEtaMax={deepEtaMax:F2} " +
                      $"peakFaceLength={peakFaceLength:F2} pegged={pegged}");
        }
    }
}
