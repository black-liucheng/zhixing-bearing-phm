using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zhixing.Workshop
{
    internal static class SectionMesh
    {
        const float SliceTolerance = 0.000005f;

        struct Vertex
        {
            public Vector3 point, normal;

            public Vertex(Vector3 point, Vector3 normal)
            {
                this.point = point;
                this.normal = normal;
            }
        }

        struct Segment
        {
            public Vector2 bottom, top;

            public Segment(Vector2 a, Vector2 b)
            {
                bottom = a.y < b.y ? a : b;
                top = a.y < b.y ? b : a;
            }

            public float XAt(float y) =>
                Mathf.LerpUnclamped(bottom.x, top.x, (y - bottom.y) / (top.y - bottom.y));
        }

        public static Mesh Cut(Mesh source, Transform transform, Plane plane, Vector3 origin)
        {
            var tangent = Vector3.Cross(plane.normal, Mathf.Abs(plane.normal.y) > 0.9f ?
                Vector3.right : Vector3.up).normalized;
            var bitangent = Vector3.Cross(plane.normal, tangent);
            var localNormal = transform.localToWorldMatrix.transpose.MultiplyVector(plane.normal).normalized;
            var points = source.vertices;
            var normals = source.normals;
            var triangles = source.triangles;
            var distances = new float[points.Length];
            for (int i = 0; i < points.Length; i++)
                distances[i] = plane.GetDistanceToPoint(transform.TransformPoint(points[i]));

            var vertices = new List<Vector3>(points.Length);
            var outNormals = new List<Vector3>(points.Length);
            var uv = new List<Vector2>(points.Length);
            var surface = new List<int>(triangles.Length);
            var cap = new List<int>();
            var segments = new List<Segment>();
            var polygon = new Vertex[4];
            for (int triangle = 0; triangle < triangles.Length; triangle += 3)
            {
                int count = 0, intersections = 0;
                Vector3 first = default, second = default;
                for (int i = 0; i < 3; i++)
                {
                    int a = triangles[triangle + i], b = triangles[triangle + (i + 1) % 3];
                    bool fromKept = distances[a] <= 0, toKept = distances[b] <= 0;
                    if (fromKept)
                        polygon[count++] = new Vertex(points[a], normals[a]);
                    if (fromKept == toKept) continue;
                    float t = distances[a] / (distances[a] - distances[b]);
                    var point = Vector3.LerpUnclamped(points[a], points[b], t);
                    var normal = Vector3.LerpUnclamped(normals[a], normals[b], t).normalized;
                    polygon[count++] = new Vertex(point, normal);
                    if (intersections++ == 0) first = point;
                    else second = point;
                }

                if (count < 3) continue;
                int start = vertices.Count;
                for (int i = 0; i < count; i++)
                    Append(polygon[i].point, polygon[i].normal, Vector2.zero);
                for (int i = 1; i < count - 1; i++)
                {
                    surface.Add(start);
                    surface.Add(start + i);
                    surface.Add(start + i + 1);
                }
                if (intersections == 2)
                {
                    var segment = new Segment(Project(first), Project(second));
                    if (segment.top.y - segment.bottom.y > SliceTolerance) segments.Add(segment);
                }
            }

            // Pair the intersections of each strip. The gaps between pairs preserve holes
            // in the rings and the openings between disconnected rollers.
            var levels = new List<float>(segments.Count * 2);
            foreach (var segment in segments)
            {
                levels.Add(segment.bottom.y);
                levels.Add(segment.top.y);
            }
            levels.Sort();
            var crossings = new List<Segment>();
            for (int row = 0; row < levels.Count - 1; row++)
            {
                float low = levels[row], high = levels[row + 1];
                if (high - low <= SliceTolerance) continue;
                float mid = (low + high) * 0.5f;
                crossings.Clear();
                foreach (var segment in segments)
                    if (mid > segment.bottom.y && mid < segment.top.y) crossings.Add(segment);
                crossings.Sort((a, b) => a.XAt(mid).CompareTo(b.XAt(mid)));
                for (int i = 0; i + 1 < crossings.Count; i += 2)
                {
                    var left = crossings[i];
                    var right = crossings[i + 1];
                    if (right.XAt(mid) - left.XAt(mid) <= SliceTolerance) continue;
                    int start = vertices.Count;
                    AddCap(left.XAt(low), low);
                    AddCap(right.XAt(low), low);
                    AddCap(right.XAt(high), high);
                    AddCap(left.XAt(high), high);
                    cap.Add(start);
                    cap.Add(start + 1);
                    cap.Add(start + 2);
                    cap.Add(start);
                    cap.Add(start + 2);
                    cap.Add(start + 3);
                }
            }

            var mesh = new Mesh { name = source.name + " section", subMeshCount = 2 };
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(outNormals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(surface, 0, false);
            mesh.SetTriangles(cap, 1, true);
            return mesh;

            void Append(Vector3 point, Vector3 normal, Vector2 texture)
            {
                vertices.Add(point);
                outNormals.Add(normal);
                uv.Add(texture);
            }

            Vector2 Project(Vector3 local)
            {
                var offset = transform.TransformPoint(local) - origin;
                return new Vector2(Vector3.Dot(offset, tangent), Vector3.Dot(offset, bitangent));
            }

            void AddCap(float x, float y)
            {
                var world = origin + tangent * x + bitangent * y;
                Append(transform.InverseTransformPoint(world), localNormal, new Vector2(x, y));
            }
        }
    }
}
