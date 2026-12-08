using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using static Cardboard.CardboardArt;

namespace Cardboard.Editor
{
    public static class FactoryRatHuntBuilder
    {
        const string Folder = "Assets/Game_Assets/Cardboard/Sewer/RatHunt/";
        const string Palette = Folder + "Rat Hunt Props.asset";
        const string RootName = "Kitchen rat hunt";
        const int Environment = 1 << 8;
        const uint SewerLight = FactoryPropModels.SewerLight;
        static readonly string[] PipeTiles =
        {
            "01.02", "01.03", "01.04", "01.06", "02.03", "02.06", "03.02",
            "03.05", "03.07", "04.02", "04.04", "04.06", "05.04", "05.07"
        };
        static readonly Vector3[] Walls = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        internal readonly struct Placement
        {
            public readonly Vector3 Mouth, Inward, Den, Forage, Waste;
            public readonly FactoryRatTarget.Route[] Routes;
            public readonly float PipeScale;

            public Placement(Vector3 mouth, Vector3 inward, Vector3 den, Vector3 forage, Vector3 waste,
                FactoryRatTarget.Route[] routes = null, float pipeScale = 1f)
            {
                Mouth = mouth;
                Inward = inward;
                Den = den;
                Forage = forage;
                Waste = waste;
                Routes = routes;
                PipeScale = pipeScale;
            }
        }

        [MenuItem("Cardboard/Install kitchen rat hunt")]
        public static void InstallCurrent()
        {
            var game = Object.FindAnyObjectByType<CardboardFactoryGame>();
            var sewer = game ? game.transform.Find(FactorySewerBuilder.RootName) : null;
            if (!sewer || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Open FactoryShift with its sewer in Edit Mode.");
            var modular = FactorySewerModules.FindLayout(sewer);
            if (modular)
            {
                FactorySewerMigration.UpdateRatHunt(sewer, modular);
                return;
            }
            Install(sewer);
        }

        public static void InstallBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/FactoryShift.unity");
            InstallCurrent();
            EditorSceneManager.SaveScene(scene);
        }

