using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class GaugePoleRigTests
    {
        [Test]
        public void BuildCreatesBandedPolesOnBothSidesWithNoColliders()
        {
            var parent = new GameObject("Gauge Pole Test");
            try
            {
                var grid = new WaveGridDescriptor(96, 192, new Vector2(30f, 60f));
                var rig = GaugePoleRig.Build(parent.transform, grid);

                var transforms = rig.GetComponentsInChildren<Transform>();
                var poles = transforms.Where(t => t.name == "Gauge Pole").ToArray();
                Assert.That(poles.Length, Is.EqualTo(8), "4 stations on each of the 2 sides");

                var bandsPerPole = Mathf.RoundToInt(
                    (GaugePoleRig.PoleTop - GaugePoleRig.PoleBottom) / GaugePoleRig.BandHeight);
                Assert.That(transforms.Count(t => t.name == "Band"), Is.EqualTo(8 * bandsPerPole));

                var markers = transforms.Where(t => t.name == "Still Water Marker").ToArray();
                Assert.That(markers.Length, Is.EqualTo(8));
                foreach (var marker in markers)
                {
                    Assert.That(marker.position.y, Is.EqualTo(0f).Within(1e-3f),
                        "the still-water marker is the y = 0 datum");
                }

                Assert.That(transforms.Count(t => t.name == "Datum Rail"), Is.EqualTo(2));
                Assert.That(rig.GetComponentsInChildren<Collider>(), Is.Empty,
                    "the surfboard is the scene's only collider; poles must not add contacts");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
