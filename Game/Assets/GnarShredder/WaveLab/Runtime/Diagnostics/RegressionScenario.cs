using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [Serializable]
    public sealed class RegressionScenario
    {
        [Serializable]
        public sealed class SourceInfo
        {
            public string doiOrUrl;
            public string locator;
            public float digitizationUncertainty;
        }

        [Serializable]
        public sealed class Gauge
        {
            public string name;
            public Vector2 positionXZ;
            public float[] surfaceHeightSeries;
        }

        public string name;
        public SourceInfo source;
        public float stillWaterDepth;
        public float incidentWaveHeight;
        public float incidentWavePeriod;
        public Vector2[] bathymetryXZ;
        public Gauge[] gauges;

        public static RegressionScenario Load(TextAsset asset)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            RegressionScenario scenario;
            try
            {
                scenario = JsonUtility.FromJson<RegressionScenario>(asset.text);
            }
            catch (Exception exception)
            {
                throw new FormatException("Regression fixture is not valid JSON.", exception);
            }

            Validate(scenario);
            return scenario;
        }

        public static void Validate(RegressionScenario scenario)
        {
            if (scenario == null || string.IsNullOrWhiteSpace(scenario.name))
            {
                throw new FormatException("Regression fixture requires a name.");
            }

            if (scenario.source == null || string.IsNullOrWhiteSpace(scenario.source.doiOrUrl) ||
                string.IsNullOrWhiteSpace(scenario.source.locator) ||
                !IsFinitePositive(scenario.source.digitizationUncertainty))
            {
                throw new FormatException("Regression fixture requires a source locator and positive digitization uncertainty.");
            }

            if (!IsFinitePositive(scenario.stillWaterDepth) ||
                !IsFinitePositive(scenario.incidentWaveHeight) ||
                !IsFinitePositive(scenario.incidentWavePeriod))
            {
                throw new FormatException("Regression fixture wave values must be finite and positive.");
            }

            if (scenario.bathymetryXZ == null || scenario.bathymetryXZ.Length < 2)
            {
                throw new FormatException("Regression fixture needs at least two bathymetry points.");
            }

            for (var index = 0; index < scenario.bathymetryXZ.Length; index++)
            {
                var point = scenario.bathymetryXZ[index];
                if (!IsFinite(point.x) || !IsFinite(point.y) ||
                    (index > 0 && point.x <= scenario.bathymetryXZ[index - 1].x))
                {
                    throw new FormatException("Bathymetry coordinates must be finite and strictly increasing in X.");
                }
            }

            if (scenario.gauges == null || scenario.gauges.Length == 0)
            {
                throw new FormatException("Regression fixture needs at least one gauge.");
            }

            for (var gaugeIndex = 0; gaugeIndex < scenario.gauges.Length; gaugeIndex++)
            {
                var gauge = scenario.gauges[gaugeIndex];
                if (gauge == null || string.IsNullOrWhiteSpace(gauge.name) ||
                    !IsFinite(gauge.positionXZ.x) || !IsFinite(gauge.positionXZ.y) ||
                    gauge.surfaceHeightSeries == null || gauge.surfaceHeightSeries.Length == 0)
                {
                    throw new FormatException("Each regression gauge needs a name, position, and samples.");
                }

                for (var sampleIndex = 0; sampleIndex < gauge.surfaceHeightSeries.Length; sampleIndex++)
                {
                    if (!IsFinite(gauge.surfaceHeightSeries[sampleIndex]))
                    {
                        throw new FormatException("Gauge samples must be finite.");
                    }
                }
            }
        }

        private static bool IsFinitePositive(float value)
        {
            return value > 0f && IsFinite(value);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