        internal static void Install(Transform sewer)
        {
            var game = sewer.GetComponentInParent<CardboardFactoryGame>();
            var camera = game.GetComponentInChildren<CardboardCamera>().transform;
            var old = sewer.Find(RootName);
            if (old) Object.DestroyImmediate(old.gameObject);
            old = camera.Find(RootName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var hunt = Group(RootName, sewer, Vector3.zero).gameObject.AddComponent<FactoryRatHunt>();
            hunt.game = game;
            game.ratHunt = hunt;
            var props = new Props();
            hunt.targets = BuildPipes(hunt.transform, LegacyPlacements(sewer), props);
            FactoryRatRoamingBuilder.Bake(hunt);
            BuildEquipment(hunt, Group(RootName, camera, Vector3.zero), props);
            hunt.ResetHunt();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        }

        static IReadOnlyList<Placement> LegacyPlacements(Transform sewer)
        {
            var tiles = sewer.Find("Tunnel tiles").Cast<Transform>().ToDictionary(tile => tile.name.Substring(0, 5));
            float floor = sewer.Find("Maintenance hatches/A • sewer landing").position.y - .18f;
            var placements = new List<Placement>();
            Physics.SyncTransforms();
            for (int i = 0; i < PipeTiles.Length; i++)
            {
                Vector3 center = tiles[PipeTiles[i]].position;
                center.y = floor;
                if (!TryFindPipe(center, i, out var mouth, out var inward, out var forage, out var waste))
                    throw new InvalidOperationException("No clear floor for rat pipe in sewer tile " + PipeTiles[i]);
                placements.Add(new Placement(mouth, inward, mouth - inward * .43f, forage, waste));
            }
            return placements;
        }

        internal static void ReplaceTargets(FactoryRatHunt hunt, IReadOnlyList<Placement> placements)
        {
            const string generatedName = "Modular rat dens";
            var oldGroup = hunt.transform.Find(generatedName);
            var group = Group("New rat dens", hunt.transform, Vector3.zero);
            FactoryRatTarget[] targets;
            try
            {
                targets = BuildPipes(group, placements, new Props(reuseExisting: true));
                foreach (var target in targets) target.ResetTarget();
            }
            catch
            {
                Object.DestroyImmediate(group.gameObject);
                throw;
            }

            var oldObjects = hunt.transform.Cast<Transform>()
                .Where(child => child.name.StartsWith("Rat pipe ", StringComparison.Ordinal))
                .Select(child => child.gameObject)
                .Concat(hunt.targets.Where(target => target && target.transform.parent == hunt.transform)
                    .Select(target => target.gameObject)).Distinct().ToArray();
            Undo.RegisterCompleteObjectUndo(hunt, "Обновить охоту");
            if (oldGroup) Undo.DestroyObjectImmediate(oldGroup.gameObject);
            foreach (var old in oldObjects) Undo.DestroyObjectImmediate(old);
            group.name = generatedName;
            Undo.RegisterCreatedObjectUndo(group.gameObject, "Обновить норы");
            hunt.targets = targets;
        }

        static FactoryRatTarget[] BuildPipes(Transform root, IReadOnlyList<Placement> placements, Props props)
        {
            var targets = new List<FactoryRatTarget>();
            for (int i = 0; i < placements.Count; i++)
            {
                var placement = placements[i];
                Vector3 mouth = placement.Mouth, inward = placement.Inward, waste = placement.Waste;
                var pipe = Group("Rat pipe " + (i + 1), root, mouth);
                pipe.rotation = Quaternion.LookRotation(inward);
                pipe.localScale = Vector3.one * placement.PipeScale;
                FactoryPropModels.Pipe(pipe, i);
                var rear = Primitive("Dark pipe interior", pipe, PrimitiveType.Cylinder, new Vector3(0, .33f, -.50f),
                    new Vector3(.71f, .014f, .71f), props.shadow, SewerLight);
                rear.localRotation = Quaternion.Euler(90, 0, 0);
                Primitive("Pipe marker lens", pipe, PrimitiveType.Cube, new Vector3(0, .91f, -.41f),
                    new Vector3(.20f, .095f, .13f), props.lens, SewerLight);
                var light = Group("Pipe marker lamp", pipe, new Vector3(0, .86f, -.07f)).gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1, .78f, .49f);
                light.range = 3.8f * placement.PipeScale;
                light.intensity = 2.1f * placement.PipeScale * placement.PipeScale;
                light.GetUniversalAdditionalLightData().renderingLayers = SewerLight;

                var rat = Target(root, "Live rat", FactoryRatFood.LiveRat, mouth, new Vector3(.36f, .30f, .71f));
                rat.den = placement.Den;
                rat.mouth = mouth;
                rat.forage = placement.Forage;
                rat.roamRoutes = placement.Routes;
                rat.firstEmergence = .22f + i % 4 * .35f;
                rat.ratModel = Group("Scurry pivot", rat.transform, Vector3.zero);
                Rat(rat.ratModel, Vector3.zero, 1.98f, Quaternion.identity, props, false);
                targets.Add(rat);

                if (i % 2 == 0)
                {
                    var spoiled = Target(root, "Rotten rat", FactoryRatFood.RottenRat, waste, new Vector3(.40f, .23f, .71f));
                    spoiled.transform.rotation = Quaternion.LookRotation(inward) * Quaternion.Euler(0, 37 + i * 17, 0);
                    Rat(spoiled.transform, new Vector3(0, -.035f, 0), 1.98f, Quaternion.Euler(0, 0, 103), props, true);
                    Primitive("Mold on flank", spoiled.transform, PrimitiveType.Sphere, new Vector3(.055f, .092f, -.04f),
                        new Vector3(.105f, .047f, .14f), props.mold, SewerLight);
                    targets.Add(spoiled);
                }
                else
                {
                    var droppings = Target(root, "Droppings", FactoryRatFood.Droppings, waste, new Vector3(.33f, .20f, .44f));
                    FactoryPropModels.Droppings(droppings.transform, placement.Forage - waste);
                    targets.Add(droppings);
                }
            }
            return targets.ToArray();
        }

