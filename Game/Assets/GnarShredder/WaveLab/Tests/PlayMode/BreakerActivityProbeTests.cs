using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Diagnostic probe ([Explicit]): measures how much visible breaking the
    /// app-sized tank produces for candidate HUD settings, using the shipped
    /// BreakerParameters.Default. Logs cell counts; asserts nothing beyond faults.
    /// </summary>
    public sealed class BreakerActivityProbeTests
    {
        [UnityTest]
        [Explicit("diagnostic, run via -testFilter")]
        [Timeout(600000)]
        public IEnumerator MeasureBreakingAcrossSettings()
        {
            var configs = new[]
            {
                new Vector3(0.8f, 8f, 0f),
                new Vector3(1.2f, 8f, 0f),
                new Vector3(1.5f, 7f, 0f),
                new Vector3(1.5f, 6f, -0.3f)
            };

            foreach (var config in configs)
            {
                var grid = new WaveGridDescriptor(96, 192, new Vector2(30f, 60f));
                var settings = new WaveSimulationSettings(config.x, config.y, 0f, config.z, 12f).Validated();
                var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
                if (Mathf.Abs(config.z) > 1e-5f)
                {
                    var depths = bathymetry.CopyDepths();
                    for (var i = 0; i < depths.Length; i++)
                    {
                        depths[i] = Mathf.Max(BathymetryGenerator.MinimumDepth, depths[i] + config.z);
                    }
                    bathymetry = new BathymetryField(grid, depths);
                }

                var maker = new WaveMaker(settings, 7f + Mathf.Max(0f, config.z), 1337);
                var waveShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
                var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
                using (var solver = new GpuNearshoreSolver(
                    grid, bathymetry, settings, maker, waveShader, 1f / 60f, breakerShader, BreakerParameters.Default))
                {
                    var breakingCellTicks = 0L;
                    var maxRoller = 0f;
                    var maxPhase = 0;
                    for (var tick = 0; tick < 3600; tick++)
                    {
                        Assert.That(solver.Step(), Is.True, solver.Fault.ToString());
                        if (tick % 60 != 59)
                        {
                            continue;
                        }

                        var request = AsyncGPUReadback.Request(solver.Snapshot.BreakerState, 0);
                        var rollerRequest = AsyncGPUReadback.Request(solver.Snapshot.RollerEnergy, 0);
                        request.WaitForCompletion();
                        rollerRequest.WaitForCompletion();
                        var breakers = request.GetData<Vector4>();
                        var rollers = rollerRequest.GetData<float>();
                        for (var i = 0; i < breakers.Length; i++)
                        {
                            var phase = Mathf.RoundToInt(breakers[i].y);
                            if (phase >= (int)BreakerPhase.Onset && phase <= (int)BreakerPhase.Bore)
                            {
                                breakingCellTicks++;
                                maxPhase = Mathf.Max(maxPhase, phase);
                            }
                            maxRoller = Mathf.Max(maxRoller, rollers[i]);
                        }
                    }

                    Debug.Log($"BreakerProbe swell={config.x:0.0} period={config.y:0.0} tide={config.z:0.0} breakingCellTicks={breakingCellTicks} maxPhase={maxPhase} maxRoller={maxRoller:0.000}");
                }

                yield return null;
            }
        }
    }
}
