using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class CoreTypesTests
    {
        [Test]
        public void SettingsClampToApprovedWaveLabRange()
        {
            var settings = new WaveSimulationSettings(-2f, 99f, 180f, 20f, -1f);

            var valid = settings.Validated();

            Assert.That(valid.SwellHeight, Is.EqualTo(0.1f));
            Assert.That(valid.SwellPeriod, Is.EqualTo(20f));
            Assert.That(valid.DirectionDegrees, Is.EqualTo(45f));
            Assert.That(valid.Tide, Is.EqualTo(3f));
            Assert.That(valid.GroupInterval, Is.EqualTo(1f));
        }

        [Test]
        public void ClockUsesWholePublicTicksAndReportsRemainder()
        {
            var clock = new SimulationClock(1f / 60f);

            var ticks = clock.Advance(0.05f, 1f);

            Assert.That(ticks, Is.EqualTo(3));
            Assert.That(clock.Tick, Is.EqualTo(3));
            Assert.That(clock.Remainder, Is.EqualTo(0f).Within(1e-6f));
        }

        [Test]
        public void ClockCapsCatchUpAndPreservesUnconsumedTime()
        {
            var clock = new SimulationClock(1f / 60f);

            var ticks = clock.Advance(1f, 1f);

            Assert.That(ticks, Is.EqualTo(8));
            Assert.That(clock.Tick, Is.EqualTo(8));
            Assert.That(clock.Remainder, Is.GreaterThan(0.8f));
        }

        [Test]
        public void GridWorldToCellClampsAtDomainEdges()
        {
            var grid = new WaveGridDescriptor(5, 9, new Vector2(40f, 80f));

            Assert.That(grid.WorldToCell(Vector2.zero), Is.EqualTo(new Vector2Int(2, 4)));
            Assert.That(grid.WorldToCell(new Vector2(-100f, 100f)), Is.EqualTo(new Vector2Int(0, 8)));
            Assert.That(grid.CellSize, Is.EqualTo(new Vector2(10f, 10f)));
        }

        [Test]
        public void GridRejectsDegenerateDimensions()
        {
            Assert.That(
                () => new WaveGridDescriptor(1, 9, new Vector2(40f, 80f)),
                Throws.InstanceOf<System.ArgumentException>());
        }

        [Test]
        public void OverviewCameraLooksOffshoreTowardIncomingWaveFaces()
        {
            var cameraObject = new GameObject("Overview Camera Test");
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                var rig = cameraObject.AddComponent<WaveLabCamera>();
                rig.Bind(camera);

                rig.SetView(WaveLabCamera.ViewMode.Overview);

                Assert.That(cameraObject.transform.position.z, Is.GreaterThan(0f));
                Assert.That(cameraObject.transform.forward.z, Is.LessThan(0f));
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void FollowCameraStaysBehindAndAboveBoard()
        {
            var cameraObject = new GameObject("Follow Camera Test");
            var boardObject = new GameObject("Board Target");
            try
            {
                boardObject.transform.position = new Vector3(3f, 1f, -5f);
                var camera = cameraObject.AddComponent<Camera>();
                var rig = cameraObject.AddComponent<WaveLabCamera>();
                rig.Bind(camera);
                rig.SetFollowTarget(boardObject.transform);
                rig.LateUpdate();

                Assert.That(cameraObject.transform.position.x, Is.EqualTo(3f).Within(1e-5f));
                Assert.That(cameraObject.transform.position.y, Is.EqualTo(3.5f).Within(1e-5f));
                Assert.That(cameraObject.transform.position.z, Is.EqualTo(-10f).Within(1e-5f));
                Assert.That(cameraObject.transform.forward.z, Is.GreaterThan(0f));
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(boardObject);
            }
        }
    }
}
