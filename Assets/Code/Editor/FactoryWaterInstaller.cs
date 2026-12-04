using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Cardboard.Editor
{
    public static class FactoryWaterInstaller
    {
        const string ScenePath = "Assets/Scenes/FactoryShift.unity";
        const string AssetPath = "Assets/Game_Assets/Generated/Water Workshop Tools.asset";

        public static void InstallBatch()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            Install(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Failed to save FactoryShift.");
        }

        [MenuItem("Cardboard/Install water tools in scene")]
        static void InstallOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Open FactoryShift in Edit Mode.");
            Install(SceneManager.GetActiveScene());
        }

        static void Install(Scene scene)
        {
            var game = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CardboardFactoryGame>(true)).Single();
            var existing = game.GetComponentInChildren<FactoryWaterRack>(true);
            if (existing)
            {
                LightBench(existing.transform.Find("Bucket, cordless dryer and stand"));
                BindSoakedShader(game);
                EditorSceneManager.MarkSceneDirty(scene);
                return;
            }

            var body = Material("Machine red cardboard", game.gearPaper, new Color(.83f, .29f, .16f));
            var paper = Material("Kraft folded edges", game.gearPaper, new Color(.94f, .75f, .48f));
            var trim = Material("Blackened corrugation", game.gearPaper, new Color(.32f, .22f, .17f));
            var metal = Material("Pale blue bucket paper", game.gearPaper, new Color(.39f, .67f, .69f));
            var liquid = Material("Water in the bucket", game.gearPaper, new Color(.22f, .64f, .77f));
            liquid.SetTexture("_BaseMap", null);
            liquid.SetFloat("_Smoothness", .72f);
            var effects = new Material(Shader.Find("Cardboard/Workshop Fluid Sprite")) { name = "Water and dryer particles" };
            Store(effects);
            var profile = BucketMesh();
            Store(profile);

            var rack = Node("Water and drying station", game.craneJob.transform, new Vector3(8.44f, .15f, -.77f));
            var setup = rack.gameObject.AddComponent<FactoryWaterRack>();
            var tools = Node("Bucket, cordless dryer and stand", rack, Vector3.zero);
            LightBench(tools);
            Box("Folded cardboard equipment table", tools, new Vector3(0, .76f, 0), new Vector3(1.64f, .10f, .82f), paper, true);
            Box("Corrugated front edge", tools, new Vector3(0, .67f, -.398f), new Vector3(1.62f, .09f, .025f), trim);
            foreach (float x in new[] { -.72f, .72f })
                foreach (float z in new[] { -.33f, .33f })
                    Box("Folded table leg", tools, new Vector3(x, .35f, z), new Vector3(.10f, .71f, .10f), paper, true);

            var bucket = Tool("Tapered bucket full of water", tools, new Vector3(-.44f, .81f, 0), .78f,
                new Vector3(0, .21f, 0), new Vector3(.47f, .43f, .47f), "E - TAKE WATER BUCKET");
            var wall = Node("Hollow tapered bucket", bucket.transform, Vector3.zero);
            wall.gameObject.AddComponent<MeshFilter>().sharedMesh = profile;
            var shell = wall.gameObject.AddComponent<MeshRenderer>();
            shell.sharedMaterial = metal;
            CardboardSurface.Configure(shell);
            var grip = Node("Folded carry handle", bucket.transform, new Vector3(0, .225f, 0));
            for (int i = 0; i < 10; i++)
            {
                Vector3 a = HandlePoint(i), b = HandlePoint(i + 1);
                var strip = Box("Handle segment", grip, (a + b) * .5f,
                    new Vector3(.035f, Vector3.Distance(a, b) + .008f, .032f), trim);
                strip.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            }
            Box("Handle wrap", grip, Vector3.up * .22f, new Vector3(.15f, .044f, .048f), paper);
            var level = Round("Water surface", bucket.transform, new Vector3(0, .327f, 0), new Vector3(.408f, .008f, .408f), liquid);
            var mouth = Node("Pouring lip", bucket.transform, new Vector3(-.13f, .39f, .20f));
            var stream = Particles("Water stream drops", bucket.transform, effects, new Color(.32f, .72f, .90f, .90f), .98f, true);
            var splash = Particles("Splash droplets", bucket.transform, effects, new Color(.49f, .80f, .96f, .78f), .74f, false);
            SetTool(bucket, FactoryWaterTool.Kind.Bucket, mouth, level, stream, splash, null);

            var dryer = Tool("Cordless cardboard hair dryer", tools, new Vector3(.42f, 1.09f, -.07f), .66f,
                new Vector3(0, -.09f, -.025f), new Vector3(.29f, .36f, .58f), "E - TAKE HAIR DRYER");
            dryer.transform.localRotation = Quaternion.Euler(0, -26f, 0);
            Tube("Rolled cardboard fan housing", dryer.transform, new Vector3(0, .026f, -.083f), .152f, .305f, body);
            Tube("Nozzle barrel", dryer.transform, new Vector3(0, .026f, .140f), .102f, .247f, body);
            Tube("Dark nozzle edge", dryer.transform, new Vector3(0, .026f, .267f), .095f, .026f, paper);
            Tube("Recessed air aperture", dryer.transform, new Vector3(0, .026f, .278f), .076f, .013f, trim);
            Tube("Rear intake ring", dryer.transform, new Vector3(0, .026f, -.245f), .127f, .042f, trim);
            for (int i = -2; i <= 2; i++)
                Box("Guard across rear intake", dryer.transform, new Vector3(i * .037f, .026f, -.269f),
                    new Vector3(.014f, .18f - Mathf.Abs(i) * .021f, .012f), paper);
            var handle = Box("Slanted grip", dryer.transform, new Vector3(0, -.143f, -.11f), new Vector3(.112f, .236f, .128f), body);
            handle.localRotation = Quaternion.Euler(17f, 0, 0);
            Box("Bottom battery pack", dryer.transform, new Vector3(0, -.238f, -.15f), new Vector3(.15f, .077f, .176f), trim);
            Box("Air trigger", dryer.transform, new Vector3(0, -.099f, -.039f), new Vector3(.055f, .051f, .031f), paper);
            var jet = Node("Dryer airflow outlet", dryer.transform, new Vector3(0, .026f, .299f));
            var air = Particles("Dryer airflow streaks", dryer.transform, effects, new Color(.73f, .89f, .95f, .36f), 0f, true);
            var sound = dryer.gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.loop = true;
            sound.volume = .35f;
            sound.spatialBlend = .75f;
            sound.minDistance = .45f;
            sound.maxDistance = 11f;
            SetTool(dryer, FactoryWaterTool.Kind.Dryer, jet, null, air, null, sound);

            var rackData = new SerializedObject(setup);
            Link(rackData, "tools", tools.gameObject);
            Link(rackData, "bucket", bucket);
            Link(rackData, "dryer", dryer);
            rackData.ApplyModifiedPropertiesWithoutUndo();
            var gameData = new SerializedObject(game);
            Link(gameData, "waterRack", setup);
            gameData.ApplyModifiedPropertiesWithoutUndo();

            foreach (var runner in game.crowd.runners)
                if (runner && runner.GetComponent<CharacterController>() && !runner.GetComponent<FactorySoakedCardboard>())
                    runner.gameObject.AddComponent<FactorySoakedCardboard>();

            var worker = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game_Assets/Generated/CardboardRunner.prefab"), tools);
            worker.name = "Cardboard worker at the water station";
            worker.transform.SetLocalPositionAndRotation(new Vector3(-2.20f, 0f, 1.65f), Quaternion.Euler(0f, 120f, 0f));
            var attendant = worker.GetComponent<CardboardRunner>();
            attendant.isPlayer = false;
            if (!worker.TryGetComponent<FactoryWorkerImpact>(out _)) worker.AddComponent<FactoryWorkerImpact>();
            var fold = worker.AddComponent<FactorySoakedCardboard>();
            var workerData = new SerializedObject(fold);
            workerData.FindProperty("stationWorker").boolValue = true;
            workerData.ApplyModifiedPropertiesWithoutUndo();

            BindSoakedShader(game);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void LightBench(Transform tools)
        {
            if (tools.Find("Water station work light")) return;
            var light = Node("Water station work light", tools, new Vector3(.26f, 2.65f, -1.02f)).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .92f, .79f);
            light.intensity = 4.1f;
            light.range = 5.2f;
        }

        static void BindSoakedShader(CardboardFactoryGame game)
        {
            var shader = Shader.Find("Cardboard/Soaked Sheet");
            if (!shader) throw new InvalidOperationException("The soaked cardboard shader is missing.");
            foreach (var sheet in game.GetComponentsInChildren<FactorySoakedCardboard>(true))
            {
                var data = new SerializedObject(sheet);
                Link(data, "soakedShader", shader);
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static Vector3 HandlePoint(int i)
        {
            float angle = Mathf.PI * i / 10f;
            return new Vector3(Mathf.Cos(angle) * .222f, .22f * Mathf.Sin(angle), .015f);
        }

        static Material Material(string name, Material source, Color tint)
        {
            var material = new Material(source) { name = name };
            material.SetColor("_BaseColor", tint);
            Store(material);
            return material;
        }

        static void Store(Object asset)
        {
            if (AssetDatabase.LoadMainAssetAtPath(AssetPath)) AssetDatabase.AddObjectToAsset(asset, AssetPath);
            else AssetDatabase.CreateAsset(asset, AssetPath);
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        static Transform Primitive(string name, PrimitiveType shape, Transform parent, Vector3 position,
            Vector3 scale, Material material, bool solid = false)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            CardboardSurface.Configure(renderer);
            if (!solid) Object.DestroyImmediate(part.GetComponent<Collider>());
            return part.transform;
        }

        static Transform Box(string name, Transform parent, Vector3 position, Vector3 scale, Material material, bool solid = false) =>
            Primitive(name, PrimitiveType.Cube, parent, position, scale, material, solid);

        static Transform Round(string name, Transform parent, Vector3 position, Vector3 scale, Material material) =>
            Primitive(name, PrimitiveType.Cylinder, parent, position, scale, material);

        static void Tube(string name, Transform parent, Vector3 position, float radius, float length, Material material)
        {
            var tube = Round(name, parent, position, new Vector3(radius * 2f, length * .5f, radius * 2f), material);
            tube.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        static FactoryWaterTool Tool(string name, Transform parent, Vector3 position, float mass, Vector3 center, Vector3 size, string prompt)
        {
            var node = Node(name, parent, position);
            var collider = node.gameObject.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
            var tool = node.gameObject.AddComponent<FactoryWaterTool>();
            var rb = node.GetComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = .14f;
            rb.angularDamping = .32f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var target = node.GetComponent<FactoryInteractable>();
            target.action = FactoryAction.WaterTool;
            target.prompt = prompt;
            return tool;
        }

        static void SetTool(FactoryWaterTool tool, FactoryWaterTool.Kind kind, Transform outlet, Transform fill,
            ParticleSystem spray, ParticleSystem splash, AudioSource motor)
        {
            var data = new SerializedObject(tool);
            data.FindProperty("kind").enumValueIndex = (int)kind;
            Link(data, "outlet", outlet);
            Link(data, "fillSurface", fill);
            Link(data, "spray", spray);
            Link(data, "splashes", splash);
            Link(data, "motor", motor);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Link(SerializedObject obj, string property, Object target) =>
            obj.FindProperty(property).objectReferenceValue = target;

        static ParticleSystem Particles(string name, Transform parent, Material material, Color tint, float gravity, bool stretch)
        {
            var node = Node(name, parent, Vector3.zero);
            var system = node.gameObject.AddComponent<ParticleSystem>();
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = 320;
            main.startColor = tint;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(.94f, 0f), new GradientAlphaKey(.88f, .55f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.velocityScale = .11f;
            renderer.lengthScale = 1.3f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        static Mesh BucketMesh()
        {
            const int sides = 28;
            var profile = new[]
            {
                new Vector2(.001f, .011f), new Vector2(.166f, .011f), new Vector2(.178f, .028f),
                new Vector2(.231f, .372f), new Vector2(.232f, .395f), new Vector2(.213f, .395f),
                new Vector2(.212f, .369f), new Vector2(.157f, .037f), new Vector2(.001f, .037f)
            };
            var points = new Vector3[profile.Length * (sides + 1)];
            var uv = new Vector2[points.Length];
            var triangles = new int[(profile.Length - 1) * sides * 6];
            int t = 0;
            for (int ring = 0; ring < profile.Length; ring++)
                for (int i = 0; i <= sides; i++)
                {
                    int vertex = ring * (sides + 1) + i;
                    float angle = i * Mathf.PI * 2f / sides;
                    points[vertex] = new Vector3(Mathf.Sin(angle) * profile[ring].x, profile[ring].y, Mathf.Cos(angle) * profile[ring].x);
                    uv[vertex] = new Vector2(i / (float)sides, profile[ring].y / .40f);
                    if (i == sides || ring == profile.Length - 1) continue;
                    int upper = vertex + sides + 1;
                    triangles[t++] = vertex;
                    triangles[t++] = vertex + 1;
                    triangles[t++] = upper;
                    triangles[t++] = vertex + 1;
                    triangles[t++] = upper + 1;
                    triangles[t++] = upper;
                }

            var mesh = new Mesh { name = "Hollow folded bucket", vertices = points, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
