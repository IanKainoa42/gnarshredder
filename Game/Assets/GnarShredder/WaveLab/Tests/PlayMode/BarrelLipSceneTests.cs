using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BarrelLipSceneTests
    {
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator BreakingWavesGrowAnOverturningLipMeshInTheLabScene()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            Assert.That(root.IsReady, Is.True);
            // Batchmode frames advance very little real time, so run the sim at 4x
            // and poll on solver ticks instead of frames.
            root.SetSpeed(4f);

            var enoughVertices = (BarrelLipBuilder.ProfileSteps + 1) * BarrelLipBuilder.MinStripColumns;
            for (var frame = 0; frame < 60000 && root.Solver.Tick < 3000; frame++)
            {
                yield return null;
                if (root.BarrelLip != null && root.BarrelLip.VertexCount >= enoughVertices)
                {
                    break;
                }
            }

            Assert.That(root.BarrelLip, Is.Not.Null);
            Assert.That(root.BarrelLip.IsReady, Is.True,
                "barrel lip material missing — run GnarShredder → Wave Lab → Ensure Barrel Material");
            Assert.That(root.BarrelLip.VertexCount, Is.GreaterThanOrEqualTo(enoughVertices),
                "breaking waves never grew an overturning lip mesh");

            Assert.That(Object.FindFirstObjectByType<GaugePoleRig>(), Is.Not.Null,
                "the scale-reference gauge poles must exist in the lab scene");
        }
    }
}
