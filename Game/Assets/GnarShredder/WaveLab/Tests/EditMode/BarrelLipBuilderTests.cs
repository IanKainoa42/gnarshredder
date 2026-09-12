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
            BarrelLipBuilder.ExtractColumns(Grid, hydro, DeepBathymetry(), breakers, rollers, columns);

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
                Assert.That(columns[x].Radius, Is.EqualTo(BarrelLipBuilder.RadiusPerFace).Within(1e-3f));
                Assert.That(columns[x].Curl, Is.EqualTo(1f).Within(1e-3f), "a 1 m face throws a full lip");
                Assert.That(columns[x].Direction.y, Is.GreaterThan(0.99f));
                // Flat water ahead: the trough is the first probe, at eta 0.
                Assert.That(columns[x].TroughEta, Is.EqualTo(0f).Within(1e-3f));
                Assert.That(columns[x].FaceLength, Is.InRange(0.5f, 1.5f));
            }
        }

        [Test]
        public void FaceMeasurementFindsTheTroughAheadOfTheCrest()
        {
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 1f);
            // Face sloping down to a trough 3 m ahead, then rising again: the
            // trough, not the far shoulder, must be what the lip lands on.
            for (var x = 0; x < Grid.Width; x++)
            {
                hydro[9 * Grid.Width + x].w = 0.5f;
                hydro[10 * Grid.Width + x].w = 0.1f;
                hydro[11 * Grid.Width + x].w = -0.3f;
                hydro[12 * Grid.Width + x].w = 0.2f;
                hydro[13 * Grid.Width + x].w = 0.6f;
            }

            var columns = new LipColumn[Grid.Width];
            BarrelLipBuilder.ExtractColumns(Grid, hydro, DeepBathymetry(), breakers, rollers, columns);
            Assert.That(columns[3].HasLip, Is.True);
            Assert.That(columns[3].TroughEta, Is.EqualTo(-0.3f).Within(0.05f));
            Assert.That(columns[3].FaceLength, Is.EqualTo(3f).Within(0.8f));
            Assert.That(columns[3].Radius, Is.EqualTo(1.3f * BarrelLipBuilder.RadiusPerFace).Within(0.05f));
        }

        [Test]
        public void LipFadesOutOnceTheBreakerHasRunPastItsBreakingDepth()
        {
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 1f);
            var columns = new LipColumn[Grid.Width];

            // Water deep enough not to break right behind the crest: a fresh break.
            var fresh = DeepBathymetry();
            BarrelLipBuilder.ExtractColumns(Grid, hydro, fresh, breakers, rollers, columns);
            Assert.That(columns[3].Curl, Is.EqualTo(1f).Within(1e-3f));

            // A 1 m crest trips the classifier below 1.56 m of still water. Put
            // the shelf that shallow for 6 m behind the crest — the bore has
            // been running that long — and the lip is half gone.
            var shelf = DeepBathymetry();
            for (var z = 2; z <= 8; z++)
            {
                for (var x = 0; x < Grid.Width; x++)
                {
                    shelf[z * Grid.Width + x] = 1.2f;
                }
            }

            BarrelLipBuilder.ExtractColumns(Grid, hydro, shelf, breakers, rollers, columns);
            Assert.That(columns[3].Curl, Is.InRange(0.25f, 0.75f));

            // Shallow all the way back: an old bore, no lip at all.
            var old = new float[Grid.Width * Grid.Height];
            for (var i = 0; i < old.Length; i++)
            {
                old[i] = 1.2f;
            }

            BarrelLipBuilder.ExtractColumns(Grid, hydro, old, breakers, rollers, columns);
            Assert.That(columns[3].Curl, Is.EqualTo(0f).Within(1e-3f));
        }

        private static float[] DeepBathymetry()
        {
            var depth = new float[Grid.Width * Grid.Height];
            for (var i = 0; i < depth.Length; i++)
            {
                depth[i] = 3f;
            }

            return depth;
        }

        [Test]
        public void FaceColumnsPackOnlyDrawnColumns()
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 0; x < Grid.Width; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 1.5f, radius: 0.5f);
            }

            columns[7].Curl = BarrelLipBuilder.MinCurl * 0.5f;
            var pixels = new Color[Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);

            Assert.That(pixels[3].r, Is.EqualTo(1.5f), "crest z");
            Assert.That(pixels[3].g, Is.EqualTo(3f), "face length");
            Assert.That(pixels[3].b, Is.EqualTo(1f), "strength");
            Assert.That(pixels[3].a, Is.EqualTo(0f), "trough eta");
            Assert.That(pixels[7].b, Is.EqualTo(0f), "a curl below MinCurl draws nothing and remaps nothing");
        }

        [Test]
        public void FaceRemapFeathersToNothingAtStripEnds()
        {
            // Bilinear sampling blends a lip pixel with a clear neighbour into a
            // phantom face at half strength, so the strip's last columns must
            // carry no strength: 0, 1/3, 2/3, then full.
            var columns = new LipColumn[Grid.Width];
            for (var x = 0; x < Grid.Width; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var pixels = new Color[Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            Assert.That(pixels[0].b, Is.EqualTo(0f), "strip end");
            Assert.That(pixels[1].b, Is.EqualTo(1f / 3f).Within(1e-4f));
            Assert.That(pixels[2].b, Is.EqualTo(2f / 3f).Within(1e-4f));
            Assert.That(pixels[3].b, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(pixels[4].b, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(pixels[7].b, Is.EqualTo(0f), "strip end");

            // A jump to a different crest is a strip end too: the blend across
            // it would otherwise remap vertices toward a face midway between.
            for (var x = 4; x < Grid.Width; x++)
            {
                columns[x].CrestZ = 5.5f;
            }

            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            Assert.That(pixels[3].b, Is.EqualTo(0f), "last column before the jump");
            Assert.That(pixels[4].b, Is.EqualTo(0f), "first column after the jump");
            Assert.That(pixels[2].b, Is.EqualTo(1f / 3f).Within(1e-4f));
        }

        [Test]
        public void TheShoulderOfABarrelStillHitsWithItsOwnCurl()
        {
            // The feather is there to stop the water shader's bilinear read
            // tearing wedges off a strip end — a rendering artefact, not thinner
            // water. Gameplay asks DrawsLip whether a lip is there and then
            // takes the column's own curl, so a rider two columns in from the
            // shoulder is hit by a full barrel rather than a third of one.
            var columns = new LipColumn[Grid.Width];
            for (var x = 0; x < Grid.Width; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var pixels = new Color[Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);

            Assert.That(BarrelLipBuilder.DrawsLip(pixels, 0), Is.False, "nothing is drawn at the strip end");
            for (var x = 1; x <= 6; x++)
            {
                Assert.That(BarrelLipBuilder.DrawsLip(pixels, x), Is.True, $"column {x} draws a lip");
                Assert.That(columns[x].Curl, Is.EqualTo(1f), $"column {x} hits with a full curl");
            }

            Assert.That(pixels[1].b, Is.LessThan(columns[1].Curl),
                "the drawn strength is feathered even where the curl is not");
            Assert.That(BarrelLipBuilder.DrawsLip(pixels, -1), Is.False);
            Assert.That(BarrelLipBuilder.DrawsLip(pixels, Grid.Width), Is.False);
        }

        [Test]
        public void TinyFaceProducesNoLipAtAll()
        {
            // A 5 cm crest is swash, not a wave: below MinCrestEta nothing is
            // extracted — anchoring there would hide the curl under the surface.
            var (hydro, breakers, rollers) = MakeBreakingRow(crestZ: 8, firstX: 2, lastX: 5, eta: 0.05f);
            var columns = new LipColumn[Grid.Width];
            BarrelLipBuilder.ExtractColumns(Grid, hydro, DeepBathymetry(), breakers, rollers, columns);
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
            BarrelLipBuilder.ExtractColumns(Grid, hydro, DeepBathymetry(), breakers, rollers, columns);
            // Not even a hidden lip column: a sub-threshold column would seed
            // the renderer's smoothed state and the camera's crest target.
            Assert.That(columns[3].HasLip, Is.False, "a knee-high face must not throw a lip");
            Assert.That(columns[3].Curl, Is.EqualTo(0f));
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

            // Crest z 0.5, eta 0.5, radius 0.5, trough eta 0 three metres ahead.
            // The root sits on the face: below the crest and just behind the
            // plateau edge, so the seam hides under the water surface.
            var root = vertices[0];
            Assert.That(root.y, Is.LessThan(0.5f), "the lip roots below the crest");
            Assert.That(root.y, Is.GreaterThan(0f), "…but above the trough");
            Assert.That(root.z, Is.LessThan(0.5f), "…and behind the plateau edge");

            // It jacks above the crest before it throws: the tube stands two
            // radii tall off the trough.
            var apex = float.NegativeInfinity;
            var lipEnd = vertices[rows - 1];
            var maxForward = float.NegativeInfinity;
            for (var row = 0; row < rows; row++)
            {
                apex = Mathf.Max(apex, vertices[row].y);
                maxForward = Mathf.Max(maxForward, vertices[row].z);
            }

            Assert.That(apex, Is.EqualTo(1f).Within(0.05f), "tube top = trough + 2 radii");
            // Then it lands forward of the crest, a hand above the trough —
            // that pocket is the barrel.
            var a = BarrelLipBuilder.HorizontalRadius(columns[2]);
            Assert.That(lipEnd.z, Is.GreaterThan(0.5f + a * (BarrelLipBuilder.CentreForward - 0.05f)), "the lip must land forward of the crest");
            Assert.That(lipEnd.y, Is.InRange(0f, 0.15f), "the lip must plunge to the trough");
            Assert.That(maxForward, Is.GreaterThan(lipEnd.z), "the throw reaches past the plunge point");
        }

        [Test]
        public void BuildMeshPopulatesUV2WithGridCrestCoordinates()
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 2; x <= 5; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var uv2s = new List<Vector2>();
            var triangles = new List<int>();
            BarrelLipBuilder.BuildMesh(Grid, columns, vertices, normals, uvs, triangles, uv2s);

            Assert.That(uv2s.Count, Is.EqualTo(vertices.Count));
            for (var i = 0; i < uv2s.Count; i++)
            {
                Assert.That(float.IsNaN(uv2s[i].x), Is.False);
                Assert.That(float.IsNaN(uv2s[i].y), Is.False);
            }
        }

        [Test]
        public void PartialCurlScalesTheTubeAboutThePlateauEdge()
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 2; x <= 5; x++)
            {
                columns[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var (full, _, _, _) = Build(columns);
            for (var x = 2; x <= 5; x++)
            {
                columns[x].Curl = 0.4f;
            }

            var (partial, _, _, _) = Build(columns);
            // Crest z 0.5, eta 0.5: every vertex sits 40% of the way from the
            // plateau edge to its full-throw position — the whole profile is
            // still thrown, just smaller, so strip ends taper to a point at the
            // crest instead of un-throwing into a flat wedge along it.
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            for (var i = 0; i < full.Count; i++)
            {
                var pivot = new Vector3(Grid.CellToWorld(2 + i / rows, 0).x, 0.5f, 0.5f);
                var expected = pivot + (full[i] - pivot) * 0.4f;
                Assert.That(Vector3.Distance(partial[i], expected), Is.LessThan(1e-4f), $"vertex {i}");
            }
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

        [Test]
        public void TheThrowIsSetByTheWaveNotByTheLengthOfTheSlope()
        {
            // Same 2 m wave, two beaches: a short steep face and a long
            // dragged-out one. The slope run may shade the throw, it must not
            // set it — tying the tube to face length is what let a gentle
            // shoal fling a lip several wave-heights out in front.
            var faceHeight = 2f;
            var radius = faceHeight * BarrelLipBuilder.RadiusPerFace;
            var steep = FullCurlColumn(crestZ: 0.5f, radius: radius);
            steep.FaceLength = 2f;
            var dragged = FullCurlColumn(crestZ: 0.5f, radius: radius);
            dragged.FaceLength = 12f;

            var steepThrow = BarrelLipBuilder.HorizontalRadius(steep);
            var draggedThrow = BarrelLipBuilder.HorizontalRadius(dragged);

            Assert.That(draggedThrow, Is.LessThanOrEqualTo(
                    faceHeight * BarrelLipBuilder.RadiusPerFace * BarrelLipBuilder.MaxAspect),
                "a six-times-longer face may not throw a lip several wave-heights out");
            Assert.That(draggedThrow / steepThrow,
                Is.LessThanOrEqualTo(BarrelLipBuilder.MaxAspect / BarrelLipBuilder.MinAspect),
                "the slope run shades the throw within the aspect band, it does not set it");
            Assert.That(BarrelLipBuilder.MaxAspect / BarrelLipBuilder.MinAspect, Is.LessThan(3f),
                "the band itself is wide enough to be a face-length dial in disguise");
        }

        [Test]
        public void TheTubeNeverStandsTallerThanTheWaveThatThrewIt()
        {
            // The tube stands two vertical semi-axes off the trough, so the
            // top of the throw is 2 * RadiusPerFace face-heights up. Above 0.5
            // the lip draws higher than its own crest, which reads as a wall
            // of spray unrelated to the wave under it.
            Assert.That(2f * BarrelLipBuilder.RadiusPerFace, Is.LessThanOrEqualTo(1f));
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
                FaceLength = 3f,
                TroughEta = 0f,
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
