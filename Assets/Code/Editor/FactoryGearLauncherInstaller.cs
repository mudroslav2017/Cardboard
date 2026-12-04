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
    public static class FactoryGearLauncherInstaller
    {
        const string ScenePath = "Assets/Scenes/FactoryShift.unity";
        const string AssetPath = "Assets/Game_Assets/Generated/Workshop Gear Launcher.asset";
        const string DebrisName = "Workshop sawdust and beige trail";

        public static void InstallBatch()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            Install(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Failed to save FactoryShift.");
        }

        [MenuItem("Cardboard/Install or refresh gear launcher in scene")]
        static void InstallOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Open FactoryShift in Edit Mode.");
            Install(scene);
        }

        static void Install(Scene scene)
        {
            var game = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CardboardFactoryGame>(true)).Single();
            var stationEffects = game.station ? game.station.machiningEffects : null;
            var sourceShavings = stationEffects ? stationEffects.shavings : null;
            if (sourceShavings == null || sourceShavings.Length == 0 || sourceShavings.Any(system => !system))
                throw new InvalidOperationException("The player workstation is missing its authored cardboard shavings.");
            var white = FactoryEquipmentAppearance.GetGrid();
            var debris = DebrisMaterial();
            var existing = game.GetComponentInChildren<FactoryGearLauncher>(true);
            if (existing)
            {
                UpdateAppearance(existing, white, debris, sourceShavings);
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene);
                return;
            }

            var beams = Cardboard("Folded honey cardboard", game.gearPaper, new Color(.97f, .78f, .48f));
            var shell = Cardboard("Warm red cardboard shell", game.gearPaper, new Color(.70f, .30f, .15f));
            var trim = Cardboard("Dark pressed corrugation", game.gearPaper, new Color(.36f, .24f, .15f));
            var shot = FactoryProductionPiece.CreateLauncherGear();
            Keep(shot);
            var vignette = Vignette();
            Keep(vignette);

            var station = Node("Gear launcher station", game.craneJob.transform, new Vector3(7.2f, .15f, -3.76f));
            Box("Cardboard equipment case", station, new Vector3(0, .30f, 0), new Vector3(.94f, .60f, .99f), beams, true);
            Box("Lidded stand top", station, new Vector3(0, .61f, 0), new Vector3(1f, .075f, 1.05f), trim, true);
            for (int side = -1; side <= 1; side += 2)
                Box("Packing strip", station, new Vector3(side * .32f, .30f, -.499f), new Vector3(.075f, .48f, .016f), shell);

            var root = Node("Cardboard gear launcher", station, new Vector3(0f, .875f, -.05f));
            root.localRotation = Quaternion.Euler(0, -26f, 0);
            var launcher = root.gameObject.AddComponent<FactoryGearLauncher>();
            var rigidbody = root.GetComponent<Rigidbody>();
            rigidbody.mass = 1.55f;
            rigidbody.linearDamping = .14f;
            rigidbody.angularDamping = .40f;
            rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            SetHitbox(root.GetComponent<BoxCollider>());
            var interaction = root.GetComponent<FactoryInteractable>();
            interaction.action = FactoryAction.GearLauncher;
            interaction.prompt = "E - TAKE GEAR LAUNCHER";

            var housing = Node("Folding cardboard receiver and open launch rail", root, Vector3.zero);
            Box("Main folded receiver", housing, new Vector3(0f, -.068f, -.17f), new Vector3(.36f, .23f, .50f), white);
            Box("Receiver underfold", housing, new Vector3(0f, -.176f, -.14f), new Vector3(.394f, .065f, .49f), white);
            Box("Open rail floor", housing, new Vector3(0f, .073f, .25f), new Vector3(.35f, .055f, .88f), white);
            Box("Cardboard feed throat", housing, new Vector3(-.06f, .10f, -.09f), new Vector3(.42f, .045f, .25f), white);
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Long folded rail", housing, new Vector3(side * .157f, .12f, .27f), new Vector3(.054f, .073f, .86f), white);
                Box("Contact strip", housing, new Vector3(side * .129f, .13f, .28f), new Vector3(.012f, .030f, .83f), white);
                for (int i = 0; i < 5; i++)
                    Box("Rail cross brace", housing, new Vector3(side * .184f, .085f, -.09f + i * .169f),
                        new Vector3(.065f, .10f, .035f), white);
                Beam("Angled corrugated frame", housing, new Vector3(side * .183f, -.17f, .28f),
                    new Vector3(side * .18f, .095f, .58f), .052f, white);
                Beam("Reinforced magazine skeleton", housing, new Vector3(side * .20f, -.165f, -.35f),
                    new Vector3(side * .18f, .09f, -.18f), .048f, white);
                Box("Rail tip", housing, new Vector3(side * .151f, .128f, .632f), new Vector3(.066f, .086f, .10f), white);
            }
            Box("Rear grip", housing, new Vector3(0f, -.225f, -.255f), new Vector3(.14f, .171f, .15f), white).localRotation
                = Quaternion.Euler(-22f, 0f, 0f);
            Box("Folded foregrip", housing, new Vector3(-.055f, -.145f, .22f), new Vector3(.14f, .13f, .15f), white);
            var rearRing = Round("Stamped side plate", housing, new Vector3(.192f, -.036f, -.16f),
                new Vector3(.148f, .018f, .148f), white);
            rearRing.localRotation = Quaternion.Euler(0, 0, 90);

            var magazine = Node("Removable left-side gear container", housing, new Vector3(-.30f, -.04f, -.09f));
            Box("Container underside", magazine, new Vector3(-.025f, -.146f, 0), new Vector3(.27f, .07f, .38f), white);
            Box("Outer container wall", magazine, new Vector3(-.15f, -.041f, 0), new Vector3(.035f, .23f, .38f), white);
            Box("Inner container wall", magazine, new Vector3(.106f, -.067f, 0), new Vector3(.030f, .166f, .38f), white);
            foreach (float end in new[] { -.18f, .18f })
                Box("Magazine folded end", magazine, new Vector3(-.024f, -.045f, end), new Vector3(.275f, .23f, .034f), white);
            Box("Pull grip for the reload", magazine, new Vector3(-.178f, -.016f, .01f), new Vector3(.057f, .077f, .19f), white);

            var stored = new GameObject[4];
            for (int i = 0; i < stored.Length; i++)
            {
                var gear = Gear("Visible gear in the container", magazine, new Vector3(-.027f, -.092f + i * .052f, 0), shot, white);
                gear.localRotation = Quaternion.Euler(90f, 0f, 16f * i);
                gear.localScale = Vector3.one * .72f;
                stored[i] = gear.gameObject;
            }

            var trayFeed = Node("Side feed position", housing, new Vector3(-.307f, .12f, -.09f));
            trayFeed.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var breech = Node("Gear seats on the open rail", housing, new Vector3(0f, .126f, -.105f));
            breech.localRotation = trayFeed.localRotation;
            var muzzle = Node("Gear leaves the rail", housing, new Vector3(0f, .126f, .70f));
            var feedGear = Gear("Gear feeding across the open rail", housing, trayFeed.localPosition, shot, white);
            feedGear.localRotation = trayFeed.localRotation;
            feedGear.gameObject.SetActive(false);

            var shavings = ConfigureShavings(housing, sourceShavings);
            var data = new SerializedObject(launcher);
            Link(data, "housing", housing); Link(data, "magazine", magazine); Link(data, "feedGear", feedGear);
            Link(data, "magazineFeed", trayFeed); Link(data, "breech", breech); Link(data, "muzzle", muzzle);
            Link(data, "roundMesh", shot); Link(data, "blockout", white);
            Link(data, "trailMaterial", debris); Link(data, "vignette", vignette);
            Assign(data, "loadedGears", stored);
            Assign(data, "shavings", shavings);
            data.ApplyModifiedPropertiesWithoutUndo();
            var factory = new SerializedObject(game);
            Link(factory, "gearLauncher", launcher);
            factory.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void UpdateAppearance(FactoryGearLauncher launcher, Material white, Material debris, ParticleSystem[] sourceShavings)
        {
            var data = new SerializedObject(launcher);
            var housing = (Transform)data.FindProperty("housing").objectReferenceValue;
            var magazine = (Transform)data.FindProperty("magazine").objectReferenceValue;
            var trayFeed = (Transform)data.FindProperty("magazineFeed").objectReferenceValue;
            var feedGear = (Transform)data.FindProperty("feedGear").objectReferenceValue;

            if (magazine.localPosition.x > 0f)
            {
                SetLocalX(magazine, -magazine.localPosition.x);
                foreach (Transform part in magazine) SetLocalX(part, -part.localPosition.x);
            }
            magazine.name = "Removable left-side gear container";
            SetLocalX(trayFeed, -Mathf.Abs(trayFeed.localPosition.x));
            feedGear.localPosition = trayFeed.localPosition;
            var throat = housing.Find("Cardboard feed throat");
            if (throat) SetLocalX(throat, -Mathf.Abs(throat.localPosition.x));
            foreach (Transform part in housing)
            {
                switch (part.name)
                {
                    case "Blue contact strip": part.name = "Contact strip"; break;
                    case "Blue rail tip": part.name = "Rail tip"; break;
                    case "Stamped blue side plate":
                        part.name = "Stamped side plate";
                        SetLocalX(part, Mathf.Abs(part.localPosition.x));
                        break;
                }
            }
            SetHitbox(launcher.GetComponent<BoxCollider>());
            foreach (var renderer in housing.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterials = Enumerable.Repeat(white, renderer.sharedMaterials.Length).ToArray();
            foreach (var line in housing.GetComponentsInChildren<LineRenderer>(true)) Object.DestroyImmediate(line.gameObject);

            var shavings = ConfigureShavings(housing, sourceShavings);
            data.Update();
            Link(data, "blockout", white);
            Link(data, "trailMaterial", debris);
            Assign(data, "shavings", shavings);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetLocalX(Transform part, float x)
        {
            var position = part.localPosition;
            position.x = x;
            part.localPosition = position;
        }

        static void SetHitbox(BoxCollider collider)
        {
            collider.center = new Vector3(-.13f, -.045f, .06f);
            collider.size = new Vector3(.78f, .36f, 1.13f);
        }

        static Material DebrisMaterial()
        {
            var shader = Shader.Find("Cardboard/Workshop Debris");
            if (!shader) throw new InvalidOperationException("Missing the workshop debris shader.");
            var material = AssetDatabase.LoadAllAssetsAtPath(AssetPath).OfType<Material>()
                .FirstOrDefault(asset => asset.name == DebrisName || asset.name == "Workshop blue electrical flash");
            if (!material)
            {
                material = new Material(shader) { name = DebrisName };
                Keep(material);
            }
            else
            {
                material.name = DebrisName;
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        static void Assign<T>(SerializedObject obj, string name, T[] references) where T : Object
        {
            var property = obj.FindProperty(name);
            property.arraySize = references.Length;
            for (int i = 0; i < references.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
        }

        static void Link(SerializedObject obj, string name, Object target) => obj.FindProperty(name).objectReferenceValue = target;

        static void Keep(Object asset)
        {
            if (AssetDatabase.LoadMainAssetAtPath(AssetPath)) AssetDatabase.AddObjectToAsset(asset, AssetPath);
            else AssetDatabase.CreateAsset(asset, AssetPath);
        }

        static Material Cardboard(string name, Material source, Color tint)
        {
            var material = new Material(source) { name = name, color = tint };
            Keep(material);
            return material;
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            var part = new GameObject(name).transform;
            part.SetParent(parent, false);
            part.localPosition = position;
            return part;
        }

        static Transform Primitive(string name, PrimitiveType shape, Transform parent, Vector3 position,
            Vector3 scale, Material material, bool solid = false)
        {
            var node = GameObject.CreatePrimitive(shape);
            node.name = name;
            node.transform.SetParent(parent, false);
            node.transform.localPosition = position;
            node.transform.localScale = scale;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            CardboardSurface.Configure(renderer);
            if (!solid) Object.DestroyImmediate(node.GetComponent<Collider>());
            return node.transform;
        }

        static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material material, bool solid = false) =>
            Primitive(name, PrimitiveType.Cube, parent, position, size, material, solid);

        static Transform Round(string name, Transform parent, Vector3 position, Vector3 size, Material material) =>
            Primitive(name, PrimitiveType.Cylinder, parent, position, size, material);

        static void Beam(string name, Transform parent, Vector3 a, Vector3 b, float width, Material material)
        {
            Vector3 delta = b - a;
            var part = Box(name, parent, (a + b) * .5f, new Vector3(width, delta.magnitude, width), material);
            part.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
        }

        static Transform Gear(string name, Transform parent, Vector3 position, Mesh mesh, Material material)
        {
            var gear = Node(name, parent, position);
            gear.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gear.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { material, material };
            CardboardSurface.Configure(renderer);
            return gear;
        }

        static ParticleSystem[] ConfigureShavings(Transform housing, ParticleSystem[] sources)
        {
            var systems = new ParticleSystem[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                string name = "Launcher " + source.name;
                var node = housing.Find(name);
                if (!node && i == 0) node = housing.Find("Sawdust from the launch rail");
                if (!node) node = Node(name, housing, Vector3.zero);
                node.name = name;
                if (!node.TryGetComponent(out ParticleSystem system)) system = node.gameObject.AddComponent<ParticleSystem>();
                ConfigureShaving(system, source);
                systems[i] = system;
            }
            return systems;
        }

        static void ConfigureShaving(ParticleSystem sys, ParticleSystem source)
        {
            sys.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sys.main;
            main.playOnAwake = false;
            main.startSize3D = false;
            main.startRotation3D = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = .92f;
            main.maxParticles = 96;
            main.startColor = Color.white;
            var emission = sys.emission;
            emission.enabled = false;
            var shape = sys.shape;
            shape.enabled = false;
            var color = sys.colorOverLifetime;
            color.enabled = false;
            var size = sys.sizeOverLifetime;
            size.enabled = source.sizeOverLifetime.enabled;
            size.size = source.sizeOverLifetime.size;
            var tumble = sys.rotationOverLifetime;
            tumble.enabled = true;
            tumble.separateAxes = true;
            tumble.x = new ParticleSystem.MinMaxCurve(-5f, 5f);
            tumble.y = new ParticleSystem.MinMaxCurve(-7f, 7f);
            tumble.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            var renderer = sys.GetComponent<ParticleSystemRenderer>();
            var original = source.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = original.mesh;
            renderer.enableGPUInstancing = original.enableGPUInstancing;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var streams = new List<ParticleSystemVertexStream>();
            original.GetActiveVertexStreams(streams);
            renderer.SetActiveVertexStreams(streams);
        }

        static Texture2D Vignette()
        {
            const int size = 96;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Soft blue discharge vignette", wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 pos = (new Vector2(x, y) + Vector2.one * .5f) * (2f / size) - Vector2.one;
                float alpha = Mathf.SmoothStep(0f, .84f, Mathf.InverseLerp(.58f, 1.3f, pos.magnitude));
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }
    }
}
