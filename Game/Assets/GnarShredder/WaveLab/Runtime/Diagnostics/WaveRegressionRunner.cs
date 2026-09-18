using System;
using System.Collections.Generic;

namespace GnarShredder.WaveLab
{
    public static class WaveRegressionRunner
    {
        private static readonly string[] RequiredScenarioNames =
        {
            "StillWaterFlat", "StillWaterSlope", "RegularWaveConstantDepth",
            "PlaneBeachBreaking", "SubmergedShelfBreaking", "ObliquePointRefraction",
            "PointMirror", "RepeatedGroups", "ParameterExtremes", "ForcedFault",
            "MavericksRepeatedGroups", "NazareRepeatedGroups"
        };

        public static IReadOnlyList<string> ScenarioNames => RequiredScenarioNames;

        public static RegressionRecord CreateRecord(string scenarioName, int seed, WaveSimulationSettings settings, long tick)
        {
            if (string.IsNullOrWhiteSpace(scenarioName))
            {
                throw new ArgumentException("A regression scenario name is required.", nameof(scenarioName));
            }

            return new RegressionRecord
            {
                Scenario = scenarioName,
                Seed = seed,
                Settings = settings.Validated(),
                Tick = Math.Max(0L, tick),
                Fault = SolverFault.None
            };
        }
    }

    [Serializable]
    public sealed class RegressionRecord
    {
        public string Scenario;
        public int Seed;
        public WaveSimulationSettings Settings;
        public long Tick;
        public SolverFault Fault;
        public float VolumeError;
        public float MaximumSurfaceHeight;
        public float MeanSurfaceHeight;
        public int MaximumSubsteps;
    }
}
