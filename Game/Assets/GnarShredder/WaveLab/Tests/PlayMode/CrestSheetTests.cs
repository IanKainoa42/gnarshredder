using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class CrestSheetTests
    {
        [UnityTest]
        public IEnumerator CrestBuffersStayBoundedAndReturnMomentumOnImpact()
        {
            using (var crest = new CrestSheetSystem())
            {
                var fronts = new List<CrestFrontSample>();
                for (var index = 0; index < 96; index++)
                {
                    fronts.Add(new CrestFrontSample(
                        new Vector3(index, 0.2f, 0f),
                        Vector3.zero,
                        Vector2.right,
                        1f,
                        0.7f,
                        0.8f));
                }

                Assert.That(crest.Emit(fronts), Is.EqualTo(96));
                for (var tick = 0; tick < 240; tick++)
                {
                    crest.Step(1f / 60f);
                }

                Assert.That(crest.ActiveVertexCount, Is.LessThanOrEqualTo(CrestSheetSystem.MaxVertices));
                Assert.That(crest.AbsorbedVolume, Is.GreaterThan(0f));
                Assert.That(crest.AbsorbedMomentum.sqrMagnitude, Is.GreaterThan(0f));
                Assert.That(crest.OrphanedVertexCount, Is.EqualTo(0));
                yield return null;
            }
        }

        [Test]
        public void LowSlopeFrontDoesNotAllocateCrestVertices()
        {
            using (var crest = new CrestSheetSystem())
            {
                var emitted = crest.Emit(new[]
                {
                    new CrestFrontSample(Vector3.zero, Vector3.zero, Vector2.up, 1f, 0.2f, 1f)
                });

                Assert.That(emitted, Is.EqualTo(0));
                Assert.That(crest.ActiveVertexCount, Is.EqualTo(0));
            }
        }
    }
}
