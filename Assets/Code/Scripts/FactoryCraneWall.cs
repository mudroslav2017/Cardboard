using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cardboard
{
    [RequireComponent(typeof(BoxCollider), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class FactoryCraneWall : MonoBehaviour
    {
        const float CellSize = .43f;
        const float DentSpeed = 1.35f;
        const float BreakSpeed = 2.55f;
        const float HookRadiusScale = .65f;
        const char Intact = '0', Dented = '1', Torn = '2';

        FactoryCraneJob crane;
        BoxCollider solid;
        MeshCollider perforated;
        MeshFilter filter;
        MeshRenderer panel;
        Mesh originalMesh, tornMesh;
        Material originalMaterial, bruisedMaterial, edgeMaterial;
        Vector3 across, normal, widthAxis, heightAxis, depthAxis;
        Vector2 worldSize;
        Vector2Int grid;
        Vector2[] corners;
        char[] cells;
        FaceUv frontUv, backUv;
        float nextImpact;
        bool dirty, hasHole;

        internal string DamageState { get; private set; } = "";

        void Awake()
        {
            solid = GetComponent<BoxCollider>();
            filter = GetComponent<MeshFilter>();
            panel = GetComponent<MeshRenderer>();
            originalMesh = filter.sharedMesh;
            originalMaterial = panel.sharedMaterial;

            var size = solid.size;
            bool thinAlongX = transform.TransformVector(Vector3.right * size.x).magnitude <
                transform.TransformVector(Vector3.forward * size.z).magnitude;
            across = thinAlongX ? Vector3.back : Vector3.right;
            normal = Vector3.Cross(across, Vector3.up);
            widthAxis = Vector3.Scale(across, size);
            heightAxis = Vector3.up * size.y;
            depthAxis = Vector3.Scale(normal, size);
            worldSize = new Vector2(transform.TransformVector(widthAxis).magnitude,
                transform.TransformVector(heightAxis).magnitude);
            grid = new Vector2Int(Mathf.CeilToInt(worldSize.x / CellSize), Mathf.CeilToInt(worldSize.y / CellSize));
            cells = new char[grid.x * grid.y];
            Array.Fill(cells, Intact);
        }

        internal void BindToCrane(FactoryCraneJob owner) => crane = owner;

        void OnCollisionEnter(Collision collision)
        {
            if (crane) crane.HitWall(this, collision);
        }

        internal bool TakeImpact(Vector3 point, float speed, bool fromHook)
        {
            if (speed < DentSpeed || Time.fixedTime < nextImpact) return false;
            var relative = transform.InverseTransformPoint(point) - solid.center;
            var hit = new Vector2(Mathf.Clamp01(Vector3.Dot(relative, across) / widthAxis.magnitude + .5f),
                Mathf.Clamp01(relative.y / heightAxis.y + .5f));
            bool strong = speed >= BreakSpeed;
            float radius = strong ? Mathf.Lerp(.83f, 1.45f, Mathf.InverseLerp(BreakSpeed, 6f, speed)) : .54f;
            if (fromHook) radius *= HookRadiusScale;
            bool changed = false;
            for (int y = 0; y < grid.y; y++)
            for (int x = 0; x < grid.x; x++)
            {
                int index = y * grid.x + x;
                var cellCenter = new Vector2((x + .5f) / grid.x, (y + .5f) / grid.y);
                if (cells[index] == Torn || Vector2.Scale(cellCenter - hit, worldSize).sqrMagnitude > radius * radius)
                    continue;
                cells[index] = strong || cells[index] == Dented ? Torn : Dented;
                hasHole |= cells[index] == Torn;
                changed = true;
            }
            if (!changed) return false;
            DamageState = new string(cells);
            nextImpact = Time.fixedTime + .22f;
            dirty = true;
            return true;
        }

        internal bool ApplyDamage(string state)
        {
            if (state == DamageState) return true;
            if (string.IsNullOrEmpty(state))
            {
                Restore();
                return true;
            }
            if (state.Length != cells.Length) return false;
            foreach (char cell in state)
                if (cell < Intact || cell > Torn) return false;
            state.CopyTo(0, cells, 0, cells.Length);
            hasHole = state.IndexOf(Torn) >= 0;
            DamageState = state;
            dirty = true;
            return true;
        }

        internal void Restore()
        {
            nextImpact = 0f;
            if (DamageState.Length == 0) return;
            Array.Fill(cells, Intact);
            DamageState = "";
            dirty = hasHole = false;
            filter.sharedMesh = originalMesh;
            panel.sharedMaterials = new[] { originalMaterial };
            if (perforated)
            {
                perforated.enabled = false;
                perforated.sharedMesh = null;
            }
            solid.enabled = true;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            if (!tornMesh) PrepareMesh();
            if (perforated) perforated.sharedMesh = null;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new[] { new List<int>(), new List<int>(), new List<int>() };

            for (int y = 0; y < grid.y; y++)
            for (int x = 0; x < grid.x; x++)
            {
                char cell = cells[y * grid.x + x];
                if (cell == Torn) continue;
                int material = cell == Dented ? 1 : 0;
                var a = Corner(x, y);
                var b = Corner(x + 1, y);
                var c = Corner(x + 1, y + 1);
                var d = Corner(x, y + 1);

                void Face(Vector2 first, Vector2 second, Vector2 third, Vector2 fourth, float depth, FaceUv mapping)
                {
                    AddQuad(faces[material], vertices.Count);
                    vertices.Add(Point(first, depth));
                    vertices.Add(Point(second, depth));
                    vertices.Add(Point(third, depth));
                    vertices.Add(Point(fourth, depth));
                    uv.Add(mapping.At(first));
                    uv.Add(mapping.At(second));
                    uv.Add(mapping.At(third));
                    uv.Add(mapping.At(fourth));
                }

                void Edge(int neighborX, int neighborY, Vector2 first, Vector2 second)
                {
                    bool outside = neighborX < 0 || neighborX >= grid.x || neighborY < 0 || neighborY >= grid.y;
                    if (!outside && cells[neighborY * grid.x + neighborX] != Torn) return;
                    AddQuad(faces[outside ? 0 : 2], vertices.Count);
                    vertices.Add(Point(second, .5f));
                    vertices.Add(Point(first, .5f));
                    vertices.Add(Point(first, -.5f));
                    vertices.Add(Point(second, -.5f));
                    uv.Add(Vector2.right);
                    uv.Add(Vector2.zero);
                    uv.Add(Vector2.up);
                    uv.Add(Vector2.one);
                }

                Face(a, b, c, d, .5f, frontUv);
                Face(d, c, b, a, -.5f, backUv);
                Edge(x, y - 1, a, b);
                Edge(x + 1, y, b, c);
                Edge(x, y + 1, c, d);
                Edge(x - 1, y, d, a);
            }

            tornMesh.Clear();
            tornMesh.SetVertices(vertices);
            tornMesh.SetUVs(0, uv);
            tornMesh.subMeshCount = faces.Length;
            for (int i = 0; i < faces.Length; i++) tornMesh.SetTriangles(faces[i], i, false);
            tornMesh.RecalculateBounds();
            tornMesh.RecalculateNormals();
            tornMesh.RecalculateTangents();
            filter.sharedMesh = tornMesh;
            panel.sharedMaterials = new[] { originalMaterial, bruisedMaterial, edgeMaterial };

            solid.enabled = !hasHole;
            if (!hasHole) return;
            if (!perforated)
            {
                perforated = gameObject.AddComponent<MeshCollider>();
                perforated.sharedMaterial = solid.sharedMaterial;
            }
            perforated.enabled = vertices.Count > 0;
            if (perforated.enabled) perforated.sharedMesh = tornMesh;
        }

        void PrepareMesh()
        {
            tornMesh = new Mesh { name = name + " fractures" };
            bruisedMaterial = Tint(.72f, .54f, .39f);
            edgeMaterial = Tint(.48f, .33f, .21f);
            frontUv = ReadFaceUv(normal);
            backUv = ReadFaceUv(-normal);
            corners = new Vector2[(grid.x + 1) * (grid.y + 1)];
            var random = new System.Random(87);
            for (int y = 0; y <= grid.y; y++)
            for (int x = 0; x <= grid.x; x++)
            {
                // Neighboring cells share corners so only torn cells leave gaps.
                float jitterX = x > 0 && x < grid.x ? .36f * ((float)random.NextDouble() - .5f) : 0f;
                float jitterY = y > 0 && y < grid.y ? .36f * ((float)random.NextDouble() - .5f) : 0f;
                corners[y * (grid.x + 1) + x] = new Vector2((x + jitterX) / grid.x, (y + jitterY) / grid.y);
            }
        }

        Material Tint(float r, float g, float b)
        {
            var material = new Material(originalMaterial);
            material.color *= new Color(r, g, b, 1f);
            return material;
        }

        FaceUv ReadFaceUv(Vector3 direction)
        {
            var mapping = new FaceUv { across = Vector2.right, up = Vector2.up };
            if (!originalMesh.isReadable) return mapping;
            var vertices = originalMesh.vertices;
            var normals = originalMesh.normals;
            var uv = originalMesh.uv;
            Vector2 bottomRight = Vector2.right, topLeft = Vector2.up;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (Vector3.Dot(normals[i], direction) < .99f) continue;
                var fromCenter = vertices[i] - originalMesh.bounds.center;
                bool right = Vector3.Dot(fromCenter, across) > 0;
                if (!right && fromCenter.y < 0) mapping.origin = uv[i];
                if (right && fromCenter.y < 0) bottomRight = uv[i];
                if (!right && fromCenter.y > 0) topLeft = uv[i];
            }
            mapping.across = bottomRight - mapping.origin;
            mapping.up = topLeft - mapping.origin;
            return mapping;
        }

        Vector2 Corner(int x, int y) => corners[y * (grid.x + 1) + x];
        Vector3 Point(Vector2 corner, float depth) => solid.center +
            widthAxis * (corner.x - .5f) + heightAxis * (corner.y - .5f) + depthAxis * depth;

        static void AddQuad(List<int> triangles, int first)
        {
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        struct FaceUv
        {
            public Vector2 origin, across, up;
            public Vector2 At(Vector2 point) => origin + across * point.x + up * point.y;
        }

        void OnDestroy()
        {
            if (tornMesh) Destroy(tornMesh);
            if (bruisedMaterial) Destroy(bruisedMaterial);
            if (edgeMaterial) Destroy(edgeMaterial);
        }
    }
}
