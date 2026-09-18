using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class BarrelLipBuilderTests
    {
        // 1 m cells: origin (-3.5, -7.5), cell (x, z) at world (-3.5 + x, -7.5 + z).
        private static readonly WaveGridDescriptor Grid = new WaveGridDescriptor(8, 16, new Vector2(7f, 15f));

        // Room for two strips of at least MinStripColumns side by side.
        private static readonly WaveGridDescriptor WideGrid = new WaveGridDescriptor(16, 16, new Vector2(15f, 15f));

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
            var pixels = new Color[2 * Grid.Width];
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

            var pixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            Assert.That(pixels[0].b, Is.EqualTo(0f), "strip end");
            Assert.That(pixels[1].b, Is.EqualTo(1f / 3f).Within(1e-4f));
            Assert.That(pixels[2].b, Is.EqualTo(2f / 3f).Within(1e-4f));
            Assert.That(pixels[3].b, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(pixels[4].b, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(pixels[7].b, Is.EqualTo(0f), "strip end");

            // A jump to a different crest is a strip end too: the blend across
            // it would otherwise remap vertices toward a face midway between.
            var split = new LipColumn[WideGrid.Width];
            for (var x = 0; x < split.Length; x++)
            {
                split[x] = FullCurlColumn(crestZ: x < 8 ? 0.5f : 5.5f, radius: 0.5f);
            }

            var splitPixels = new Color[2 * split.Length];
            BarrelLipBuilder.WriteFaceColumns(split, splitPixels);
            Assert.That(splitPixels[7].b, Is.EqualTo(0f), "last column before the jump");
            Assert.That(splitPixels[8].b, Is.EqualTo(0f), "first column after the jump");
            Assert.That(splitPixels[6].b, Is.EqualTo(1f / 3f).Within(1e-4f));
            Assert.That(splitPixels[9].b, Is.EqualTo(1f / 3f).Within(1e-4f));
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

            var pixels = new Color[2 * Grid.Width];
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
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (vertices, normals, uvs, triangles) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            var wallRows = BarrelLipBuilder.InnerWallSteps + 1;
            Assert.That(vertices.Count, Is.EqualTo(Grid.Width * (rows + skinRows + wallRows)));
            Assert.That(normals.Count, Is.EqualTo(vertices.Count));
            Assert.That(uvs.Count, Is.EqualTo(vertices.Count));
            Assert.That(triangles.Count, Is.EqualTo(
                3 * (Grid.Width - 1) * AllSteps * 2));

            // Crest z 0.5, eta 0.5, radius 0.5, trough eta 0 three metres ahead.
            // With no drawn water to weld to, the inner wall rises straight out
            // of the plateau edge the column measured. Column 3 is clear of the
            // end fade, so it throws the whole tube.
            var front = FullStrengthColumn * rows;
            var root = vertices[front];
            Assert.That(root.y, Is.EqualTo(0.5f).Within(1e-4f), "the lip rises out of its crest");
            Assert.That(root.z, Is.EqualTo(0.5f).Within(1e-4f), "…at the plateau edge");

            // It jacks above the crest before it throws: the tube stands two
            // radii tall off the trough.
            var apex = float.NegativeInfinity;
            var lipEnd = vertices[front + rows - 1];
            var maxForward = float.NegativeInfinity;
            for (var row = 0; row < rows; row++)
            {
                apex = Mathf.Max(apex, vertices[front + row].y);
                maxForward = Mathf.Max(maxForward, vertices[front + row].z);
            }

            Assert.That(apex, Is.EqualTo(1f).Within(0.05f), "tube top = trough + 2 radii");
            // Then it lands forward of the crest, a hand above the trough —
            // that pocket is the barrel.
            var a = BarrelLipBuilder.HorizontalRadius(columns[FullStrengthColumn]);
            Assert.That(lipEnd.z, Is.GreaterThan(0.5f + a * (BarrelLipBuilder.CentreForward - 0.05f)), "the lip must land forward of the crest");
            Assert.That(lipEnd.y, Is.InRange(0f, 0.15f), "the lip must plunge to the trough");
            Assert.That(maxForward, Is.GreaterThan(lipEnd.z), "the throw reaches past the plunge point");
        }

        [Test]
        public void BuildMeshPopulatesUV2WithGridCrestCoordinates()
        {
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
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
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (full, _, _, _) = Build(columns);
            for (var x = 0; x < Grid.Width; x++)
            {
                columns[x].Curl = 0.4f;
            }

            var (partial, _, _, _) = Build(columns);
            // Crest z 0.5, eta 0.5: every vertex sits 40% of the way from the
            // plateau edge to its full-throw position — the whole profile is
            // still thrown, just smaller, so strip ends taper to a point at the
            // crest instead of un-throwing into a flat wedge along it.
            // Back skins included: they follow the front strips in the buffer.
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            var wallRows = BarrelLipBuilder.InnerWallSteps + 1;
            for (var i = 0; i < full.Count; i++)
            {
                var column = i < Grid.Width * rows ? i / rows
                    : i < Grid.Width * (rows + skinRows) ? (i - Grid.Width * rows) / skinRows
                    : (i - Grid.Width * (rows + skinRows)) / wallRows;
                var pivot = new Vector3(Grid.CellToWorld(column, 0).x, 0.5f, 0.5f);
                var expected = pivot + (full[i] - pivot) * 0.4f;
                Assert.That(Vector3.Distance(partial[i], expected), Is.LessThan(1e-4f), $"vertex {i}");
            }
        }

        [Test]
        public void ShortRunsAreDroppedAsFlickerSpecks()
        {
            // A six-column run never reaches full strength under the feather,
            // so it is dropped everywhere at once: no tube, no face remap for
            // the water or the spray, and no lip to knock the rider down.
            var columns = new LipColumn[WideGrid.Width];
            for (var x = 0; x <= 5; x++)
            {
                columns[x] = FullCurlColumn(0.5f, 0.5f);
            }

            for (var x = 7; x <= 13; x++)
            {
                columns[x] = FullCurlColumn(0.5f, 0.5f);
            }

            var (vertices, _, _, _) = Build(columns, WideGrid);
            var rows = AllSteps + 3;
            Assert.That(vertices.Count, Is.EqualTo(BarrelLipBuilder.MinStripColumns * rows),
                "the 6-column run must be dropped, only the 7-column run rendered");

            var pixels = new Color[2 * columns.Length];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            for (var x = 0; x <= 5; x++)
            {
                Assert.That(pixels[x], Is.EqualTo(Color.clear), $"column {x} remaps no water");
                Assert.That(BarrelLipBuilder.DrawsLip(pixels, x), Is.False, $"column {x} hits nobody");
            }

            Assert.That(pixels[10].b, Is.EqualTo(1f).Within(1e-4f), "a 7-column strip throws a full tube in its middle");
            Assert.That(BarrelLipBuilder.DrawsLip(pixels, 8), Is.True);

            // Length counts along one crest: a jump splitting twelve columns
            // into six and six leaves two short runs, not one long strip.
            var split = new LipColumn[WideGrid.Width];
            for (var x = 0; x <= 11; x++)
            {
                split[x] = FullCurlColumn(x < 6 ? 0.5f : 5.5f, 0.5f);
            }

            var (splitVertices, _, _, _) = Build(split, WideGrid);
            Assert.That(splitVertices.Count, Is.EqualTo(0));
            BarrelLipBuilder.WriteFaceColumns(split, pixels);
            for (var x = 0; x < split.Length; x++)
            {
                Assert.That(BarrelLipBuilder.DrawsLip(pixels, x), Is.False, $"split column {x}");
            }
        }

        [Test]
        public void CrestZJumpSplitsTheStrip()
        {
            var columns = new LipColumn[WideGrid.Width];
            for (var x = 0; x < WideGrid.Width; x++)
            {
                columns[x] = FullCurlColumn(x < 8 ? 0.5f : 5.5f, 0.5f);
            }

            var (vertices, _, _, triangles) = Build(columns, WideGrid);
            var rows = AllSteps + 3;
            Assert.That(vertices.Count, Is.EqualTo(16 * rows));
            // Two independent 8-column strips: 7 column-spans each, never bridged.
            Assert.That(triangles.Count, Is.EqualTo(2 * 3 * 7 * AllSteps * 2));
        }

        [Test]
        public void BackSkinCoversTheLipFromTheWaterBehindToTheApex()
        {
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (vertices, normals, _, _) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            for (var column = 0; column < Grid.Width; column++)
            {
                var front = column * rows;
                var skin = Grid.Width * rows + column * skinRows;
                var apexRow = front;
                for (var row = 0; row < rows; row++)
                {
                    if (vertices[front + row].y > vertices[apexRow].y)
                    {
                        apexRow = front + row;
                    }
                }

                // Crest eta 0.5, trough 0, radius 0.5: the apex stands half a
                // metre over the crest, which is the fin the skin has to hide.
                // The faded columns at the strip ends are the same skin, smaller.
                if (column >= FullStrengthColumn && column < Grid.Width - FullStrengthColumn)
                {
                    var root = vertices[skin];
                    Assert.That(root.z, Is.LessThan(0.5f - 1f), $"column {column}: the skin roots well behind the crest");
                    Assert.That(root.y, Is.EqualTo(0.5f).Within(1e-4f), $"column {column}: on the water behind it");
                    var top = vertices[skin + skinRows - 1];
                    Assert.That(top.y, Is.EqualTo(vertices[apexRow].y).Within(0.02f), $"column {column}: it meets the tube at the apex");
                    Assert.That(Mathf.Abs(top.z - vertices[apexRow].z), Is.LessThan(0.15f), $"column {column}");
                }

                for (var row = 0; row < skinRows; row++)
                {
                    var point = vertices[skin + row];
                    Assert.That(point.y, Is.GreaterThanOrEqualTo(0.5f - 1e-4f),
                        $"column {column} row {row} dips under the water behind the crest");
                    Assert.That(point.y, Is.GreaterThanOrEqualTo(InnerWallHeight(vertices, front, apexRow, point.z) - 1e-3f),
                        $"column {column} row {row} cuts through the tube's inner wall");
                    Assert.That(normals[skin + row].y, Is.GreaterThan(0f),
                        $"column {column} row {row} must face up off the back of the wave");
                }
            }
        }

        [Test]
        public void BackSkinCollapsesWhenTheLipOnlyReachesItsCrest()
        {
            // Radius 0.25 on a 0.5 m face is Lip Height 0.5: two radii off the
            // trough is the crest itself. No fin to hide, and a skin lying on
            // the water would only fight it.
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.25f);
            var (vertices, _, _, _) = Build(columns);
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            Assert.That(vertices.Count, Is.EqualTo(Grid.Width * (AllSteps + 3)));
            for (var column = 0; column < Grid.Width; column++)
            {
                var skin = Grid.Width * rows + column * skinRows;
                for (var row = 1; row < skinRows; row++)
                {
                    Assert.That(Vector3.Distance(vertices[skin + row], vertices[skin]), Is.LessThan(1e-5f),
                        $"column {column} row {row}");
                }
            }
        }

        [Test]
        public void BothRootsWeldOntoTheDrawnWater()
        {
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (dry, _, _, _) = Build(columns);

            // The drawn surface sits 0.2 m under the crest the columns measured.
            // Flat, so no chop; no breaker, so no nudge.
            var hydro = new Vector4[Grid.CellCount];
            for (var index = 0; index < hydro.Length; index++)
            {
                hydro[index] = new Vector4(2f, 0f, 0f, 0.3f);
            }

            var water = new DrawnWaterField(Grid, hydro, new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            BarrelLipBuilder.BuildMesh(Grid, columns, vertices, normals, new List<Vector2>(), new List<int>(), water: water);

            // The strip's end columns draw at zero strength: welded, they still
            // shade like any other.
            foreach (var normal in normals)
            {
                Assert.That(float.IsNaN(normal.x) || float.IsNaN(normal.y) || float.IsNaN(normal.z), Is.False);
                Assert.That(normal.sqrMagnitude, Is.EqualTo(1f).Within(1e-3f));
            }

            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            for (var column = 0; column < Grid.Width; column++)
            {
                var front = column * rows;
                var skin = Grid.Width * rows + column * skinRows;
                Assert.That(vertices[front].y, Is.EqualTo(0.3f).Within(1e-4f), $"column {column}: the tube rises out of the drawn water");
                Assert.That(vertices[skin].y, Is.EqualTo(0.3f).Within(1e-4f), $"column {column}: the back skin roots on it");
                if (column >= FullStrengthColumn && column < Grid.Width - FullStrengthColumn)
                {
                    Assert.That(Vector3.Distance(vertices[front + rows - 1], dry[front + rows - 1]), Is.LessThan(1e-4f),
                        $"column {column}: the plunge stays where the splash traces it");
                }
            }

            // Inside the fade the fold is partial: the tube sits the faded-out
            // share of the 0.2 m drop below the dry one, all the way to the plunge.
            var pixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            for (var column = 1; column < FullStrengthColumn; column++)
            {
                var plunge = column * rows + rows - 1;
                Assert.That(vertices[plunge].y, Is.EqualTo(dry[plunge].y - 0.2f * (1f - pixels[column].b)).Within(1e-4f),
                    $"column {column}");
            }

            // The end columns draw at zero strength. They fold onto the water
            // they rise from rather than hang a needle up to the crest measured
            // 0.2 m above it.
            foreach (var column in new[] { 0, Grid.Width - 1 })
            {
                var front = column * rows;
                var skin = Grid.Width * rows + column * skinRows;
                for (var row = 0; row < rows; row++)
                {
                    Assert.That(Vector3.Distance(vertices[front + row], vertices[front]), Is.LessThan(1e-3f), $"column {column} row {row}");
                }

                for (var row = 0; row < skinRows; row++)
                {
                    Assert.That(Vector3.Distance(vertices[skin + row], vertices[front]), Is.LessThan(1e-3f), $"column {column} skin row {row}");
                }
            }
        }

        [Test]
        public void TheWeldReadsTheStaleCacheBehindTheLedCrest()
        {
            // The drawn water is the cached field run forward by each column's
            // lead. On a ramp eta = k z + c a root read on the wrong side of the
            // lead stands 2 * lead off its crest, or 2 * k * lead off the water;
            // flat water (the test above) cannot tell either apart.
            const float Slope = 0.1f;
            const float Level = 0.4f;
            const float Lead = 1.5f;
            const float CrestZ = 1f;
            var columns = FullCurlStrip(crestZ: CrestZ, radius: 0.5f);
            var leads = new float[Grid.Width];
            for (var x = 0; x < Grid.Width; x++)
            {
                leads[x] = Lead;
            }

            var hydro = new Vector4[Grid.CellCount];
            var texel = Grid.Size.y / Grid.Height;
            for (var z = 0; z < Grid.Height; z++)
            {
                var worldZ = Grid.Origin.y + (z + 0.5f) * texel;
                for (var x = 0; x < Grid.Width; x++)
                {
                    hydro[z * Grid.Width + x] = new Vector4(2f, 0f, 0f, Slope * worldZ + Level);
                }
            }

            var water = new DrawnWaterField(Grid, hydro, new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            var vertices = new List<Vector3>();
            BarrelLipBuilder.BuildMesh(Grid, columns, vertices, new List<Vector3>(), new List<Vector2>(), new List<int>(),
                water: water, crestLeads: leads);

            // Unremapped water chops each vertex down its gradient, capped at half its height.
            float Chop(float eta) => Mathf.Min(Slope * 4f * Mathf.Clamp01(eta * 2f), 0.5f * eta);

            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            var cachedEta = Slope * (CrestZ - Lead) + Level;
            for (var column = FullStrengthColumn; column < Grid.Width - FullStrengthColumn; column++)
            {
                var front = vertices[column * rows];
                Assert.That(front.y, Is.EqualTo(cachedEta).Within(1e-4f),
                    $"column {column}: the tube roots on the cache at crest - lead");
                // At s = 0 the face remap is on the edge of switching the chop
                // off, so the root may sit anywhere between no chop and full chop.
                Assert.That(front.z, Is.InRange(CrestZ - 1e-3f, CrestZ + Chop(cachedEta) + 1e-3f),
                    $"column {column}: the tube stands on the led crest");

                var skin = vertices[Grid.Width * rows + column * skinRows];
                Assert.That(skin.z, Is.LessThan(CrestZ - 0.5f), $"column {column}: the back skin roots behind the crest");
                Assert.That(skin.z, Is.EqualTo((skin.y - Level) / Slope + Lead + Chop(skin.y)).Within(1e-3f),
                    $"column {column}: the back skin roots on the led water");
            }
        }

        [Test]
        public void DrawnWaterSamplesTexelCentresLikeTheGpu()
        {
            // eta = column index. The GPU reads column x's world position at
            // texel coordinate x * W / (W - 1) - 0.5, not at x: up to half a
            // cell toward each wall.
            var hydro = new Vector4[Grid.CellCount];
            for (var z = 0; z < Grid.Height; z++)
            {
                for (var x = 0; x < Grid.Width; x++)
                {
                    hydro[z * Grid.Width + x].w = x;
                }
            }

            var water = new DrawnWaterField(Grid, hydro, new Vector4[Grid.CellCount], new float[Grid.CellCount]);
            for (var x = 0; x < Grid.Width; x++)
            {
                var expected = Mathf.Clamp(x * Grid.Width / (Grid.Width - 1f) - 0.5f, 0f, Grid.Width - 1f);
                Assert.That(water.RawEta(Grid.CellToWorld(x, 7)), Is.EqualTo(expected).Within(1e-4f), $"column {x}");
            }
        }

        /// <summary>Height of a front strip's inner wall (its rows up to the
        /// apex) at world z; -infinity outside it.</summary>
        private static float InnerWallHeight(List<Vector3> vertices, int first, int apex, float z)
        {
            for (var i = first; i < apex; i++)
            {
                var a = vertices[i];
                var b = vertices[i + 1];
                if (b.z > a.z && z >= a.z && z <= b.z)
                {
                    return Mathf.Lerp(a.y, b.y, (z - a.z) / (b.z - a.z));
                }
            }

            return float.NegativeInfinity;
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

        [Test]
        public void StripEndsCloseToAPointLikeTheWaterAndTheSpray()
        {
            // The tube used to throw every column at its full curl while the
            // water's face remap and the splash sparks faded over the last
            // three: the strip ends stood open like a cut pipe, and a
            // three-column run was a full-height fin. Every column now draws
            // at the strength the face texture carries for it, and a run too
            // short to reach full strength draws nothing at all.
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (vertices, normals, _, _) = Build(columns);
            var pixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);

            var full = Extent(vertices, Grid.Width, FullStrengthColumn);
            Assert.That(full, Is.GreaterThan(1f));
            Assert.That(Extent(vertices, Grid.Width, 0), Is.LessThan(1e-4f), "the first column closes on its crest");
            Assert.That(Extent(vertices, Grid.Width, Grid.Width - 1), Is.LessThan(1e-4f), "the last column closes on its crest");
            for (var x = 0; x < Grid.Width; x++)
            {
                // The organic wobble moves each column's size by up to 3.5%.
                Assert.That(Extent(vertices, Grid.Width, x) / full, Is.EqualTo(pixels[x].b).Within(0.08f), $"column {x}");
            }

            foreach (var normal in normals)
            {
                Assert.That(normal.sqrMagnitude, Is.EqualTo(1f).Within(1e-3f));
            }

            var stub = new LipColumn[Grid.Width];
            for (var x = 1; x < 1 + BarrelLipBuilder.MinStripColumns - 1; x++)
            {
                stub[x] = FullCurlColumn(crestZ: 0.5f, radius: 0.5f);
            }

            var (stubVertices, _, _, _) = Build(stub);
            Assert.That(stubVertices.Count, Is.EqualTo(0), "a six-column run draws no bump at all");
            var stubPixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(stub, stubPixels);
            for (var x = 0; x < Grid.Width; x++)
            {
                Assert.That(stubPixels[x].b, Is.EqualTo(0f), $"column {x}: no water remap or spray under it");
                Assert.That(BarrelLipBuilder.DrawsLip(stubPixels, x), Is.False, $"column {x}: no knockdown from it");
            }
        }

        [Test]
        public void TheFaceRemapNeverFoldsOrMovesWaterForward()
        {
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var pixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            var face = pixels[FullStrengthColumn];
            var tube = pixels[Grid.Width + FullStrengthColumn];
            Assert.That(face.b, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(tube.g, Is.EqualTo(0.5f).Within(0.02f), "row 1 carries the tube's vertical radius");

            var crest = columns[FullStrengthColumn];
            for (var heightStep = 0; heightStep <= 20; heightStep++)
            {
                var y = Mathf.Lerp(crest.TroughEta - 0.2f, crest.Eta + 0.1f, heightStep / 20f);
                var previous = float.NegativeInfinity;
                for (var zStep = 0; zStep <= 40; zStep++)
                {
                    var z = crest.CrestZ - 1f + zStep * 0.15f;
                    var drawn = DrawnWaterField.FaceRemap(z, y, face, tube, out _, out var gain);
                    Assert.That(drawn, Is.LessThanOrEqualTo(z + 1e-5f), $"y {y} z {z}: water never moves forward");
                    Assert.That(drawn, Is.GreaterThanOrEqualTo(previous - 1e-5f), $"y {y} z {z}: the drawn face never folds");
                    Assert.That(gain, Is.GreaterThanOrEqualTo(1f));
                    if (z <= crest.CrestZ || y <= crest.TroughEta || z >= crest.CrestZ + crest.FaceLength)
                    {
                        Assert.That(drawn, Is.EqualTo(z), $"y {y} z {z}: the plateau, the trough and the next wave are untouched");
                    }

                    previous = drawn;
                }
            }

            Assert.That(DrawnWaterField.FaceRemap(2f, 0.3f, Color.clear, Color.clear, out var weight, out _), Is.EqualTo(2f));
            Assert.That(weight, Is.EqualTo(0f), "no lip, no remap");
        }

        [Test]
        public void TheInnerWallClosesTheLoopOntoTheRemappedFace()
        {
            // Face, roof and curtain are one loop: the inner wall runs from the
            // apex round the back of the ellipse to the root angle, and the
            // water's face remap pulls the face onto the same ellipse there.
            var columns = FullCurlStrip(crestZ: 0.5f, radius: 0.5f);
            var (vertices, normals, uvs, _) = Build(columns);
            var pixels = new Color[2 * Grid.Width];
            BarrelLipBuilder.WriteFaceColumns(columns, pixels);
            var face = pixels[FullStrengthColumn];
            var tube = pixels[Grid.Width + FullStrengthColumn];

            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            var wallRows = BarrelLipBuilder.InnerWallSteps + 1;
            var front = FullStrengthColumn * rows;
            var wall = Grid.Width * (rows + skinRows) + FullStrengthColumn * wallRows;
            var crest = columns[FullStrengthColumn];

            // The wall leaves the front strip at its apex.
            var apex = vertices[wall];
            var nearest = float.MaxValue;
            for (var row = 0; row < rows; row++)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(vertices[front + row], apex));
            }

            Assert.That(nearest, Is.LessThan(0.15f), "the wall starts on the front strip");
            Assert.That(apex.y, Is.GreaterThanOrEqualTo(vertices[wall + wallRows - 1].y), "and descends to its root");

            // Below the crest the drawn face lies on or behind the wall, and
            // meets it at the root: no air between roof and face.
            var root = vertices[wall + wallRows - 2];
            Assert.That(root.y, Is.LessThan(crest.Eta), "the root is below the crest");
            Assert.That(root.y, Is.GreaterThan(crest.TroughEta), "and above the trough");
            var far = crest.CrestZ + 0.9f * crest.FaceLength;
            var drawnRoot = DrawnWaterField.FaceRemap(far, root.y, face, tube, out var weight, out _);
            Assert.That(weight, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(drawnRoot, Is.EqualTo(root.z).Within(1e-3f), "the face meets the wall at its root");
            for (var row = 1; row < wallRows - 1; row++)
            {
                var vertex = vertices[wall + row];
                if (vertex.y >= crest.Eta)
                {
                    continue;
                }

                var drawn = DrawnWaterField.FaceRemap(far, vertex.y, face, tube, out _, out _);
                Assert.That(drawn, Is.LessThanOrEqualTo(vertex.z + 1e-3f), $"row {row}: the water stays inside the wall");
            }

            // The last row dives under that face.
            var dive = vertices[wall + wallRows - 1];
            Assert.That(dive.y, Is.LessThan(root.y));
            Assert.That(DrawnWaterField.FaceRemap(far, dive.y, face, tube, out _, out _), Is.GreaterThan(dive.z),
                "the seam is under the water");

            for (var row = 0; row < wallRows; row++)
            {
                Assert.That(normals[wall + row].sqrMagnitude, Is.EqualTo(1f).Within(1e-3f));
                Assert.That(uvs[wall + row].y, Is.LessThan(0.5f), "the wall shades solid, never as plunge foam");
            }
        }

        [Test]
        public void AStrayColumnOnAnotherCrestIsHandedToItsNeighbours()
        {
            var columns = CrestRun(24, 2, 21, crestZ: 10f);
            columns[9] = FullCurlColumn(48f, 1f);
            columns[16] = FullCurlColumn(48f, 1f);
            columns[17] = FullCurlColumn(48f, 1f);

            BarrelLipBuilder.KnitAlongCrest(columns, new LipColumn[columns.Length]);

            for (var x = 2; x <= 21; x++)
            {
                Assert.That(columns[x].HasLip, Is.True, $"column {x}");
                Assert.That(columns[x].CrestZ, Is.EqualTo(10f).Within(1e-3f), $"column {x} rejoins the crest its neighbours are on");
            }
        }

        [Test]
        public void HolesUpToFourColumnsAreBridgedAndWiderOnesStayOpen()
        {
            var columns = CrestRun(32, 2, 29, crestZ: 10f);
            for (var x = 8; x <= 11; x++) columns[x] = default;   // four wide
            for (var x = 18; x <= 22; x++) columns[x] = default;  // five wide
            columns[7].Curl = 0.2f;
            columns[12].Curl = 1f;

            BarrelLipBuilder.KnitAlongCrest(columns, new LipColumn[columns.Length]);

            for (var x = 8; x <= 11; x++)
            {
                Assert.That(columns[x].HasLip, Is.True, $"column {x} bridged");
                Assert.That(columns[x].CrestZ, Is.EqualTo(10f).Within(1e-3f));
            }

            Assert.That(columns[8].Curl, Is.EqualTo(0.36f).Within(1e-3f), "curl ramps linearly across the hole");
            Assert.That(columns[11].Curl, Is.EqualTo(0.84f).Within(1e-3f));
            for (var x = 18; x <= 22; x++)
            {
                Assert.That(columns[x].HasLip, Is.False, $"column {x}: a five-column hole is a real end");
            }
        }

        [Test]
        public void AHoleBetweenTwoCrestsStaysOpen()
        {
            var columns = CrestRun(24, 2, 10, crestZ: 10f);
            for (var x = 13; x <= 21; x++) columns[x] = FullCurlColumn(30f, 1f);

            BarrelLipBuilder.KnitAlongCrest(columns, new LipColumn[columns.Length]);

            Assert.That(columns[11].HasLip, Is.False);
            Assert.That(columns[12].HasLip, Is.False);
            Assert.That(columns[10].CrestZ, Is.EqualTo(10f).Within(1e-3f), "both crests survive: neither has the majority over the other");
            Assert.That(columns[13].CrestZ, Is.EqualTo(30f).Within(1e-3f));
        }

        [Test]
        public void WideSmoothingFlattensACurlSpikeButNotAcrossASplit()
        {
            var columns = CrestRun(24, 2, 21, crestZ: 10f);
            for (var x = 2; x <= 21; x++) columns[x].Curl = 0.2f;
            columns[6].Curl = 1f;
            for (var x = 14; x <= 21; x++)
            {
                columns[x].CrestZ = 30f;
                columns[x].Curl = 0.8f;
            }

            var smoothed = new LipColumn[columns.Length];
            BarrelLipBuilder.SmoothCurlAndRadius(columns, smoothed, BarrelLipBuilder.WideSmoothHalfWidth);

            Assert.That(smoothed[6].Curl, Is.EqualTo((0.2f * 8f + 1f) / 9f).Within(1e-3f), "a nine-column box eats the spike");
            Assert.That(smoothed[13].Curl, Is.EqualTo(0.2f).Within(1e-3f), "the last column before the split sees none of the far crest");
            Assert.That(smoothed[14].Curl, Is.EqualTo(0.8f).Within(1e-3f), "the first column after it sees none of the near one");
            Assert.That(smoothed[6].CrestZ, Is.EqualTo(10f).Within(1e-6f), "position is not touched");
        }

        private static LipColumn[] CrestRun(int width, int first, int last, float crestZ)
        {
            var columns = new LipColumn[width];
            for (var x = first; x <= last; x++)
            {
                columns[x] = FullCurlColumn(crestZ, 1f);
            }

            return columns;
        }

        /// <summary>Farthest any front or back-skin vertex of strip column
        /// <paramref name="column"/> strays from its root. Unwelded, the root
        /// is the plateau edge the tube scales about.</summary>
        private static float Extent(List<Vector3> vertices, int stripColumns, int column)
        {
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;
            var pivot = vertices[column * rows];
            var extent = 0f;
            for (var row = 0; row < rows; row++)
            {
                extent = Mathf.Max(extent, Vector3.Distance(vertices[column * rows + row], pivot));
            }

            for (var row = 0; row < skinRows; row++)
            {
                extent = Mathf.Max(extent, Vector3.Distance(vertices[stripColumns * rows + column * skinRows + row], pivot));
            }

            var wallRows = BarrelLipBuilder.InnerWallSteps + 1;
            for (var row = 0; row < wallRows; row++)
            {
                extent = Mathf.Max(extent, Vector3.Distance(
                    vertices[stripColumns * (rows + skinRows) + column * wallRows + row], pivot));
            }

            return extent;
        }

        /// <summary>Row spans per column across the front strip, back skin and inner wall.</summary>
        private const int AllSteps =
            BarrelLipBuilder.ProfileSteps + BarrelLipBuilder.BackSkinSteps + BarrelLipBuilder.InnerWallSteps;

        /// <summary>Column 3 is the first of an eight-column strip clear of the
        /// face feather at both ends, so it throws the whole tube.</summary>
        private const int FullStrengthColumn = BarrelLipBuilder.FaceFeatherColumns;

        /// <summary>Every column of the test grid lipped: one strip, faded at
        /// both ends, full strength in its middle two.</summary>
        private static LipColumn[] FullCurlStrip(float crestZ, float radius)
        {
            var columns = new LipColumn[Grid.Width];
            for (var x = 0; x < Grid.Width; x++)
            {
                columns[x] = FullCurlColumn(crestZ, radius);
            }

            return columns;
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
            return Build(columns, Grid);
        }

        private static (List<Vector3>, List<Vector3>, List<Vector2>, List<int>) Build(LipColumn[] columns, WaveGridDescriptor grid)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            BarrelLipBuilder.BuildMesh(grid, columns, vertices, normals, uvs, triangles);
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
