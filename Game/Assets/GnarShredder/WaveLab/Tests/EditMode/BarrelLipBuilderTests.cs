using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BarrelLipBuilderTests
    {
        // 1 m cells: origin (-3.5, -7.5), cell (x, z) at world (-3.5 + x, -7.5 + z).
        private static readonly WaveGridDescriptor Grid = new WaveGridDescriptor(8, 16, new Vector2(7f, 15f));

        [Test]
        public void ActiveBreakerRowExtractsOneLipPerColumn()
        {
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 1f);
            var columns = new LipColumn[Grid.Width];
            BarrelLipBuilder.ExtractColumns(Grid, hydro, breakers, rollers, columns);

            for (var x = 0; x < Grid.Width; x++)
            {
                if (x < 2 || x > 5)
                {
                    Assert.That(columns[x].HasLip, Is.False, $"column {x} has no breaker and must not lip");
                    continue;
                }

                Assert.That(columns[x].HasLip, Is.True, $"column {x} holds an Active breaker");
                Assert.That(columns[x].CrestZ, Is.EqualTo(Grid.CellToWorld(x, 8).y).Within(1e-4f));
                Assert.That(columns[x].Eta, Is.EqualTo(1f).Within(1e-4f));
                // Face height 1 m (crest 1 over flat water ahead) → vertical
                // radius 0.7: the thrown lip spans most of the face.
                Assert.That(columns[x].Radius, Is.EqualTo(0.7f).Within(1e-3f));
                Assert.That(columns[x].Curl, Is.EqualTo(1f).Within(1e-3f), "a 1 m face throws a full lip");
                Assert.That(columns[x].Direction.y, Is.GreaterThan(0.99f));
            }
        }

        [Test]
        public void TinyFaceProducesNoLipAtAll()
        {
            // A 5 cm crest is swash, not a wave: below MinCrestEta nothing is
            // extracted — anchoring there would hide the curl under the surface.
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 0.05f);
            var columns = new LipColumn[Grid.Width];
            BarrelLipBuilder.ExtractColumns(Grid, hydro, breakers, rollers, columns);
            Assert.That(columns[3].HasLip, Is.False,
                "a 5 cm crest must not grow a barrel");
        }

        [Test]
        public void ModestFaceAboveEtaGateStaysCurlFree()
        {
            // 0.3 m face: tall enough to pass the eta gate, below the curl ramp —
            // the wave crumbles instead of throwing.
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 0.3f);
            var columns = new LipColumn[Grid.Width];
            BarrelLipBuilder.ExtractColumns(Grid, hydro, breakers, rollers, columns);
            Assert.That(columns[3].HasLip, Is.True);
            Assert.That(columns[3].Curl, Is.LessThan(BarrelLipBuilder.MinCurl),
                "a knee-high face must not throw a lip");
        }

        [Test]
        public void BuildMeshEmitsCurlStripOverTheTrough()
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 2; x <= 5; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var (vertices, normals, uvs, triangles) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            Assert.That(vertices.Count, Is.EqualTo(4 * rows));
            Assert.That(normals.Count, Is.EqualTo(vertices.Count));
            Assert.That(uvs.Count, Is.EqualTo(vertices.Count));
            Assert.That(triangles.Count, Is.EqualTo(3 * (4 - 1) * BarrelLipBuilder.ProfileSteps * 2));

            // The first profile row attaches at the crest, pitched up by the lift.
            Assert.That(vertices[0].y, Is.InRange(0.5f, 0.9f));
            // The lip end plunges well below the crest and lands forward of it,
            // over the trough — that pocket is the barrel.
            var lipEnd = vertices[rows - 1];
            Assert.That(lipEnd.z, Is.GreaterThan(0.6f), "the lip must land forward of the crest");
            Assert.That(lipEnd.y, Is.LessThan(vertices[0].y - 0.8f), "the lip must plunge below the crest");
            // The throw carries roughly ellipse-aspect further forward than a
            // circle would: the tube opening is wider than it is tall.
            var maxForward = 0f;
            for (var row = 0; row < rows; row++)
            {
                maxForward = Mathf.Max(maxForward, vertices[row].z - 0.5f);
            }

            Assert.That(maxForward, Is.GreaterThan(0.5f * BarrelLipBuilder.ForwardAspect * 0.9f),
                "the lip must throw forward, not dive down the face");
        }

        [Test]
        public void ShortRunsAreDroppedAsFlickerSpecks()
        {
            var columns = new LipColumn[Grid.Width];
            columns[0] = FullCurlColumn(0.5f, 0.5f);
            columns[1] = FullCurlColumn(0.5f, 0.5f);
            for (var x = 3; x <= 6; x++)
            {
                columns[x] = FullCurlColumn(0.5f, 0.5f);
            }

            var (vertices, _, _, _) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            Assert.That(vertices.Count, Is.EqualTo(4 * rows),
                "the 2-column run must be dropped, only the 4-column run rendered");
        }

        [Test]
        public void CrestZJumpSplitsTheStrip()
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 1; x <= 3; x++)
            {
                columns[x] = FullCurlColumn(0.5f, 0.5f);
            }

            for (var x = 4; x <= 6; x++)
            {
                columns[x] = FullCurlColumn(5.5f, 0.5f);
            }

            var (vertices, _, _, triangles) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            Assert.That(vertices.Count, Is.EqualTo(6 * rows));
            // Two independent 3-column strips: 2 column-spans each, never bridged.
            Assert.That(triangles.Count, Is.EqualTo(2 * 3 * 2 * BarrelLipBuilder.ProfileSteps * 2));
        }

        private static LipColumn FullCurlColumn(float crestZ, float radius)
        {
            return new LipColumn
            {
                HasLip = true,
                CrestZ = crestZ,
                Eta = 0.5f,
                Radius = radius,
                Curl = 1f,
                Direction = Vector2.up
            };
        }

        private static (List<Vector3>, List<Vector3>, List<Vector2>, List<int>) Build(LipColumn[] columns)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            BarrelLipBuilder.BuildMesh(Grid, columns, vertices, normals, uvs, triangles);
            return (vertices, normals, uvs, triangles);
        }

        private static (Vector4[], Vector4[], float[]) MakeBreakingRow(int crestZ, int firstX, int lastX, float eta)
        {
            var hydro = new Vector4[Grid.CellCount];
            var breakers = new Vector4[Grid.CellCount];
            var rollers = new float[Grid.CellCount];
            for (var index = 0; index < Grid.CellCount; index++)
            {
                hydro[index] = new Vector4(2f, 0f, 0f, 0f);
            }

            for (var x = firstX; x <= lastX; x++)
            {
                var index = crestZ * Grid.Width + x;
                hydro[index].w = eta;
                breakers[index] = new Vector4(1f, (int)BreakerPhase.Active, 0f, 1f);
                rollers[index] = 0.05f;
            }

            return (hydro, breakers, rollers);
        }
    }
}
