using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class SurfboardMeshBuilderTests
    {
        [Test]
        public void BuildsValidMeshWithNormalsAndUVs()
        {
            var mesh = SurfboardMeshBuilder.BuildBoardMesh();
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.vertexCount, Is.GreaterThan(100));
            Assert.That(mesh.triangles.Length, Is.GreaterThan(100));
            Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount));
            Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void BoardDimensionsMatchHighPerformanceShortboard()
        {
            var mesh = SurfboardMeshBuilder.BuildBoardMesh();
            var bounds = mesh.bounds;

            // Length ~ 1.95 m
            Assert.That(bounds.size.z, Is.InRange(1.90f, 2.00f), "board length must be around 1.95m");

            // Max Width ~ 0.50 m
            Assert.That(bounds.size.x, Is.InRange(0.48f, 0.52f), "board width must be around 0.50m");

            // Nose tip at positive Z, tail at negative Z
            Assert.That(bounds.max.z, Is.GreaterThan(0.95f));
            Assert.That(bounds.min.z, Is.LessThan(-0.95f));

            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void NoseAndTailRockerElevateTheTips()
        {
            var mesh = SurfboardMeshBuilder.BuildBoardMesh();
            var vertices = mesh.vertices;

            var noseY = -999f;
            var tailY = -999f;
            var centerY = 0f;
            var centerCount = 0;

            for (var i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                if (v.z > SurfboardMeshBuilder.HalfLength - 0.05f)
                {
                    noseY = Mathf.Max(noseY, v.y);
                }
                else if (v.z < -SurfboardMeshBuilder.HalfLength + 0.05f)
                {
                    tailY = Mathf.Max(tailY, v.y);
                }
                else if (Mathf.Abs(v.z) < 0.1f)
                {
                    centerY += v.y;
                    centerCount++;
                }
            }

            var avgCenterY = centerCount > 0 ? centerY / centerCount : 0f;

            Assert.That(noseY, Is.GreaterThan(avgCenterY + 0.08f), "nose tip must curve upward due to nose rocker");
            Assert.That(tailY, Is.GreaterThan(avgCenterY + 0.03f), "tail must curve upward due to tail rocker");

            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void IncludesThrusterFinsUnderTheTail()
        {
            var mesh = SurfboardMeshBuilder.BuildBoardMesh();
            var vertices = mesh.vertices;

            var finVertexCount = 0;
            for (var i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                // Fins project down below the bottom hull (-Y) under the tail (-Z)
                if (v.y < -0.02f && v.z < -0.4f)
                {
                    finVertexCount++;
                }
            }

            Assert.That(finVertexCount, Is.GreaterThanOrEqualTo(20), "mesh must include thruster fins projecting below the tail");
            Assert.That(mesh.bounds.min.y, Is.LessThanOrEqualTo(-0.09f), "fin tips must reach at least 9cm below the deck");

            Object.DestroyImmediate(mesh);
        }
    }
}
