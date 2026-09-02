using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class CrestSheetSceneTests
    {
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator BreakingWavesProduceLipParticlesInTheLabScene()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            Assert.That(root.IsReady, Is.True);
            // Batchmode frames advance very little real time, so run the sim at 4x
            // and poll on solver ticks (60/s of sim time) instead of frames.
            root.SetSpeed(4f);

            var lastDiagnosticTick = 0L;
            for (var frame = 0; frame < 60000 && root.Solver.Tick < 3000; frame++)
            {
                yield return null;
                if (root.CrestSheets != null && root.CrestSheets.ActiveVertexCount > 20)
                {
                    break;
                }

                if (root.Solver.Tick - lastDiagnosticTick >= 300)
                {
                    lastDiagnosticTick = root.Solver.Tick;
                    LogCacheDiagnostics(root, frame);
                }
            }

            Assert.That(root.CrestSheets, Is.Not.Null);
            Assert.That(root.CrestSheets.ActiveVertexCount, Is.GreaterThan(20),
                "breaking waves never emitted lip particles in the lab scene");
        }

        private static void LogCacheDiagnostics(WaveLabController root, int frame)
        {
            var cache = root.Query?.Cache;
            if (cache == null || !cache.HasData)
            {
                Debug.Log($"CrestDiag frame={frame} t={Time.time:0.0} tick={root.Solver.Tick} cache=empty");
                return;
            }

            var grid = root.Grid;
            var activeCells = 0;
            var maxSlopeAtActive = 0f;
            var maxSlopeAnywhere = 0f;
            for (var z = 0; z < grid.Height; z += 2)
            {
                for (var x = 0; x < grid.Width; x += 2)
                {
                    var sample = cache.Sample(grid.CellToWorld(x, z));
                    if (!sample.IsValid)
                    {
                        continue;
                    }

                    var slope = new Vector2(sample.SurfaceNormal.x, sample.SurfaceNormal.z).magnitude /
                                Mathf.Max(1e-4f, sample.SurfaceNormal.y);
                    maxSlopeAnywhere = Mathf.Max(maxSlopeAnywhere, slope);
                    if (sample.BreakerPhase == BreakerPhase.Active || sample.BreakerPhase == BreakerPhase.Collapsing)
                    {
                        activeCells++;
                        maxSlopeAtActive = Mathf.Max(maxSlopeAtActive, slope);
                    }
                }
            }

            Debug.Log($"CrestDiag frame={frame} t={Time.time:0.0} tick={root.Solver.Tick} activeCells={activeCells} maxSlopeAtActive={maxSlopeAtActive:0.00} maxSlopeAnywhere={maxSlopeAnywhere:0.00}");
        }
    }
}