        static bool TryFindPipe(Vector3 center, int index, out Vector3 mouth, out Vector3 inward,
            out Vector3 forage, out Vector3 waste)
        {
            for (int i = 0; i < Walls.Length; i++)
            {
                Vector3 wall = Walls[(i + index) % Walls.Length];
                inward = -wall;
                Vector3 tangent = Vector3.Cross(Vector3.up, inward);
                foreach (float offset in new[] { 0f, 2.3f, -2.3f })
                {
                    Vector3 rayStart = center + tangent * offset + Vector3.up * .45f;
                    if (!Physics.Raycast(rayStart, wall, out var boundary, 8.1f, Environment, QueryTriggerInteraction.Ignore) ||
                        boundary.distance < 2.6f || Vector3.Dot(boundary.normal, inward) < .9f)
                        continue;
                    if (!FloorAt(boundary.point + inward * .85f, out mouth) ||
                        Mathf.Abs(mouth.y - center.y) > .16f) continue;
                    foreach (int side in new[] { 1, -1 })
                    {
                        Vector3 bank = inward * 1.2f + tangent * (2.25f * side);
                        if (FloorAt(mouth + bank, out forage) &&
                            FloorAt(mouth + inward * 1.4f - tangent * (1.35f * side), out waste) &&
                            ClearBank(mouth, forage) && ClearBank(mouth, waste) &&
                            FloorAt(mouth - inward * .46f, out var den) && Mathf.Abs(den.y - mouth.y) < .055f)
                            return true;
                    }
                }
            }
            mouth = inward = forage = waste = default;
            return false;
        }

        internal static bool FloorAt(Vector3 point, out Vector3 floor)
        {
            bool hit = Physics.Raycast(point + Vector3.up * .48f, Vector3.down, out var ray, 1.15f, Environment,
                QueryTriggerInteraction.Ignore);
            floor = ray.point + Vector3.up * .012f;
            return hit && ray.normal.y > .9f;
        }

        static bool ClearBank(Vector3 start, Vector3 end)
        {
            Vector3 lift = Vector3.up * .12f;
            if (Physics.Linecast(start + lift, end + lift, Environment, QueryTriggerInteraction.Ignore)) return false;
            for (int i = 1; i <= 5; i++)
            {
                Vector3 step = Vector3.Lerp(start, end, i / 5f);
                if (!FloorAt(step, out var floor) || Mathf.Abs(start.y - floor.y) > .055f) return false;
            }
            return true;
        }

        static FactoryRatTarget Target(Transform parent, string name, FactoryRatFood food, Vector3 point, Vector3 size)
        {
            var target = Group(name, parent, point);
            var hit = target.gameObject.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.center = Vector3.up * size.y * .5f;
            hit.size = size;
            Action(target, FactoryAction.RatFood, "E - GRAB");
            var collectable = target.gameObject.AddComponent<FactoryRatTarget>();
            collectable.food = food;
            return collectable;
        }

        static void BuildEquipment(FactoryRatHunt hunt, Transform view, Props props)
        {
            hunt.grabber = Group("Claw grabber", view, new Vector3(.41f, -.346f, .54f));
            FactoryPropModels.Grabber(hunt);

            hunt.basket = Group("Mesh basket", view, new Vector3(-.41f, -.327f, .76f));
            hunt.basket.localRotation = Quaternion.Euler(-23, -8, -5);
            FactoryPropModels.Basket(hunt.basket);
            hunt.basketContents = new GameObject[3];
            for (int i = 0; i < hunt.basketContents.Length; i++)
            {
                var rat = Rat(hunt.basket, new Vector3(-.092f + i * .09f, -.018f + i * .017f, .028f - i * .023f),
                    .65f, Quaternion.Euler(2, 69 + i * 120, 12), props, false, true);
                hunt.basketContents[i] = rat.gameObject;
            }
        }

