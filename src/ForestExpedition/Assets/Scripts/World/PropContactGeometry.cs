using System;
using System.Collections.Generic;
using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Small convex contact meshes sampled from the actual imported prop surface.</summary>
    internal static class PropContactGeometry
    {
        private readonly struct Face
        {
            public readonly int A, B, C;
            public Face(int a, int b, int c) { A = a; B = b; C = c; }
        }
        private readonly struct Edge
        {
            public readonly int A, B;
            public Edge(int a, int b) { A = a; B = b; }
        }

        public static Mesh StoneHull(GameObject model)
        {
            var source = new List<Vector3>();
            foreach (MeshFilter part in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (part.sharedMesh == null) continue;
                if (!part.sharedMesh.isReadable) throw new InvalidOperationException("Loose stone source must be readable: " + model.name);
                Matrix4x4 matrix = model.transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                foreach (Vector3 vertex in part.sharedMesh.vertices) source.Add(matrix.MultiplyPoint3x4(vertex));
            }
            if (source.Count < 4) throw new InvalidOperationException("Loose stone has no usable surface: " + model.name);
            var points = new List<Vector3>(26);
            // Face, edge and corner directions preserve broad resting faces and the
            // measured footprint without asking PhysX to simplify thousands of faces.
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        Vector3 direction = new Vector3(x, y, z), support = source[0];
                        float best = float.NegativeInfinity;
                        foreach (Vector3 vertex in source)
                        {
                            float distance = Vector3.Dot(vertex, direction);
                            if (distance > best) { best = distance; support = vertex; }
                        }
                        if (!points.Contains(support)) points.Add(support);
                    }
            var faces = Hull(points);
            var triangles = new int[faces.Count * 3];
            for (int i = 0; i < faces.Count; i++)
            { triangles[i * 3] = faces[i].A; triangles[i * 3 + 1] = faces[i].B; triangles[i * 3 + 2] = faces[i].C; }
            if (faces.Count < 4 || faces.Count > 48) throw new InvalidOperationException("Invalid bounded stone hull: " + model.name);
            var mesh = new Mesh { name = model.name + " convex prop contact", vertices = points.ToArray(), triangles = triangles };
            mesh.RecalculateBounds(); mesh.RecalculateNormals();
            Debug.Log("FOREST_PROP_HULL " + model.name + " vertices=" + points.Count + " triangles=" + faces.Count);
            return mesh;
        }

        private static List<Face> Hull(List<Vector3> points)
        {
            if (points.Count < 4) throw new InvalidOperationException("Stone support is not three dimensional.");
            int a = 0, b = 1, c = -1, d = -1;
            for (int i = 1; i < points.Count; i++)
                if ((points[i] - points[a]).sqrMagnitude > (points[b] - points[a]).sqrMagnitude) b = i;
            float best = 0;
            for (int i = 0; i < points.Count; i++)
            {
                float area = Vector3.Cross(points[b] - points[a], points[i] - points[a]).sqrMagnitude;
                if (area > best) { best = area; c = i; }
            }
            if (c < 0) throw new InvalidOperationException("Stone support is collinear.");
            Vector3 normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
            best = 0;
            for (int i = 0; i < points.Count; i++)
            {
                float distance = Mathf.Abs(Vector3.Dot(normal, points[i] - points[a]));
                if (distance > best) { best = distance; d = i; }
            }
            if (d < 0 || best < 0.00001f) throw new InvalidOperationException("Stone support is coplanar.");
            Vector3 interior = (points[a] + points[b] + points[c] + points[d]) * 0.25f;
            var faces = new List<Face>(48)
            {
                Outward(a, b, c, points, interior), Outward(a, d, b, points, interior),
                Outward(b, d, c, points, interior), Outward(c, d, a, points, interior)
            };
            var boundary = new List<Edge>();
            for (int point = 0; point < points.Count; point++)
            {
                if (point == a || point == b || point == c || point == d) continue;
                boundary.Clear();
                for (int face = faces.Count - 1; face >= 0; face--)
                {
                    Face f = faces[face];
                    Vector3 outward = Vector3.Cross(points[f.B] - points[f.A], points[f.C] - points[f.A]);
                    if (Vector3.Dot(outward, points[point] - points[f.A]) <= 0.000001f) continue;
                    Toggle(boundary, f.A, f.B); Toggle(boundary, f.B, f.C); Toggle(boundary, f.C, f.A);
                    faces.RemoveAt(face);
                }
                foreach (Edge edge in boundary) faces.Add(Outward(edge.A, edge.B, point, points, interior));
            }
            return faces;
        }

        private static Face Outward(int a, int b, int c, List<Vector3> points, Vector3 interior)
            => Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), interior - points[a]) > 0
                ? new Face(a, c, b) : new Face(a, b, c);

        private static void Toggle(List<Edge> boundary, int a, int b)
        {
            for (int i = 0; i < boundary.Count; i++)
                if ((boundary[i].A == b && boundary[i].B == a) || (boundary[i].A == a && boundary[i].B == b))
                { boundary.RemoveAt(i); return; }
            boundary.Add(new Edge(a, b));
        }
    }
}
