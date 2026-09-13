using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GnarShredder.WaveLab.Tests
{
    /// <summary>
    /// Not part of the regression suite ([Explicit]): loads the Wave Lab scene
    /// on the Reef preset and saves frames of the breaking wave from
    /// down-the-line, front-on, pocket and behind-the-crest angles to
    /// TestResults/BarrelFrames, so the overturning lip can be reviewed by a
    /// human. Every shot has a same-tick _nolip twin to attribute artifacts.
    /// </summary>
    public sealed class BarrelCaptureTests
    {
        [UnityTest]
        [Explicit("visual capture utility, run via -testFilter")]
        [Timeout(300000)]
        public IEnumerator CaptureBarrelFrames()
        {
            yield return SceneManager.LoadSceneAsync("WaveLab");
            var root = Object.FindFirstObjectByType<WaveLabController>();
            Assert.That(root, Is.Not.Null);
            root.SetPreset(BathymetryPresetKind.Reef);
            // Big, short-period swell: a 9 s wave is a 45 m-long, gently sloped
            // mound that never photographs as "breaking" no matter the camera.
            root.SetSwellHeight(2.2f);
            root.SetSwellPeriod(6.5f);
            root.SetSpeed(4f);
            // Ian's saved Lip Height, not the 0.5 default: at 0.5 the apex sits
            // level with the crest and the back skin has nothing to cover.
            var savedLipHeight = BarrelLipBuilder.RadiusPerFace;
            BarrelLipBuilder.RadiusPerFace = 0.88f;

            var camera = root.CameraRig.Camera;
            // Drive the camera directly; the rig's view logic would fight us.
            root.CameraRig.enabled = false;

            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../TestResults/BarrelFrames"));
            Directory.CreateDirectory(directory);

            var renderTexture = new RenderTexture(1280, 720, 24);
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var captured = 0;
            var maxVerticesSeen = 0;
            var maxCurlSeen = 0f;
            var maxRadiusSeen = 0f;
            for (var frame = 0; frame < 60000 && captured < 9; frame++)
            {
                yield return null;
                var lip = root.BarrelLip;
                if (lip == null)
                {
                    continue;
                }

                maxVerticesSeen = Mathf.Max(maxVerticesSeen, lip.VertexCount);
                maxCurlSeen = Mathf.Max(maxCurlSeen, lip.StrongestLipCurl);
                maxRadiusSeen = Mathf.Max(maxRadiusSeen, lip.StrongestLipRadius);
                if (frame % 400 == 0)
                {
                    // Progress trace so a run that never captures is diagnosable.
                    Debug.Log($"BarrelCapture probe frame={frame} tick={root.Solver.Tick} vertices={lip.VertexCount} " +
                              $"curl={lip.StrongestLipCurl:F2} radius={lip.StrongestLipRadius:F2} " +
                              $"y={lip.StrongestLipPosition.y:F2} maxCurl={maxCurlSeen:F2} maxRadius={maxRadiusSeen:F2}");
                }

                if (lip.VertexCount < (BarrelLipBuilder.ProfileSteps + 1) * BarrelLipBuilder.MinStripColumns ||
                    lip.StrongestLipCurl < 0.6f || lip.StrongestLipRadius < 0.45f ||
                    lip.StrongestLipPosition.y < 0.35f)
                {
                    // Only the throwing moment: a well-developed curl (radius
                    // 0.45 = 0.75 m face at 0.6 radius/face) on a standing
                    // crest. Long-lived collapsing bands photograph as ribbons.
                    continue;
                }

                // Aim at the strongest curl column, framed by its own radius —
                // whole-mesh bounds put the camera between strips and far away.
                var target = lip.StrongestLipPosition;
                var forward = new Vector3(lip.StrongestLipDirection.x, 0f, lip.StrongestLipDirection.y);
                var radius = lip.StrongestLipRadius;
                var side = Vector3.Cross(Vector3.up, forward).normalized;
                // Shoot from the shoulder, not the whitewater: flip `side` to
                // whichever flank is still unbroken water six metres out.
                if (root.Query != null &&
                    root.Query.TrySample(new Vector2(target.x + side.x * 6f, target.z + side.z * 6f), out var flank) &&
                    flank.BreakerPhase != BreakerPhase.None)
                {
                    side = -side;
                }
                if (captured % 4 == 0)
                {
                    // Down-the-line: off the shoulder, above the crest, looking
                    // along it into the pitching lip.
                    camera.transform.position = target + side * 10f + Vector3.up * (radius * 1.2f + 0.8f) + forward * radius;
                    camera.transform.LookAt(target + forward * (radius * 0.5f));
                }
                else if (captured % 4 == 1)
                {
                    // Front-on from over the flats, looking into the tube opening.
                    camera.transform.position = target + forward * (radius * 2f + 6f) + Vector3.up * (radius + 1.2f);
                    camera.transform.LookAt(target - Vector3.up * (radius * 0.3f));
                }
                else if (captured % 4 == 2)
                {
                    // Pocket view: surfer's eye out in front of the door, down
                    // the line, looking back into the oncoming curl.
                    var eye = target + forward * (radius * 2.2f + 2f) + side * 6f;
                    // Above the crest, never below local water: the trough ahead
                    // of the lip is still near crest height on these flat-topped
                    // waves, and an underwater eye photographs the surface from
                    // below.
                    eye.y = target.y + 0.6f;
                    camera.transform.position = eye;
                    camera.transform.LookAt(target - side * 4f);
                }
                else
                {
                    // Behind the crest at paddling range: the back skin and the
                    // weld from where a rider sees them, not from 14 m up.
                    var eye = target - forward * 3.5f + side * 1.5f;
                    eye.y = target.y + 0.8f;
                    camera.transform.position = eye;
                    camera.transform.LookAt(target + forward * (radius * 0.6f) + Vector3.up * (radius * 0.4f));
                }

                Snap(camera, renderTexture, texture, Path.Combine(directory, $"barrel{captured:00}.png"));
                SnapWithoutLip(lip, camera, renderTexture, texture, Path.Combine(directory, $"barrel{captured:00}_nolip.png"));

                // Wide companion shot: same moment from high on the flank so the
                // whole wave (not just the lip) is in frame.
                var closePosition = camera.transform.position;
                var closeRotation = camera.transform.rotation;
                camera.transform.position = target + side * 14f + Vector3.up * 6f - forward * 10f;
                camera.transform.LookAt(target);
                Snap(camera, renderTexture, texture, Path.Combine(directory, $"barrel{captured:00}_wide.png"));
                SnapWithoutLip(lip, camera, renderTexture, texture, Path.Combine(directory, $"barrel{captured:00}_wide_nolip.png"));
                camera.transform.SetPositionAndRotation(closePosition, closeRotation);

                // Eta transect through the target along the travel direction —
                // where the real crest/face is vs. where the lip mesh sits.
                var transect = new System.Text.StringBuilder();
                for (var offset = -10; offset <= 10; offset += 2)
                {
                    var probe = new Vector2(target.x, target.z) + lip.StrongestLipDirection * offset;
                    var eta = root.Query != null && root.Query.TrySample(probe, out var sample)
                        ? sample.SurfaceHeight
                        : float.NaN;
                    transect.Append($"{offset:+0;-0}:{eta:F2} ");
                }

                Debug.Log($"BarrelCapture sawtooth{captured:00} {SawtoothReport()}");
                DumpLip(root, lip, Path.Combine(directory, $"barrel{captured:00}"));
                Debug.Log($"BarrelCapture frame{captured:00} tick={root.Solver.Tick} vertices={lip.VertexCount} " +
                          $"lipHeight={BarrelLipBuilder.RadiusPerFace:F2} " +
                          $"target={target} radius={lip.StrongestLipRadius:F2} curl={lip.StrongestLipCurl:F2} " +
                          $"transect[{transect}]");
                captured++;

                // Let the wave evolve between shots.
                var elapsed = 0f;
                while (elapsed < 1.25f)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }

            BarrelLipBuilder.RadiusPerFace = savedLipHeight;
            Assert.That(captured, Is.GreaterThan(0),
                $"no breaking wave with a big lip ever appeared to photograph (max vertices seen: {maxVerticesSeen})");
            Object.Destroy(renderTexture);
            Object.Destroy(texture);
        }

        /// <summary>Where the column-to-column sawtooth lives in the lip mesh on
        /// screen: the worst second difference across neighbouring columns for
        /// each tube row and each back-skin row, and how many skin columns
        /// collapsed to a point beside a live one.</summary>
        private static string SawtoothReport()
        {
            var lipObject = GameObject.Find("Barrel Lip");
            var mesh = lipObject != null ? lipObject.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null || mesh.vertexCount == 0)
            {
                return "no mesh";
            }

            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            var rows = BarrelLipBuilder.ProfileSteps + 1;
            var skinRows = BarrelLipBuilder.BackSkinSteps + 1;

            // BuildMesh writes each strip's tube columns, then its skin columns.
            // A tube column ends on the plunge (uv.y = 1); a skin column ends on
            // the apex, short of it.
            var runs = new List<(bool front, List<int> starts)>();
            for (var i = 0; i < vertices.Length;)
            {
                var front = i + rows <= vertices.Length && uvs[i + rows - 1].y > 0.999f;
                if (runs.Count == 0 || runs[runs.Count - 1].front != front)
                {
                    runs.Add((front, new List<int>()));
                }

                runs[runs.Count - 1].starts.Add(i);
                i += front ? rows : skinRows;
            }

            var frontWorst = new float[rows];
            var skinWorst = new float[skinRows];
            var collapsedBesideLive = 0;
            foreach (var (front, starts) in runs)
            {
                var worst = front ? frontWorst : skinWorst;
                for (var c = 1; c + 1 < starts.Count; c++)
                {
                    for (var r = 0; r < worst.Length; r++)
                    {
                        var d2 = (vertices[starts[c - 1] + r] - 2f * vertices[starts[c] + r] + vertices[starts[c + 1] + r]).magnitude;
                        worst[r] = Mathf.Max(worst[r], d2);
                    }
                }

                if (!front)
                {
                    for (var c = 0; c < starts.Count; c++)
                    {
                        var collapsed = Collapsed(vertices, starts[c], skinRows);
                        var besideLive = (c > 0 && !Collapsed(vertices, starts[c - 1], skinRows)) ||
                                         (c + 1 < starts.Count && !Collapsed(vertices, starts[c + 1], skinRows));
                        collapsedBesideLive += collapsed && besideLive ? 1 : 0;
                    }
                }
            }

            string Join(float[] values)
            {
                var text = new System.Text.StringBuilder();
                foreach (var value in values)
                {
                    text.Append(value.ToString("F2")).Append(' ');
                }

                return text.ToString();
            }

            return $"strips={runs.Count / 2} tubeRows[{Join(frontWorst)}] skinRows[{Join(skinWorst)}] collapsedBesideLive={collapsedBesideLive}";
        }

        /// <summary>The lip mesh on screen and the columns it was built from, as
        /// CSV, for offline plots of what the sawtooth probe only summarizes.</summary>
        private static void DumpLip(WaveLabController root, BarrelLipRenderer lip, string stem)
        {
            var lipObject = GameObject.Find("Barrel Lip");
            var mesh = lipObject != null ? lipObject.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null)
            {
                return;
            }

            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            var text = new System.Text.StringBuilder("i,x,y,z,u,v\n");
            for (var i = 0; i < vertices.Length; i++)
            {
                text.Append(System.FormattableString.Invariant(
                    $"{i},{vertices[i].x},{vertices[i].y},{vertices[i].z},{uvs[i].x},{uvs[i].y}\n"));
            }

            File.WriteAllText(stem + "_mesh.csv", text.ToString());

            var grid = root.Grid;
            text.Clear().Append("x,worldX,crestZ,eta,radius,curl,faceLength,troughEta,dirX,dirY,drawnCurl\n");
            for (var x = 0; x < grid.Width; x++)
            {
                var world = grid.CellToWorld(x, grid.Height / 2);
                if (lip.TryDrawnColumn(new Vector3(world.x, 0f, world.y), out var c, out var crest))
                {
                    text.Append(System.FormattableString.Invariant(
                        $"{x},{crest.x},{c.CrestZ},{c.Eta},{c.Radius},{c.Curl},{c.FaceLength},{c.TroughEta},{c.Direction.x},{c.Direction.y},{lip.DrawnCurl(x)}\n"));
                }
            }

            File.WriteAllText(stem + "_columns.csv", text.ToString());
        }

        private static bool Collapsed(Vector3[] vertices, int start, int count)
        {
            return (vertices[start + count - 1] - vertices[start]).sqrMagnitude < 1e-8f;
        }

        /// <summary>Same tick with the lip mesh hidden: whatever is still in
        /// this frame belongs to the water, not the lip.</summary>
        private static void SnapWithoutLip(BarrelLipRenderer lip, Camera camera, RenderTexture renderTexture, Texture2D texture, string path)
        {
            var visible = BarrelLipRenderer.GlobalMeshVisible;
            lip.SetMeshVisible(false);
            Snap(camera, renderTexture, texture, path);
            lip.SetMeshVisible(visible);
        }

        private static void Snap(Camera camera, RenderTexture renderTexture, Texture2D texture, string path)
        {
            var previous = camera.targetTexture;
            camera.targetTexture = renderTexture;
            camera.Render();
            RenderTexture.active = renderTexture;
            texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            texture.Apply();
            camera.targetTexture = previous;
            RenderTexture.active = null;
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }
    }
}
