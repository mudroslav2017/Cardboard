using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    public static class FactoryEquipmentAppearance
    {
        const string ScenePath = "Assets/Scenes/FactoryShift.unity";
        const string Source = "Assets/Game_Assets/Cardboard/Stepler/";
        const string ModelPath = Source + "stapler.fbx";
        const string CraneModelPath = "Assets/Game_Assets/Cardboard/Crane/Crane.fbx";
        const string StaplerMaterial = Source + "Materials/M_Stapler_Base (5) 1.mat";
        const string Generated = "Assets/Game_Assets/Generated/";
        const string StaplerMeshes = Generated + "Imported Stapler Meshes.asset";
        const string GridMaterial = Generated + "Equipment ProBuilder White.mat";
        const float StaplerLength = .62f;
        const float StaplerBottom = -.123f;

        public static void ApplyBatch()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            Apply(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save " + ScenePath);
        }

        [MenuItem("Cardboard/Apply equipment models and materials")]
        static void ApplyOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Open FactoryShift in Edit Mode.");
            Apply(scene);
        }

        static T Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        static void Apply(Scene scene)
        {
            ReplaceStapler(Find<FactoryStapler>(scene));
            var grid = GetGrid();
            foreach (var root in EquipmentRoots(Find<FactoryCraneJob>(scene)))
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh) continue;
                if (AssetDatabase.GetAssetPath(filter.sharedMesh) == CraneModelPath) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++) slots[i] = grid;
                renderer.sharedMaterials = slots;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static IEnumerable<Transform> EquipmentRoots(FactoryCraneJob crane)
        {
            var data = new SerializedObject(crane);
            foreach (var property in new[] { "chassis", "hoistLine", "hook", "forklift" })
                yield return ((Component)data.FindProperty(property).objectReferenceValue).transform;
        }

        internal static Material GetGrid()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GridMaterial);
            if (material) return material;
            var grid = AssetDatabase.LoadAssetAtPath<Texture2D>(Generated + "ProBuilderGridBox_Default.png");
            if (!grid) throw new InvalidOperationException("Missing the ProBuilder grid texture.");
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.color = Color.white;
            material.mainTexture = grid;
            material.SetFloat("_Smoothness", 0f);
            AssetDatabase.CreateAsset(material, GridMaterial);
            return material;
        }

        static void ReplaceStapler(FactoryStapler stapler)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(StaplerMaterial);
            if (!material) throw new InvalidOperationException("Missing the imported stapler material.");
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) throw new InvalidOperationException("Missing the imported stapler FBX.");
            bool alreadyReadable = importer.isReadable;
            if (!alreadyReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }

            Mesh body, handle;
            Bounds displayBounds;
            Vector3 hinge;
            try
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
                var mesh = asset.GetComponentsInChildren<MeshFilter>(true).Single().sharedMesh;
                Split(mesh, out body, out handle, out displayBounds, out hinge);
            }
            finally
            {
                if (!alreadyReadable)
                {
                    importer.isReadable = false;
                    importer.SaveAndReimport();
                }
            }

            var data = new SerializedObject(stapler);
            var model = data.FindProperty("model");
            var leverRef = model.FindPropertyRelative("<Lever>k__BackingField");
            var muzzleRef = model.FindPropertyRelative("<Muzzle>k__BackingField");
            var oldLever = (Transform)leverRef.objectReferenceValue;
            var oldVisual = oldLever.parent;
            if (oldVisual.parent != stapler.transform)
                throw new InvalidOperationException("Unexpected existing stapler hierarchy.");

            body = SaveMesh(body, true);
            handle = SaveMesh(handle, false);
            var visual = Group("Imported cardboard staple gun", stapler.transform, Vector3.zero);
            Part("Stapler body from FBX", visual, body, material);
            var lever = Group("Stapler squeeze hinge", visual, hinge);
            Part("Stapler lever from FBX", lever, handle, material);

            var outlet = Group("Staple emergence point", visual,
                new Vector3(0f, body.bounds.min.y - .006f, body.bounds.max.z - .036f));
            outlet.localRotation = Quaternion.Euler(90f, 0f, 0f);

            leverRef.objectReferenceValue = lever;
            muzzleRef.objectReferenceValue = outlet;
            model.FindPropertyRelative("openLeverAngle").floatValue = 0f;
            model.FindPropertyRelative("closedLeverAngle").floatValue = -47f;
            var hitbox = (BoxCollider)data.FindProperty("hitbox").objectReferenceValue;
            hitbox.center = displayBounds.center;
            hitbox.size = displayBounds.size + new Vector3(.012f, 0f, .013f);
            data.ApplyModifiedPropertiesWithoutUndo();
            Object.DestroyImmediate(oldVisual.gameObject);
        }

        static Transform Group(string name, Transform parent, Vector3 position)
        {
            var node = new GameObject(name).transform;
            node.gameObject.layer = parent.gameObject.layer;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        static void Part(string name, Transform parent, Mesh mesh, Material material)
        {
            var node = Group(name, parent, Vector3.zero).gameObject;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            CardboardSurface.Configure(renderer);
        }

        static Mesh SaveMesh(Mesh mesh, bool mainMesh)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(StaplerMeshes);
            var existing = mainMesh ? AssetDatabase.LoadMainAssetAtPath(StaplerMeshes) as Mesh :
                assets.OfType<Mesh>().FirstOrDefault(candidate => candidate.name == mesh.name);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            if (assets.Length == 0) AssetDatabase.CreateAsset(mesh, StaplerMeshes);
            else AssetDatabase.AddObjectToAsset(mesh, StaplerMeshes);
            return mesh;
        }

        static void Split(Mesh mesh, out Mesh body, out Mesh handle, out Bounds displayBounds, out Vector3 hinge)
        {
            if (mesh.subMeshCount != 1) throw new InvalidOperationException("Unexpected stapler mesh layout.");
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uv = mesh.uv;
            var triangles = mesh.triangles;
            var axes = Enumerable.Range(0, 3).OrderBy(axis => mesh.bounds.size[axis]).ToArray();
            int tall = axes[1], longAxis = axes[2];
            float height = mesh.bounds.size[tall], length = mesh.bounds.size[longAxis];

            // The broad flat sole spans the length. The fixed nose is taller than the back of the frame.
            bool up = Span(vertices.Where(v => v[tall] < mesh.bounds.min[tall] + height * .035f), longAxis) >
                Span(vertices.Where(v => v[tall] > mesh.bounds.max[tall] - height * .035f), longAxis);
            float HeightOf(Vector3 v) => up ? v[tall] : -v[tall];
            bool forward = vertices.Where(v => v[longAxis] > mesh.bounds.max[longAxis] - length * .04f).Max(HeightOf) >
                vertices.Where(v => v[longAxis] < mesh.bounds.min[longAxis] + length * .04f).Max(HeightOf);
            var y = Axis(tall) * (up ? 1f : -1f);
            var z = Axis(longAxis) * (forward ? 1f : -1f);
            var x = Vector3.Cross(y, z);
            Vector3 Orient(Vector3 v) => new Vector3(Vector3.Dot(x, v), Vector3.Dot(y, v), Vector3.Dot(z, v));
            var oriented = Array.ConvertAll(vertices, Orient);
            var orientedNormals = Array.ConvertAll(normals, Orient);
            var bounds = GetBounds(oriented);
            Vector3 origin = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            float scale = StaplerLength / bounds.size.z;
            var positions = Array.ConvertAll(oriented, point => (point - origin) * scale + new Vector3(0f, StaplerBottom, .019f));
            displayBounds = GetBounds(positions);

            // The raised lever is narrower than the molded frame. Its seam triangles share vertices with the frame.
            bool IsLever(int i) => Mathf.Abs(oriented[i].x - bounds.center.x) < bounds.size.x * .34f &&
                oriented[i].y > bounds.min.y + bounds.size.y * .53f;
            var fixedPart = new PartMesh();
            var movablePart = new PartMesh();
            var bodyEdges = new HashSet<Edge>();
            var leverEdges = new HashSet<Edge>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                bool movable = IsLever(a) || IsLever(b) || IsLever(c);
                var part = movable ? movablePart : fixedPart;
                var edges = movable ? leverEdges : bodyEdges;
                foreach (int index in new[] { a, b, c }) part.Add(positions[index], orientedNormals[index], uv[index]);
                edges.Add(new Edge(positions[a], positions[b]));
                edges.Add(new Edge(positions[b], positions[c]));
                edges.Add(new Edge(positions[c], positions[a]));
            }
            var boundary = leverEdges.Intersect(bodyEdges).SelectMany(edge => new[] { edge.a, edge.b }).Distinct().ToArray();
            float centerX = displayBounds.center.x;
            var left = boundary.Where(point => point.x < centerX).OrderBy(point => point.y).ToArray();
            var right = boundary.Where(point => point.x >= centerX).OrderBy(point => point.y).ToArray();
            if (left.Length != 3 || right.Length != 3)
                throw new InvalidOperationException("Expected a single six-vertex seam in the stapler FBX.");
            hinge = Vector3.Lerp((left[1] + right[1]) * .5f, (left[2] + right[2]) * .5f, .70f);
            for (int i = 0; i + 1 < left.Length; i++)
            {
                fixedPart.Cap(left[i], right[i], right[i + 1], left[i + 1], -1f);
                movablePart.Cap(left[i], right[i], right[i + 1], left[i + 1], 1f);
            }

            body = fixedPart.Build("Imported stapler body", Vector3.zero);
            handle = movablePart.Build("Imported stapler lever", hinge);
            Debug.Log($"Stapler FBX separated into {body.vertexCount} body and {handle.vertexCount} lever vertices.");
        }

        static Vector3 Axis(int index)
        {
            var axis = Vector3.zero;
            axis[index] = 1f;
            return axis;
        }

        static float Span(IEnumerable<Vector3> points, int axis)
        {
            var values = points.Select(point => point[axis]).ToArray();
            return values.Max() - values.Min();
        }

        static Bounds GetBounds(Vector3[] points)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            return bounds;
        }

        readonly struct Edge : IEquatable<Edge>
        {
            public readonly Vector3 a, b;
            public Edge(Vector3 a, Vector3 b) { this.a = a; this.b = b; }
            public bool Equals(Edge edge) => a.Equals(edge.a) && b.Equals(edge.b) || a.Equals(edge.b) && b.Equals(edge.a);
            public override bool Equals(object obj) => obj is Edge edge && Equals(edge);
            public override int GetHashCode() => a.GetHashCode() ^ b.GetHashCode();
        }

        sealed class PartMesh
        {
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();

            public void Add(Vector3 point, Vector3 normal, Vector2 texcoord)
            {
                points.Add(point);
                normals.Add(normal);
                uv.Add(texcoord);
            }

            public void Cap(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float facing)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (normal.z * facing < 0f)
                {
                    (b, d) = (d, b);
                    normal = -normal;
                }

                // Reuse a strip of the author's corrugated edge atlas on the newly exposed cut.
                Vector2 lowerLeft = new Vector2(.31f, .80f), lowerRight = new Vector2(.42f, .80f);
                Vector2 upperRight = new Vector2(.42f, .86f), upperLeft = new Vector2(.31f, .86f);
                Add(a, normal, lowerLeft);
                Add(b, normal, lowerRight);
                Add(c, normal, upperRight);
                Add(a, normal, lowerLeft);
                Add(c, normal, upperRight);
                Add(d, normal, upperLeft);
            }

            public Mesh Build(string name, Vector3 pivot)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points.Select(point => point - pivot).ToArray());
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(Enumerable.Range(0, points.Count).ToArray(), 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
