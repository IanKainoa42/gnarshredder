using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class ProjectBootTests
    {
        [Test]
        public void ComputeShadersAreAvailableOnTheDevelopmentMac()
        {
            Assert.That(SystemInfo.supportsComputeShaders, Is.True);
            Assert.That(SystemInfo.graphicsDeviceType.ToString(), Does.Contain("Metal"));
        }
    }
}
