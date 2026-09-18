using System;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class WaveRegressionTests
    {
        [Test]
        public void RegressionCatalogContainsAllRequiredScenarios()
        {
            Assert.That(WaveRegressionRunner.ScenarioNames, Is.EquivalentTo(new[]
            {
                "StillWaterFlat", "StillWaterSlope", "RegularWaveConstantDepth",
                "PlaneBeachBreaking", "SubmergedShelfBreaking", "ObliquePointRefraction",
                "PointMirror", "RepeatedGroups", "ParameterExtremes", "ForcedFault",
                "MavericksRepeatedGroups", "NazareRepeatedGroups"
            }));
        }

        [Test]
        public void FixtureLoaderAcceptsReferenceShapeAndRejectsMalformedValues()
        {
            var valid = new TextAsset("{\"name\":\"fixture\",\"source\":{\"doiOrUrl\":\"https://doi.org/10.1016/S0378-3839(97)00028-8\",\"locator\":\"Fig. 8 regular plane-beach case\",\"digitizationUncertainty\":0.02},\"stillWaterDepth\":0.8,\"incidentWaveHeight\":0.12,\"incidentWavePeriod\":2.0,\"bathymetryXZ\":[{\"x\":0,\"y\":0.8},{\"x\":1,\"y\":0.6}],\"gauges\":[{\"name\":\"g1\",\"positionXZ\":{\"x\":0.5,\"y\":0},\"surfaceHeightSeries\":[0.01,-0.01]}]}");
            Assert.That(RegressionScenario.Load(valid).name, Is.EqualTo("fixture"));

            var malformed = new TextAsset("{\"name\":\"bad\",\"source\":{\"doiOrUrl\":\"doi\",\"locator\":\"fig\",\"digitizationUncertainty\":0.02},\"stillWaterDepth\":0,\"incidentWaveHeight\":0.12,\"incidentWavePeriod\":2,\"bathymetryXZ\":[{\"x\":0,\"y\":0.8},{\"x\":1,\"y\":0.6}],\"gauges\":[{\"name\":\"g\",\"positionXZ\":{\"x\":0,\"y\":0},\"surfaceHeightSeries\":[0]}]}");
            Assert.Throws<FormatException>(() => RegressionScenario.Load(malformed));
        }
    }
}
