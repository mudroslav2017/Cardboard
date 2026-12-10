using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    static class FactoryKitchenMeshCut
    {
        const float Epsilon = .00004f;
        const float WeldDistance = .0003f;
        static readonly Vector2[] PaperOpening =
        {
            new Vector2(1f, -.06f), new Vector2(.76f, .65f), new Vector2(.26f, .99f),
            new Vector2(-.42f, .88f), new Vector2(-.91f, .48f), new Vector2(-.98f, -.24f),
            new Vector2(-.56f, -.83f), new Vector2(.16f, -1f), new Vector2(.78f, -.63f)
        };

        struct Vertex
        {
            public Vector3 position, normal;
            public Vector2 uv;
            public static Vertex Mix(Vertex a, Vertex b, float t) => new Vertex
            {
                position = Vector3.LerpUnclamped(a.position, b.position, t),
                normal = Vector3.LerpUnclamped(a.normal, b.normal, t).normalized,
                uv = Vector2.LerpUnclamped(a.uv, b.uv, t)
            };
        }

        internal static Mesh TearOpening(Mesh source, Vector2 center, Vector2 radius)
        {
            var positions = source.vertices;
            int[] surface = source.triangles;
            // Keep a strip of original cardboard around the opening, including on narrow silhouettes.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                bool supported = true;
                foreach (var corner in PaperOpening)
                {
                    var point = center + Vector2.Scale(corner, radius + Vector2.one * .028f);
                    if (TryPaperDepth(point, positions, surface, out _)) continue;
                    supported = false;
                    break;
                }
                if (supported) break;
                radius *= .80f;
            }
            var outline = new Vector2[PaperOpening.Length];
            for (int i = 0; i < outline.Length; i++) outline[i] = center + Vector2.Scale(PaperOpening[i], radius);

            var result = CutPaper(source, outline);
            var faces = new Vector2[outline.Length];
            Bounds bounds = source.bounds;
            var fallbackDepth = Vector2.one * bounds.center.z + new Vector2(-.55f, .55f) * bounds.extents.z;
            for (int i = 0; i < outline.Length; i++)
                if (!TryPaperDepth(outline[i], positions, surface, out faces[i])) faces[i] = fallbackDepth;
            for (int i = 0; i < outline.Length; i++)
            {
                int next = (i + 1) % outline.Length;
                Vector2 a = outline[i], b = outline[next];
                Vector2 inward = (center - (a + b) * .5f).normalized;
                AddPaperLip(result, a, b, faces[i], faces[next], inward, Mathf.Min(radius.x, radius.y), i);
            }
            return BuildTornPaper(result, "Cardboard with a connected tear");
        }

        internal static Mesh TearFromEdge(Mesh source, Vector2 center, float side, float rise)
        {
            Bounds bounds = source.bounds;
            float tip = bounds.center.x + side * bounds.extents.x * .08f;
            float mouth = bounds.center.x + side * (bounds.extents.x + .08f);
            Vector2 Point(float along, float height) =>
                new Vector2(Mathf.Lerp(tip, mouth, along), center.y + (along - .35f) * rise + height);
            // Narrow at the root and open at the silhouette, leaving a continuous bridge across the body.
            var outline = new[]
            {
                Point(0f, 0f), Point(.19f, -.058f), Point(.42f, -.093f), Point(1f, -.148f),
                Point(1f, .162f), Point(.48f, .120f), Point(.23f, .078f), Point(.09f, .039f)
            };
            if (side < 0f) System.Array.Reverse(outline);

            var result = CutPaper(source, outline);
            var positions = source.vertices;
            var surface = source.triangles;
            var stops = new List<float>();
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
                Vector2 direction = b - a;
                Vector2 inward = new Vector2(-direction.y, direction.x).normalized;
                // Split the lip wherever it crosses the original mesh to stop the cut at the silhouette.
                stops.Clear();
                stops.Add(0f);
                stops.Add(1f);
                for (int j = 0; j < surface.Length; j += 3)
                {
                    FindPaperCrossing(a, b, positions[surface[j]], positions[surface[j + 1]], stops);
                    FindPaperCrossing(a, b, positions[surface[j + 1]], positions[surface[j + 2]], stops);
                    FindPaperCrossing(a, b, positions[surface[j + 2]], positions[surface[j]], stops);
                }
                stops.Sort();
                float start = 0f;
                foreach (float end in stops)
                {
                    if (end - start < Epsilon) continue;
                    Vector2 from = Vector2.Lerp(a, b, start);
                    Vector2 to = Vector2.Lerp(a, b, end);
                    start = end;
                    if (TryPaperDepth((from + to) * .5f, positions, surface, out _) &&
                        TryPaperDepth(from, positions, surface, out var fromDepth) &&
                        TryPaperDepth(to, positions, surface, out var toDepth))
                        AddPaperLip(result, from, to, fromDepth, toDepth, inward,
                            Mathf.Min(.085f, Vector2.Distance(from, to) * .65f), i);
                }
            }
            return BuildTornPaper(result, "Cardboard torn from the edge");
        }

        static void FindPaperCrossing(Vector2 a, Vector2 b, Vector2 from, Vector2 to, List<float> stops)
        {
            float before = Turn(a, b, from), after = Turn(a, b, to);
            if ((before < 0f) == (after < 0f)) return;
            Vector2 crossing = Vector2.LerpUnclamped(from, to, before / (before - after));
            Vector2 direction = b - a;
            float t = Vector2.Dot(crossing - a, direction) / direction.sqrMagnitude;
            if (t > Epsilon && t < 1f - Epsilon) stops.Add(t);
        }

        static Half CutPaper(Mesh source, Vector2[] outline)
        {
            var positions = source.vertices;
            var normals = source.normals;
            var uv = source.uv;
            Vector2 min = outline[0], max = outline[0];
            foreach (Vector2 point in outline)
            {
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            var input = new Vertex[positions.Length];
            for (int i = 0; i < input.Length; i++)
                input[i] = new Vertex { position = positions[i], normal = normals[i], uv = uv[i] };
            var result = new Half(source.subMeshCount + 1);
            var polygon = new List<Vertex>(12);
            var inside = new List<Vertex>(12);
            var outside = new List<Vertex>(12);
            for (int material = 0; material < source.subMeshCount; material++)
            {
                var indices = source.GetTriangles(material);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = input[indices[i]];
                    var b = input[indices[i + 1]];
                    var c = input[indices[i + 2]];
                    if (Mathf.Max(a.position.x, Mathf.Max(b.position.x, c.position.x)) < min.x ||
                        Mathf.Min(a.position.x, Mathf.Min(b.position.x, c.position.x)) > max.x ||
                        Mathf.Max(a.position.y, Mathf.Max(b.position.y, c.position.y)) < min.y ||
                        Mathf.Min(a.position.y, Mathf.Min(b.position.y, c.position.y)) > max.y)
                    {
                        result.Add(material, a, b, c);
                        continue;
                    }

                    polygon.Clear();
                    polygon.Add(a); polygon.Add(b); polygon.Add(c);
                    for (int side = 0; side < outline.Length && polygon.Count > 0; side++)
                    {
                        DividePaper(polygon, outline[side], outline[(side + 1) % outline.Length], inside, outside);
                        for (int j = 1; j + 1 < outside.Count; j++)
                            result.Add(material, outside[0], outside[j], outside[j + 1]);
                        (polygon, inside) = (inside, polygon);
                    }
                }
            }

            return result;
        }

        static void AddPaperLip(Half result, Vector2 a, Vector2 b, Vector2 depthA, Vector2 depthB,
            Vector2 inward, float flap, int edge)
        {
            Vector3 frontA = new Vector3(a.x, a.y, depthA.y);
            Vector3 frontB = new Vector3(b.x, b.y, depthB.y);
            Vector3 backA = new Vector3(a.x, a.y, depthA.x);
            Vector3 backB = new Vector3(b.x, b.y, depthB.x);
            result.AddCap(frontA, backB, backA, inward, Vector3.right, Vector3.forward);
            result.AddCap(frontA, frontB, backB, inward, Vector3.right, Vector3.forward);
            // Fold connected tabs along alternating edges.
            bool front = edge % 2 == 0;
            Vector2 tip = Vector2.Lerp(a, b, front ? .34f : .69f) + inward * flap * (edge % 3 == 0 ? .55f : .22f);
            float depth = front ? Mathf.Lerp(frontA.z, frontB.z, .5f) + flap * .95f :
                Mathf.Lerp(backA.z, backB.z, .5f) - flap * .75f;
            Vector3 foldA = front ? frontA : backB;
            Vector3 foldB = front ? frontB : backA;
            Vector3 foldTip = new Vector3(tip.x, tip.y, depth);
            var normal = Vector3.Cross(foldB - foldA, foldTip - foldA).normalized;
            result.AddCap(foldA, foldB, foldTip, normal, Vector3.right, Vector3.forward);
        }

        static Mesh BuildTornPaper(Half result, string name)
        {
            var mesh = result.Build();
            mesh.name = name;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        static void DividePaper(List<Vertex> polygon, Vector2 a, Vector2 b, List<Vertex> inside, List<Vertex> outside)
        {
            inside.Clear(); outside.Clear();
            Vertex previous = polygon[polygon.Count - 1];
            float previousDistance = Turn(a, b, previous.position);
            foreach (var vertex in polygon)
            {
                float distance = Turn(a, b, vertex.position);
                if ((distance >= 0f) != (previousDistance >= 0f))
                {
                    var crossing = Vertex.Mix(previous, vertex, previousDistance / (previousDistance - distance));
                    inside.Add(crossing); outside.Add(crossing);
                }
                (distance >= 0f ? inside : outside).Add(vertex);
                previous = vertex;
                previousDistance = distance;
            }
        }

        static bool TryPaperDepth(Vector2 point, Vector3[] positions, int[] indices, out Vector2 depthRange)
        {
            float back = float.PositiveInfinity, front = float.NegativeInfinity;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = positions[indices[i]];
                var b = positions[indices[i + 1]];
                var c = positions[indices[i + 2]];
                float area = Turn(a, b, c);
                if (Mathf.Abs(area) < 1e-8f) continue;
                float u = Turn(point, b, c) / area;
                float v = Turn(point, c, a) / area;
                float w = 1f - u - v;
                if (u < -.001f || v < -.001f || w < -.001f) continue;
                float depth = u * a.z + v * b.z + w * c.z;
                back = Mathf.Min(back, depth);
                front = Mathf.Max(front, depth);
            }
            depthRange = new Vector2(back, front);
            return front > back;
        }

        public static bool TrySplit(Mesh mesh, Vector3 point, Vector3 normal, Vector3 blade, float halfLength,
            out Mesh first, out Mesh second, bool separateCap = false)
        {
            first = second = null;
            var bounds = mesh.bounds;
            float distance = Vector3.Dot(bounds.center - point, normal);
            float reach = Mathf.Abs(normal.x) * bounds.extents.x + Mathf.Abs(normal.y) * bounds.extents.y + Mathf.Abs(normal.z) * bounds.extents.z;
            if (Mathf.Abs(distance) >= reach - Epsilon) return false;

            var positions = mesh.vertices;
            var normals = mesh.normals;
            var texcoords = mesh.uv;
            var vertices = new Vertex[positions.Length];
            for (int i = 0; i < vertices.Length; i++) vertices[i] = new Vertex
            { position = positions[i], normal = normals[i], uv = texcoords.Length == positions.Length ? texcoords[i] : Vector2.zero };
            int materials = mesh.subMeshCount + (separateCap ? 1 : 0);
            var positive = new Half(materials);
            var negative = new Half(materials);
            var seam = new List<(Vector3 a, Vector3 b)>();
            var triangle = new Vertex[3];
            var distances = new float[3];
            var polygon = new Vertex[4];
            for (int material = 0; material < mesh.subMeshCount; material++)
            {
                var indices = mesh.GetTriangles(material);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    for (int corner = 0; corner < 3; corner++)
                    {
                        triangle[corner] = vertices[indices[i + corner]];
                        float signed = Vector3.Dot(triangle[corner].position - point, normal);
                        distances[corner] = Mathf.Abs(signed) < Epsilon ? 0 : signed;
                    }
                    var a = new Vector3();
                    var b = new Vector3();
                    int crossings = 0;
                    for (int j = 0; j < 3; j++)
                    {
                        int next = (j + 1) % 3;
                        if (distances[j] * distances[next] > 0 || distances[j] == 0 && distances[next] == 0) continue;
                        var hit = Vertex.Mix(triangle[j], triangle[next], distances[j] / (distances[j] - distances[next])).position;
                        if (crossings == 0) { a = hit; crossings = 1; }
                        else if ((hit - a).sqrMagnitude > Epsilon * Epsilon) { b = hit; crossings = 2; }
                    }
                    if (crossings == 2)
                    {
                        if (Mathf.Abs(Vector3.Dot(a - point, blade)) > halfLength || Mathf.Abs(Vector3.Dot(b - point, blade)) > halfLength)
                            return false;
                        seam.Add((a, b));
                    }
                    Clip(positive, material, triangle, distances, polygon, 1);
                    Clip(negative, material, triangle, distances, polygon, -1);
                }
            }
            if (seam.Count == 0 || !positive.HasSurface || !negative.HasSurface) return false;
            Cap(positive, negative, seam, normal);
            first = positive.Build();
            second = negative.Build();
            return true;
        }

        static void Clip(Half half, int material, Vertex[] triangle, float[] distances, Vertex[] polygon, int sign)
        {
            int count = 0;
            for (int i = 0; i < 3; i++)
            {
                int next = (i + 1) % 3;
                if (distances[i] * sign >= 0) polygon[count++] = triangle[i];
                if (distances[i] * distances[next] < 0)
                    polygon[count++] = Vertex.Mix(triangle[i], triangle[next], distances[i] / (distances[i] - distances[next]));
            }
            for (int i = 1; i + 1 < count; i++) half.Add(material, polygon[0], polygon[i], polygon[i + 1]);
        }

        static void Cap(Half positive, Half negative, List<(Vector3 a, Vector3 b)> seam, Vector3 normal)
        {
            var reference = Mathf.Abs(normal.y) > .99f ? Vector3.forward : Vector3.up;
            var u = Vector3.Cross(reference, normal).normalized;
            var v = Vector3.Cross(normal, u);
            var loop = new List<Vector3>();
            while (seam.Count > 0)
            {
                int last = seam.Count - 1;
                var initial = seam[last];
                seam.RemoveAt(last);
                loop.Clear();
                loop.Add(initial.a);
                loop.Add(initial.b);
                while ((loop[loop.Count - 1] - loop[0]).sqrMagnitude > WeldDistance * WeldDistance)
                {
                    Vector3 end = loop[loop.Count - 1];
                    int found = seam.FindIndex(edge => (edge.a - end).sqrMagnitude <= WeldDistance * WeldDistance ||
                        (edge.b - end).sqrMagnitude <= WeldDistance * WeldDistance);
                    if (found < 0) break;
                    var edge = seam[found];
                    loop.Add((edge.a - end).sqrMagnitude <= WeldDistance * WeldDistance ? edge.b : edge.a);
                    seam.RemoveAt(found);
                }
                if (loop.Count < 4 || (loop[loop.Count - 1] - loop[0]).sqrMagnitude > WeldDistance * WeldDistance) continue;
                loop.RemoveAt(loop.Count - 1);
                FillLoop(positive, negative, loop, normal, u, v);
            }
        }

        static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x-a.x)*(c.y-a.y) - (b.y-a.y)*(c.x-a.x);

        static void FillLoop(Half positive, Half negative, List<Vector3> loop, Vector3 normal, Vector3 u, Vector3 v)
        {
            var points = loop.ConvertAll(p => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)));
            float area = 0;
            for (int i = 0; i < points.Count; i++) area += Turn(Vector2.zero, points[i], points[(i + 1) % points.Count]);
            if (area < 0) { points.Reverse(); loop.Reverse(); }
            int cursor = 0, rejected = 0;
            while (points.Count >= 3 && rejected < points.Count)
            {
                int before = (cursor + points.Count - 1) % points.Count;
                int after = (cursor + 1) % points.Count;
                var a = points[before]; var b = points[cursor]; var c = points[after];
                float turn = Turn(a, b, c);
                bool ear = turn > 0;
                if (ear)
                    for (int i = 0; i < points.Count; i++)
                        if (i != before && i != cursor && i != after && Turn(a,b,points[i]) > 0 && Turn(b,c,points[i]) > 0 && Turn(c,a,points[i]) > 0)
                        { ear = false; break; }
                if (ear)
                {
                    negative.AddCap(loop[before], loop[cursor], loop[after], normal, u, v);
                    positive.AddCap(loop[before], loop[after], loop[cursor], -normal, u, v);
                }
                if (ear || Mathf.Abs(turn) < 1e-9f)
                {
                    points.RemoveAt(cursor);
                    loop.RemoveAt(cursor);
                    rejected = 0;
                }
                else { cursor++; rejected++; }
                if (cursor >= points.Count) cursor = 0;
            }
        }

        public static float Volume(Mesh mesh)
        {
            var vertices = mesh.vertices;
            float result = 0;
            for (int material = 0; material < mesh.subMeshCount; material++)
            {
                var indices = mesh.GetTriangles(material);
                for (int i = 0; i < indices.Length; i += 3)
                    result += Vector3.Dot(vertices[indices[i]], Vector3.Cross(vertices[indices[i+1]], vertices[indices[i+2]]));
            }
            return Mathf.Abs(result) / 6f;
        }

        public static Mesh CreateCollisionMesh(Mesh model)
        {
            var vertices = model.vertices;
            var outline = new List<Vector2>();
            for (int i = 0; i < 24; i++)
            {
                float angle = i * (Mathf.PI * 2 / 24);
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float distance = float.NegativeInfinity;
                Vector2 support = default;
                foreach (var vertex in vertices)
                {
                    var point = new Vector2(vertex.x, vertex.z);
                    float along = Vector2.Dot(point, direction);
                    if (along <= distance) continue;
                    distance = along;
                    support = point;
                }
                if (!outline.Exists(point => (point - support).sqrMagnitude < 1e-9f)) outline.Add(support);
            }
            return outline.Count >= 3 && FactoryKitchenSlice.Area(outline) > .000002f
                ? FactoryKitchenSlice.CreateMesh(outline.ToArray(), Mathf.Max(.015f, model.bounds.size.y)) : null;
        }

        sealed class Half
        {
            readonly List<Vector3> positions = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int>[] groups;
            public bool HasSurface => positions.Count > 0;

            public Half(int materials)
            {
                groups = new List<int>[materials];
                for (int i = 0; i < materials; i++) groups[i] = new List<int>();
            }

            public void Add(int material, Vertex a, Vertex b, Vertex c)
            {
                if (Vector3.Cross(b.position - a.position, c.position - a.position).sqrMagnitude < 1e-16f) return;
                AddVertex(material,a); AddVertex(material,b); AddVertex(material,c);
            }

            void AddVertex(int material, Vertex vertex)
            {
                groups[material].Add(positions.Count);
                positions.Add(vertex.position); normals.Add(vertex.normal); uv.Add(vertex.uv);
            }

            public void AddCap(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector3 u, Vector3 v) =>
                Add(groups.Length - 1, CapVertex(a, normal, u, v), CapVertex(b, normal, u, v), CapVertex(c, normal, u, v));

            static Vertex CapVertex(Vector3 point, Vector3 normal, Vector3 u, Vector3 v) => new Vertex
            {
                position = point, normal = normal,
                uv = new Vector2(.92f + Mathf.Clamp(Vector3.Dot(point, v), -.12f, .12f) * .035f, .5f + Mathf.Clamp(Vector3.Dot(point, u), -.36f, .36f))
            };

            public Mesh Build()
            {
                var mesh = new Mesh { name = "Sliced ingredient", subMeshCount = groups.Length };
                if (positions.Count > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
                for (int i = 0; i < groups.Length; i++) mesh.SetTriangles(groups[i], i);
                return mesh;
            }
        }
    }
}
