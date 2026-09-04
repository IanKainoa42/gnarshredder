using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// End-to-end rideability: with real waves and full paddle, the board must
    /// get picked up by a wave (exceed paddle terminal speed) and actually
    /// travel shoreward. This is the headless version of "can I ride?".
    /// </summary>
    public sealed class SurferRideTests
    {
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator PaddlingSurferGetsPickedUpAndCarriedShoreward()
        {
            var grid = new WaveGridDescriptor(96, 192, new Vector2(30f, 60f));
            var settings = new WaveSimulationSettings(0.8f, 8f, 0f, 0f, 12f).Validated();
            var bathymetry = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
            var maker = new WaveMaker(settings, 7f, 1337);
            var solverShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            var breakerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute");
            using (var solver = new GpuNearshoreSolver(
                grid, bathymetry, settings, maker, solverShader, 1f / 60f, breakerShader, BreakerParameters.Default))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                var root = new GameObject("Surfer Ride Test");
                var board = SurferRig.Build(root.transform, query, BathymetryPresetKind.BeachBreak, grid);
                var brain = board.GetComponent<AutoSurfer>();

                var startZ = board.transform.position.z;
                var maxSpeed = 0f;
                var maxShoreward = 0f;
                var maxRoller = 0f;
                var maxTilt = 0f;
                var everRode = false;

                // ~40 s of simulated surfing under the auto brain, solver and physics
                // locked 1:1: wait for a set, paddle in, get picked up, ride.
                var nextSpeedGate = 3f;
                for (var step = 0; step < 2400; step++)
                {
                    solver.Step();
                    query.Refresh(step / 60f);
                    yield return new WaitForFixedUpdate();
                    if (step % 100 == 0 || board.Speed > nextSpeedGate)
                    {
                        var p = board.transform.position;
                        var v = board.Body.linearVelocity;
                        var c = board.CenterSample;
                        Debug.Log($"RideTrace step={step} pos=({p.x:0.00},{p.y:0.00},{p.z:0.00}) vel=({v.x:0.0},{v.y:0.0},{v.z:0.0}) frac={board.SubmergedFraction:0.00} eta={c.SurfaceHeight:0.00} depth={c.Depth:0.00} valid={c.IsValid}");
                        if (board.Speed > nextSpeedGate)
                        {
                            nextSpeedGate *= 2f;
                        }
                    }
                    maxShoreward = Mathf.Max(maxShoreward, board.transform.position.z - startZ);
                    everRode |= brain.Phase == SurferPhase.Riding;
                    var center = board.CenterSample;
                    if (center.IsValid && center.Depth > 0.5f)
                    {
                        // Only count speed in the surf zone, not beach run-up.
                        maxSpeed = Mathf.Max(maxSpeed, board.Speed);
                        maxRoller = Mathf.Max(maxRoller, center.RollerEnergy);
                        var horizontal = new Vector2(center.SurfaceNormal.x, center.SurfaceNormal.z).magnitude;
                        maxTilt = Mathf.Max(maxTilt, horizontal / Mathf.Max(1e-4f, center.SurfaceNormal.y));
                    }
                }

                Debug.Log($"RideTest maxSpeed={maxSpeed:0.00} m/s, maxShoreward={maxShoreward:0.0} m, maxRoller={maxRoller:0.00}, maxTilt={maxTilt:0.00}, everRode={everRode}");
                Assert.That(maxSpeed, Is.GreaterThan(2.5f),
                    $"a wave never picked the board up past paddle speed (max {maxSpeed:0.00} m/s)");
                Assert.That(maxSpeed, Is.LessThan(15f),
                    $"physics exploded — {maxSpeed:0.00} m/s is beyond any plausible surf speed");
                Assert.That(everRode, Is.True, "the auto surfer never entered the Riding phase");
                Assert.That(maxShoreward, Is.GreaterThan(4f),
                    $"the board never actually rode shoreward (max {maxShoreward:0.0} m)");
                Assert.That(Mathf.Abs(board.transform.position.y), Is.LessThan(10f),
                    "board must stay at the water, not fall out of the world");

                Object.Destroy(root);
                yield return null;
            }
        }
    }
}
