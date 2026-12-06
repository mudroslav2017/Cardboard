using System.Runtime.CompilerServices;
using Unity.Collections;
using UnityEngine;

namespace Cardboard
{
    internal static class FactoryGearPerforation
    {
        // Impact processing runs on the main thread. Share the immutable UV geometry and clip buffers.
        static readonly ConditionalWeakTable<Mesh, Geometry> GeometryByMesh = new ConditionalWeakTable<Mesh, Geometry>();
        static readonly Vertex[] ClipA = new Vertex[8], ClipB = new Vertex[8];

        struct Vertex
        {
            public Vector2 uv, point;
            public static Vertex Lerp(Vertex a, Vertex b, float t) =>
                new Vertex { uv = Vector2.LerpUnclamped(a.uv, b.uv, t), point = Vector2.LerpUnclamped(a.point, b.point, t) };
        }

        readonly struct Triangle
        {
            public readonly Vertex a, b, c;
            public readonly Rect bounds;

            public Triangle(Vertex a, Vertex b, Vertex c)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                var min = Vector2.Min(a.point, Vector2.Min(b.point, c.point));
                var max = Vector2.Max(a.point, Vector2.Max(b.point, c.point));
                bounds = new Rect(min, max - min);
            }
        }

        sealed class Geometry
        {
            public readonly Triangle[][] faces;

            public Geometry(Mesh mesh)
            {
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                if (uv.Length != vertices.Length)
                {
                    faces = System.Array.Empty<Triangle[]>();
                    return;
                }

                var points = new Vertex[vertices.Length];
                for (int i = 0; i < points.Length; i++) points[i] = new Vertex { point = vertices[i], uv = uv[i] };
                faces = new Triangle[Mathf.Min(mesh.subMeshCount, 2)][];
                for (int side = 0; side < faces.Length; side++)
                {
                    var indices = mesh.GetTriangles(side);
                    var triangles = faces[side] = new Triangle[indices.Length / 3];
                    for (int i = 0; i < triangles.Length; i++)
                    {
                        int first = i * 3;
                        triangles[i] = new Triangle(points[indices[first]], points[indices[first + 1]], points[indices[first + 2]]);
                    }
                }
            }
        }

        internal const int MaskSize = 512;

        internal static bool Cut(Mesh mesh, int submesh, Rect footprint, NativeArray<byte> mask, int bytesPerPixel)
        {
            var geometry = GeometryByMesh.GetValue(mesh, key => new Geometry(key));
            if (submesh >= geometry.faces.Length) return false;
            bool changed = false;
            var a = ClipA;
            var b = ClipB;
            foreach (var triangle in geometry.faces[submesh])
            {
                if (!triangle.bounds.Overlaps(footprint)) continue;
                a[0] = triangle.a;
                a[1] = triangle.b;
                a[2] = triangle.c;
                int count = Clip(a, 3, b, 0, footprint.xMin, 1f);
                count = Clip(b, count, a, 0, footprint.xMax, -1f);
                count = Clip(a, count, b, 1, footprint.yMin, 1f);
                count = Clip(b, count, a, 1, footprint.yMax, -1f);
                for (int i = 1; i + 1 < count; i++)
                    changed |= Raster(a[0].uv, a[i].uv, a[i + 1].uv, mask, bytesPerPixel);
            }
            return changed;
        }

        static int Clip(Vertex[] input, int count, Vertex[] output, int axis, float plane, float side)
        {
            if (count < 3) return 0;
            int length = 0;
            Vertex previous = input[count - 1];
            float last = (previous.point[axis] - plane) * side;
            for (int i = 0; i < count; i++)
            {
                Vertex point = input[i];
                float now = (point.point[axis] - plane) * side;
                if ((now >= 0f) != (last >= 0f)) output[length++] = Vertex.Lerp(previous, point, last / (last - now));
                if (now >= 0f) output[length++] = point;
                previous = point;
                last = now;
            }
            return length;
        }

        static bool Raster(Vector2 a, Vector2 b, Vector2 c, NativeArray<byte> mask, int bytesPerPixel)
        {
            Vector2 u = b - a, v = c - a;
            float determinant = Cross(u, v);
            if (Mathf.Abs(determinant) < .00000001f) return false;
            float inv = 1f / determinant;
            Vector2 min = Vector2.Min(a, Vector2.Min(b, c));
            Vector2 max = Vector2.Max(a, Vector2.Max(b, c));
            int x0 = Mathf.Max(0, Mathf.FloorToInt(min.x * MaskSize)), x1 = Mathf.Min(MaskSize - 1, Mathf.CeilToInt(max.x * MaskSize));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(min.y * MaskSize)), y1 = Mathf.Min(MaskSize - 1, Mathf.CeilToInt(max.y * MaskSize));
            bool changed = false;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 sample = new Vector2((x + .5f) / MaskSize, (y + .5f) / MaskSize) - a;
                float bu = Cross(sample, v) * inv, bv = Cross(u, sample) * inv;
                if (bu < 0f || bv < 0f || bu + bv > 1f) continue;
                int index = (y * MaskSize + x) * bytesPerPixel;
                if (mask[index] != 0) continue;
                mask[index] = byte.MaxValue;
                changed = true;
            }
            return changed;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