        static Transform Rat(Transform parent, Vector3 position, float scale, Quaternion rotation, Props props, bool spoiled, bool view = false)
        {
            var holder = Group("Rat model", parent, position);
            holder.localRotation = rotation;
            holder.localScale = Vector3.one * scale;
            var model = Object.Instantiate(props.rat, holder, false);
            model.transform.localPosition += new Vector3(0, .035f, -.043f);
            var renderer = model.GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterials = spoiled ? new[] { props.mold, props.spoiled } : new[] { props.tail, props.fur };
            renderer.renderingLayerMask = view ? FactoryPropModels.FirstPersonLight : SewerLight;
            if (view) ViewRenderer(renderer);
            return holder;
        }

        static void Action(Transform root, FactoryAction action, string prompt)
        {
            var interactable = root.gameObject.AddComponent<FactoryInteractable>();
            interactable.action = action;
            interactable.prompt = prompt;
        }

        static Transform Primitive(string name, Transform parent, PrimitiveType shape, Vector3 position, Vector3 scale,
            Material material, uint lights = 1)
        {
            var piece = GameObject.CreatePrimitive(shape).transform;
            piece.name = name;
            piece.SetParent(parent, false);
            piece.localPosition = position;
            piece.localScale = scale;
            Object.DestroyImmediate(piece.GetComponent<Collider>());
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderingLayerMask = lights;
            return piece;
        }

        static void ViewRenderer(MeshRenderer renderer)
        {
            renderer.gameObject.layer = CardboardMarkerHand.HandLayer;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
        }

        sealed class Props
        {
            readonly bool reuseExisting;
            public readonly GameObject rat = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Ratv2.fbx");
            public readonly Material shadow, lens, tail, fur, mold, spoiled;

            public Props(bool reuseExisting = false)
            {
                this.reuseExisting = reuseExisting;
                if (!rat) throw new InvalidOperationException("Ratv2.fbx is required.");
                shadow = Lit("Pipe interior", "17201F", "080B0A", 0);
                lens = Lit("Amber marker lens", "D8B158", "FFD177", .2f);
                tail = Lit("Rat tail", "CB8C77", "8A5D50", .1f);
                fur = Lit("Rat fur", "BBB0AE", "6B6360", .05f);
                mold = Lit("Mold", "BAC66B", "93974F", .08f);
                spoiled = Lit("Spoiled fur", "8A9277", "596148", .05f);
            }

            T Save<T>(T item, string name) where T : Object
            {
                item.name = name;
                var main = AssetDatabase.LoadMainAssetAtPath(Palette);
                var old = main ? AssetDatabase.LoadAllAssetsAtPath(Palette).OfType<T>().FirstOrDefault(asset => asset.name == name) : null;
                if (old)
                {
                    if (!reuseExisting)
                    {
                        EditorUtility.CopySerialized(item, old);
                        EditorUtility.SetDirty(old);
                    }
                    Object.DestroyImmediate(item);
                    return old;
                }
                if (reuseExisting)
                {
                    Object.DestroyImmediate(item);
                    throw new InvalidOperationException("Rat Hunt Props is missing " + name);
                }
                if (main) AssetDatabase.AddObjectToAsset(item, Palette);
                else AssetDatabase.CreateAsset(item, Palette);
                return item;
            }

            Material Lit(string name, string color, string emission, float smoothness)
            {
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetColor("_BaseColor", Hex(color));
                material.SetColor("_EmissionColor", Hex(emission) * .56f);
                material.SetFloat("_Smoothness", smoothness);
                material.EnableKeyword("_EMISSION");
                return Save(material, name);
            }
        }
    }
}
