using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Guards the player-build freeze: Shader.Find and the pipeline's
    /// defaultMaterial return null in built players, so the surfer material
    /// must ship as a real asset in a Resources folder.
    /// </summary>
    public sealed class SurferMaterialTests
    {
        [Test]
        public void SurferSolidMaterialShipsInResources()
        {
            var material = Resources.Load<Material>("SurferSolid");
            Assert.That(material, Is.Not.Null,
                "SurferSolid.mat must exist under a Resources folder or player builds cannot create surfer materials");
            Assert.That(material.shader, Is.Not.Null);
        }

        [Test]
        public void CrestSheetMaterialShipsInResources()
        {
            var material = Resources.Load<Material>("CrestSheet");
            Assert.That(material, Is.Not.Null,
                "CrestSheet.mat must exist under a Resources folder or player builds render no lip curtain");
            Assert.That(material.shader, Is.Not.Null);
        }

        [Test]
        public void BarrelLipMaterialShipsInResources()
        {
            var material = Resources.Load<Material>("BarrelLip");
            Assert.That(material, Is.Not.Null,
                "BarrelLip.mat must exist under a Resources folder or player builds render no barrel");
            Assert.That(material.shader, Is.Not.Null);
        }

        [Test]
        public void CreateMaterialNeverReturnsNull()
        {
            var material = StickRider.CreateMaterial(new Color(1f, 0f, 0f));
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader, Is.Not.Null);
            Assert.That(material.color.r, Is.EqualTo(1f).Within(1e-4f));
            Object.DestroyImmediate(material);
        }
    }
}
