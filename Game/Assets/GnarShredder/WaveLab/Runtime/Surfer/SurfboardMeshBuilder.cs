using System.Collections.Generic;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    /// <summary>
    /// Procedurally constructs an authentic, high-performance surfboard mesh.
    /// Features:
    /// - Sleek pointed nose planform tapering to a squash tail
    /// - Continuous 3D nose rocker scoop and tail kick
    /// - Crowned deck with foiled, rounded hydrodynamic rails
    /// - Thruster fin setup (center fin + toed/canted side fins) underneath the tail
    /// </summary>
    public static class SurfboardMeshBuilder
    {
        public const float Length = 1.95f;
        public const float HalfLength = Length * 0.5f;
        public const float MaxWidth = 0.50f;
        public const float HalfWidth = MaxWidth * 0.5f;
        public const float CenterThickness = 0.065f;
        public const float NoseRocker = 0.11f;
        public const float TailRocker = 0.045f;

        public static Mesh BuildBoardMesh()
        {
            var mesh = new Mesh { name = "HighPerformance_Surfboard" };

            const int lengthSteps = 28;
            const int radialSteps = 20;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            // Generate rings along board length from tail (-HalfLength) to nose (+HalfLength)
            for (var i = 0; i <= lengthSteps; i++)
            {
                var t = i / (float)lengthSteps; // 0 (tail) to 1 (nose)
                var z = Mathf.Lerp(-HalfLength, HalfLength, t);
                var u = z / HalfLength; // -1 to +1

                // Planform width profile
                float w;
                if (u >= 0.1f)
                {
                    var noseFrac = (u - 0.1f) / 0.9f;
                    w = HalfWidth * Mathf.Sqrt(Mathf.Max(0f, 1f - noseFrac * noseFrac)) * (1f - 0.18f * noseFrac);
                }
                else
                {
                    var tailFrac = (0.1f - u) / 1.1f;
                    w = HalfWidth * (1f - 0.52f * Mathf.Pow(tailFrac, 1.8f));
                }
                w = Mathf.Max(w, 0.008f);

                // Rocker profile (vertical elevation of centerline)
                var rockerY = 0f;
                if (u > 0.15f)
                {
                    var rFrac = (u - 0.15f) / 0.85f;
                    rockerY = NoseRocker * (rFrac * rFrac);
                }
                else if (u < -0.15f)
                {
                    var rFrac = (-0.15f - u) / 0.85f;
                    rockerY = TailRocker * (rFrac * rFrac);
                }

                // Thickness profile
                var thick = CenterThickness * Mathf.Max(0.15f, 1f - 0.65f * (u * u));

                for (var j = 0; j < radialSteps; j++)
                {
                    var angle = (j / (float)radialSteps) * Mathf.PI * 2f; // 0 = right rail, pi/2 = top deck, pi = left rail, 3pi/2 = bottom
                    var cosA = Mathf.Cos(angle);
                    var sinA = Mathf.Sin(angle);

                    // Cross-section: crowned deck on top, foiled rails on sides, subtle concave bottom
                    var x = cosA * w;
                    var localY = sinA * (thick * 0.5f);
                    // Slight deck crown and rail foil
                    if (sinA > 0f)
                    {
                        localY *= (1f + 0.15f * (1f - Mathf.Abs(cosA)));
                    }

                    var y = rockerY + localY;
                    vertices.Add(new Vector3(x, y, z));
                    normals.Add(new Vector3(cosA, sinA, 0f).normalized);
                    uvs.Add(new Vector2(cosA * 0.5f + 0.5f, t));
                }
            }

            // Body ring triangles
            for (var i = 0; i < lengthSteps; i++)
            {
                var ringA = i * radialSteps;
                var ringB = (i + 1) * radialSteps;
                for (var j = 0; j < radialSteps; j++)
                {
                    var next = (j + 1) % radialSteps;
                    var a0 = ringA + j;
                    var a1 = ringA + next;
                    var b0 = ringB + j;
                    var b1 = ringB + next;

                    triangles.Add(a0);
                    triangles.Add(b0);
                    triangles.Add(a1);

                    triangles.Add(a1);
                    triangles.Add(b0);
                    triangles.Add(b1);
                }
            }

            // Cap tail (fan from center)
            var tailCenterIndex = vertices.Count;
            var tailRockerY = TailRocker;
            vertices.Add(new Vector3(0f, tailRockerY, -HalfLength));
            normals.Add(Vector3.back);
            uvs.Add(new Vector2(0.5f, 0f));
            for (var j = 0; j < radialSteps; j++)
            {
                var next = (j + 1) % radialSteps;
                triangles.Add(tailCenterIndex);
                triangles.Add(next);
                triangles.Add(j);
            }

            // Cap nose (fan from tip)
            var noseCenterIndex = vertices.Count;
            var noseRockerY = NoseRocker;
            vertices.Add(new Vector3(0f, noseRockerY, HalfLength));
            normals.Add(Vector3.forward);
            uvs.Add(new Vector2(0.5f, 1f));
            var lastRing = lengthSteps * radialSteps;
            for (var j = 0; j < radialSteps; j++)
            {
                var next = (j + 1) % radialSteps;
                triangles.Add(noseCenterIndex);
                triangles.Add(lastRing + j);
                triangles.Add(lastRing + next);
            }

            // Add Thruster Fins (Center Fin + 2 Side Fins)
            AppendFin(vertices, normals, uvs, triangles,
                new Vector3(0f, TailRocker * 0.5f - CenterThickness * 0.35f, -0.68f),
                scale: 0.11f, cantAngle: 0f, toeAngle: 0f);

            AppendFin(vertices, normals, uvs, triangles,
                new Vector3(-0.13f, TailRocker * 0.4f - CenterThickness * 0.30f, -0.55f),
                scale: 0.10f, cantAngle: -5f, toeAngle: 3.5f);

            AppendFin(vertices, normals, uvs, triangles,
                new Vector3(0.13f, TailRocker * 0.4f - CenterThickness * 0.30f, -0.55f),
                scale: 0.10f, cantAngle: 5f, toeAngle: -3.5f);

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AppendFin(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            Vector3 basePos,
            float scale,
            float cantAngle,
            float toeAngle)
        {
            var rotation = Quaternion.Euler(0f, toeAngle, cantAngle);

            // 2D dolphin-fin profile vertices (base to tip, swept backward)
            var profile = new[]
            {
                new Vector3(0f, 0f, 0.05f),      // base leading
                new Vector3(0f, -scale * 0.5f, 0.02f),  // mid leading
                new Vector3(0f, -scale, -0.04f),       // tip
                new Vector3(0f, -scale * 0.6f, -0.07f), // mid trailing
                new Vector3(0f, 0f, -0.05f)       // base trailing
            };

            var halfThick = 0.005f;
            var startIndex = vertices.Count;

            // Left face and right face for 3D fin foil
            for (var side = -1; side <= 1; side += 2)
            {
                for (var i = 0; i < profile.Length; i++)
                {
                    var p = profile[i];
                    p.x = side * (i == 2 ? 0.001f : halfThick); // foil tapers to sharp tip
                    var worldP = basePos + rotation * p;
                    vertices.Add(worldP);
                    normals.Add(rotation * (side * Vector3.right));
                    uvs.Add(new Vector2(0.5f, 0.1f));
                }
            }

            // Left face triangles
            triangles.Add(startIndex + 0);
            triangles.Add(startIndex + 1);
            triangles.Add(startIndex + 4);

            triangles.Add(startIndex + 1);
            triangles.Add(startIndex + 3);
            triangles.Add(startIndex + 4);

            triangles.Add(startIndex + 1);
            triangles.Add(startIndex + 2);
            triangles.Add(startIndex + 3);

            // Right face triangles (reversed winding)
            var rightStart = startIndex + 5;
            triangles.Add(rightStart + 0);
            triangles.Add(rightStart + 4);
            triangles.Add(rightStart + 1);

            triangles.Add(rightStart + 1);
            triangles.Add(rightStart + 4);
            triangles.Add(rightStart + 3);

            triangles.Add(rightStart + 1);
            triangles.Add(rightStart + 3);
            triangles.Add(rightStart + 2);

            // Leading/trailing edge seams
            for (var i = 0; i < 4; i++)
            {
                var l0 = startIndex + i;
                var l1 = startIndex + i + 1;
                var r0 = rightStart + i;
                var r1 = rightStart + i + 1;

                triangles.Add(l0);
                triangles.Add(r0);
                triangles.Add(l1);

                triangles.Add(r0);
                triangles.Add(r1);
                triangles.Add(l1);
            }
        }
    }
}
