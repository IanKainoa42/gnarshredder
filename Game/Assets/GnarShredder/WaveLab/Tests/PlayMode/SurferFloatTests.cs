using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurferFloatTests
    {
        [UnityTest]
        public IEnumerator SurferSettlesUprightOnCalmWater()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                var root = new GameObject("Surfer Float Test");
                var board = SurferRig.Build(root.transform, query, BathymetryPresetKind.BeachBreak, grid);

                for (var step = 0; step < 150; step++)
                {
                    query.Refresh();
                    yield return new WaitForFixedUpdate();
                }

                Assert.That(board, Is.Not.Null);
                Assert.That(board.transform.position.y, Is.InRange(-0.6f, 0.6f),
                    "board must settle near the calm water line");
                Assert.That(board.transform.up.y, Is.GreaterThan(0.7f), "board must stay upright");
                Assert.That(board.Speed, Is.LessThan(1.5f), "calm water must not fling the board");

                Object.Destroy(root);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator CapsizedBoardRightsItself()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                var root = new GameObject("Surfer Capsize Test");
                var board = SurferRig.Build(root.transform, query, BathymetryPresetKind.BeachBreak, grid);
                Object.Destroy(board.GetComponent<AutoSurfer>());

                for (var step = 0; step < 60; step++)
                {
                    query.Refresh();
                    yield return new WaitForFixedUpdate();
                }

                board.Body.rotation = Quaternion.Euler(0f, 0f, 170f);
                board.Body.angularVelocity = Vector3.zero;
                board.Body.linearVelocity = Vector3.zero;

                for (var step = 0; step < 300; step++)
                {
                    query.Refresh();
                    yield return new WaitForFixedUpdate();
                }

                Assert.That(board.transform.up.y, Is.GreaterThan(0.7f),
                    $"capsized board must right itself (up.y={board.transform.up.y:0.00})");

                Object.Destroy(root);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FullSteerTurnsTheBoardWithoutWildSpin()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                var root = new GameObject("Surfer Steer Test");
                var board = SurferRig.Build(root.transform, query, BathymetryPresetKind.BeachBreak, grid);
                Object.Destroy(board.GetComponent<AutoSurfer>());
                Object.Destroy(board.GetComponent<SurferInput>());

                Assert.That(board.GetComponent<Collider>(), Is.Not.Null,
                    "board needs a collider so PhysX derives a real inertia tensor — without one, steer torque spins it wildly");

                for (var step = 0; step < 60; step++)
                {
                    query.Refresh();
                    yield return new WaitForFixedUpdate();
                }

                var maxYawRate = 0f;
                for (var step = 0; step < 90; step++)
                {
                    board.SetSteer(1f);
                    query.Refresh();
                    yield return new WaitForFixedUpdate();
                    maxYawRate = Mathf.Max(maxYawRate, Mathf.Abs(board.Body.angularVelocity.y));
                }

                Assert.That(maxYawRate, Is.GreaterThan(0.05f), "full steer must actually turn the board");
                Assert.That(maxYawRate, Is.LessThan(8f), "full steer must not spin the board wildly");

                Object.Destroy(root);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ManualModeDisablesTheAutoBrainAndAutoRestoresIt()
        {
            var grid = new WaveGridDescriptor(16, 32, new Vector2(15f, 31f));
            var depths = new float[grid.CellCount];
            System.Array.Fill(depths, 2f);
            var bathymetry = new BathymetryField(grid, depths);
            var settings = new WaveSimulationSettings(0.1f, 8f, 0f, 0f, 60f).Validated();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute");
            using (var solver = new GpuNearshoreSolver(grid, bathymetry, settings, null, shader, 1f / 60f))
            {
                solver.Step();
                var query = new WaterQueryService(grid, solver.Snapshot);
                var root = new GameObject("Surfer Input Test");
                var board = SurferRig.Build(root.transform, query, BathymetryPresetKind.BeachBreak, grid);
                var input = board.GetComponent<SurferInput>();
                var brain = board.GetComponent<AutoSurfer>();
                Assert.That(input, Is.Not.Null);
                Assert.That(brain.enabled, Is.True);
                Assert.That(input.Mode, Is.EqualTo(SurferControlMode.Auto));

                input.SetMode(SurferControlMode.Manual);
                Assert.That(brain.enabled, Is.False);

                input.SetMode(SurferControlMode.Auto);
                Assert.That(brain.enabled, Is.True);

                Object.Destroy(root);
                yield return null;
            }
        }
    }
}
