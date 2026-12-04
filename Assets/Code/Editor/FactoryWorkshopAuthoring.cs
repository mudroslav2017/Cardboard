using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Cardboard
{
    public static class FactoryWorkshopAuthoring
    {
        const string ScenePath = "Assets/Scenes/FactoryShift.unity";
        const string Generated = "Assets/Game_Assets/Generated/";
        const string ProductionMaterials = Generated + "Workshop Production Surfaces.mat";
        const string TireMaterial = Generated + "Forklift Tire Contact.physicMaterial";

        public static void BakeBatch()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            Bake(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save " + ScenePath);
        }

        [MenuItem("Cardboard/Bake workshop objects into scene")]
        static void BakeOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Open FactoryShift in Edit Mode.");
            Bake(scene);
        }

        static void Bake(Scene scene)
        {
            var production = Find<FactoryProductionLine>(scene);
            production.BakeSceneObjects();
            SaveProductionMaterials(production);

            var stapler = Find<FactoryStapler>(scene);
            stapler.BakeSceneObjects();
            SaveMeshes(stapler, "Stapler Geometry.asset");

            var yard = Find<FactoryTackYard>(scene);
            yard.BakeSceneObjects();
            SaveMeshes(yard, "Tack Geometry.asset");

            var forklift = Find<FactoryForklift>(scene);
            forklift.BakeSceneObjects();
            var tire = forklift.GetComponents<SphereCollider>().First().sharedMaterial;
            if (!EditorUtility.IsPersistent(tire))
            {
                var saved = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(TireMaterial);
                if (!saved) AssetDatabase.CreateAsset(tire, TireMaterial);
                else
                {
                    foreach (var contact in forklift.GetComponents<SphereCollider>())
                        contact.sharedMaterial = saved;
                    Object.DestroyImmediate(tire);
                }
            }

            BakeKitchen(Find<FactoryKitchen>(scene));
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        internal static void BakeKitchen(FactoryKitchen kitchen)
        {
            kitchen.BakeSceneObjects();
            SaveMeshes(kitchen, "Kitchen Tool Geometry.asset");
        }

        static T Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        static void SaveMeshes(Component root, string filename)
        {
            var path = Generated + filename;
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            var colliders = root.GetComponentsInChildren<MeshCollider>(true);
            var pending = filters.Select(filter => filter.sharedMesh)
                .Concat(colliders.Select(collider => collider.sharedMesh))
                .Where(mesh => mesh && !EditorUtility.IsPersistent(mesh)).Distinct();

            var existing = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToDictionary(mesh => mesh.name);
            foreach (var mesh in pending.ToArray())
            {
                if (existing.TryGetValue(mesh.name, out var saved))
                {
                    foreach (var filter in filters)
                        if (filter.sharedMesh == mesh) filter.sharedMesh = saved;
                    foreach (var collider in colliders)
                        if (collider.sharedMesh == mesh) collider.sharedMesh = saved;
                    Object.DestroyImmediate(mesh);
                    continue;
                }
                if (existing.Count == 0) AssetDatabase.CreateAsset(mesh, path);
                else AssetDatabase.AddObjectToAsset(mesh, path);
                existing.TryAdd(mesh.name, mesh);
            }
        }

        static void SaveProductionMaterials(FactoryProductionLine production)
        {
            int colorId = Shader.PropertyToID("_BaseColor");
            int tilingId = Shader.PropertyToID("_BaseMap_ST");
            var properties = new MaterialPropertyBlock();
            var variants = new Dictionary<(Material, Color, Vector4), Material>();
            bool hasAsset = AssetDatabase.LoadMainAssetAtPath(ProductionMaterials);
            foreach (var renderer in production.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.GetPropertyBlock(properties);
                if (!properties.HasColor(colorId) || !properties.HasVector(tilingId)) continue;

                var key = (renderer.sharedMaterial, properties.GetColor(colorId), properties.GetVector(tilingId));
                if (!variants.TryGetValue(key, out var material))
                {
                    material = new Material(key.Item1) { name = renderer.name + " Grid" };
                    material.SetColor(colorId, key.Item2);
                    var tiling = key.Item3;
                    material.SetTextureScale("_BaseMap", new Vector2(tiling.x, tiling.y));
                    material.SetTextureOffset("_BaseMap", new Vector2(tiling.z, tiling.w));
                    if (!hasAsset)
                    {
                        AssetDatabase.CreateAsset(material, ProductionMaterials);
                        hasAsset = true;
                    }
                    else AssetDatabase.AddObjectToAsset(material, ProductionMaterials);
                    variants.Add(key, material);
                }
                renderer.sharedMaterial = material;
                renderer.SetPropertyBlock(null);
            }
        }
    }
}
