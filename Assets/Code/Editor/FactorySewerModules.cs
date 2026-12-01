using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Cardboard.Editor
{
    internal static class FactorySewerModules
    {
        internal const string AssetFolder = "Assets/Game_Assets/Cardboard/Sewer/";
        internal const string ModelPath = AssetFolder + "Sewerage_pipemodules.fbx";
        internal const string LayoutName = "Modular sewer";
        internal const string HatchId = "pipe_trapdoor_2x2.8m";
        internal const string LadderId = "ladder";
        internal const int EnvironmentLayer = 8;
        internal const uint LightLayer = 1u << 3;
        internal const int Small = 20;
        internal const int Large = 28;

        internal sealed class Definition
        {
            public readonly string Id;
            public readonly string Label;
            public readonly string Group;
            public readonly Port[] Ports;
            public readonly bool SupportsDen;
            public readonly Vector3 Hub;

            public Definition(string id, string label, string group, Vector3 hub, bool supportsDen, params Port[] ports)
            {
                Id = id;
                Label = label;
                Group = group;
                Hub = hub;
                SupportsDen = supportsDen;
                Ports = ports;
            }
        }

        internal readonly struct Port
        {
            public readonly int Profile;
            public readonly Vector3 LocalPosition;
            public readonly Vector3 Outward;

            public Port(int profile, Vector3 localPosition, Vector3 outward)
            {
                Profile = profile;
                LocalPosition = localPosition;
                Outward = outward;
            }

            public string ProfileLabel => Profile == Small ? "2 м" : "2,8 м";
        }

        internal readonly struct Socket
        {
            public readonly FactorySewerModule Module;
            public readonly int Index;
            public readonly Port Port;
            public Vector3 Position => Module.transform.TransformPoint(Port.LocalPosition);
            public Vector3 Outward => Module.transform.TransformDirection(Port.Outward);

            public Socket(FactorySewerModule module, int index, Port port)
            {
                Module = module;
                Index = index;
                Port = port;
            }
        }

        internal static readonly Definition[] Catalog =
        {
            Straight("pipe_2x2m", "Прямая 2 м", Small, 2, .6409f),
            Straight("pipe_3x2m", "Прямая 3 м", Small, 3, .6409f),
            Straight("pipe_4x2m", "Прямая 4 м", Small, 4, .6409f),
            Straight("pipe_2x2.8m", "Прямая 2 м", Large, 2, .8852f),
            Straight("pipe_3x2.8m", "Прямая 3 м", Large, 3, .8868f),
            Straight("pipe_4x2.8m", "Прямая 4 м", Large, 4, .8868f),
            new Definition("pipe_joint_turn_2.4x2m", "Поворот 90° · 2 м", "Повороты", Point(1.75f, 1.15f), false,
                At(Small, 0, .6409f, Vector3.right), At(Small, 2.205f, 2.86f, Vector3.back)),
            new Definition("pipe_joint_turn_4x2.8m", "Поворот 90° · 2,8 м", "Повороты", Point(1.78f, 1.43f), false,
                At(Large, 0, .9123f, Vector3.right, .3070f), At(Large, 2.2705f, 3.4868f, Vector3.back, .3070f)),
            new Definition("pipe_joint_fork_2m", "Развилка · 2 м", "Развилки и переходы", Point(2.15f, .6733f), false,
                At(Small, 0, .6733f, Vector3.right, .2945f), At(Small, 2.26f, -1.53f, Vector3.forward, .3000f),
                At(Small, 2.26f, 2.875f, Vector3.back, .3000f)),
            new Definition("pipe_joint_2.8to2_3x2.8-2m", "Боковой переход · 2,8 ↔ 2 м", "Развилки и переходы",
                Point(1.5f, .912f), false,
                At(Large, 0, .912f, Vector3.right, .2532f), At(Large, 3, .912f, Vector3.left, .2532f),
                At(Small, 1.5f, 4.6926f, Vector3.back, .2682f)),
            Straight("pipe_innerpipe_2x2.8m", "С внутренней трубой", Large, 2, .8852f, "Спецсекции", false),
            Straight("pipe_innerpipes_2x2.8m", "С внутренними трубами", Large, 2, .8852f, "Спецсекции", false),
            Straight("pipe_endofinnerpipe_2x2.8m", "Конец внутренней трубы", Large, 2, .8852f, "Спецсекции", false),
            Straight(HatchId, "Секция с люком", Large, 2, .8852f, "Спецсекции", false),
            new Definition(LadderId, "Лестница для секции с люком", "Спецсекции", Vector3.zero, false)
        };

        static Dictionary<string, MeshFilter> models;
        static readonly Dictionary<string, Definition> Definitions = Catalog.ToDictionary(module => module.Id);

        static Definition Straight(string id, string label, int profile, float length, float center,
            string group = null, bool supportsDen = true)
        {
            float floor = profile == Large && length == 2 ? .1100f : .1082f;
            return new Definition(id, label, group ?? (profile == Small ? "Трубы · 2 м" : "Трубы · 2,8 м"),
                Point(length / 2, center, floor), supportsDen,
                At(profile, 0, center, Vector3.right, floor), At(profile, length, center, Vector3.left, floor));
        }

        // The imported FBX turns source X/Y into negative Unity X/Z.
        static Vector3 Point(float x, float transverse, float height = .20f) => new Vector3(-x, height, -transverse);

        static Port At(int profile, float x, float transverse, Vector3 outward, float height = .1082f) =>
            new Port(profile, Point(x, transverse, height), outward);

        internal static Definition Get(string id) =>
            !string.IsNullOrEmpty(id) && Definitions.TryGetValue(id, out var definition) ? definition : null;

        internal static Transform FindLayout(Transform sewer) => sewer ? sewer.Find(LayoutName) : null;

        internal static Transform FactorySewer(Scene scene) => scene.GetRootGameObjects()
            .Select(root => root.GetComponentInChildren<CardboardFactoryGame>(true))
            .Where(game => game)
            .Select(game => game.transform.Find(FactorySewerBuilder.RootName))
            .FirstOrDefault(sewer => sewer);

        internal static Transform CreateLayout(Scene scene, Transform sewer, bool registerUndo)
        {
            var root = new GameObject(LayoutName);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetParent(sewer, false);
            if (registerUndo) Undo.RegisterCreatedObjectUndo(root, "Создать сеть труб");
            return root.transform;
        }

        internal static MeshFilter Model(Definition definition)
        {
            if (models == null)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
                if (!model) throw new InvalidOperationException("Не найден FBX модулей канализации.");
                models = model.GetComponentsInChildren<MeshFilter>(true).ToDictionary(part => part.name);
            }
            if (!models.TryGetValue("Sewerage_" + definition.Id, out var filter) || !filter)
                throw new InvalidOperationException("В FBX отсутствует модель " + definition.Id);
            return filter;
        }

        internal static Matrix4x4 MeshMatrix(Definition definition, Pose pose)
        {
            var model = Model(definition).transform;
            return Matrix4x4.TRS(pose.position, pose.rotation * model.rotation, model.lossyScale);
        }

        internal static FactorySewerModule Create(Transform layout, Definition definition, Pose pose, bool registerUndo)
        {
            var model = Model(definition);
            var root = new GameObject(ObjectNames.NicifyVariableName(definition.Id));
            root.transform.SetParent(layout, false);
            root.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var module = root.AddComponent<FactorySewerModule>();
            module.moduleId = definition.Id;

            var visual = new GameObject("FBX mesh") { layer = EnvironmentLayer };
            visual.transform.SetParent(root.transform, false);
            visual.transform.localRotation = model.transform.rotation;
            visual.transform.localScale = model.transform.lossyScale;
            visual.AddComponent<MeshFilter>().sharedMesh = model.sharedMesh;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetFolder +
                (definition.Id == LadderId ? "Sewer Iron.mat" : "Sewer Stone.mat"));
            renderer.renderingLayerMask = LightLayer;
            visual.AddComponent<MeshCollider>().sharedMesh = model.sharedMesh;
            if (registerUndo) Undo.RegisterCreatedObjectUndo(root, "Поставить модуль канализации");
            return module;
        }

        internal static void AddLamp(FactorySewerModule module, Vector3 localPoint, bool registerUndo)
        {
            var lamp = new GameObject("Service lamp");
            lamp.transform.SetParent(module.transform, false);
            lamp.transform.localPosition = localPoint;
            var source = lamp.AddComponent<Light>();
            source.type = LightType.Point;
            source.range = 5.3f;
            source.intensity = 4;
            source.color = new Color(.83f, .90f, 1f);
            source.GetUniversalAdditionalLightData().renderingLayers = LightLayer;
            if (registerUndo) Undo.RegisterCreatedObjectUndo(lamp, "Добавить светильник");
        }

        internal static Socket[] Sockets(Transform layout) => layout.GetComponentsInChildren<FactorySewerModule>()
            .SelectMany(module => PortsOf(module)).ToArray();

        internal static IEnumerable<Socket> PortsOf(FactorySewerModule module)
        {
            var definition = Get(module.moduleId);
            return definition == null ? Array.Empty<Socket>() :
                definition.Ports.Select((port, index) => new Socket(module, index, port));
        }

        internal static bool Matches(Socket first, Socket second) => first.Module != second.Module &&
            first.Port.Profile == second.Port.Profile && (first.Position - second.Position).sqrMagnitude <= .035f * .035f &&
            Vector3.Dot(first.Outward, second.Outward) < -.999f;

        internal static Pose Attach(Socket socket, Port entry)
        {
            var rotation = Quaternion.LookRotation(-socket.Outward, Vector3.up) *
                Quaternion.Inverse(Quaternion.LookRotation(entry.Outward, Vector3.up));
            return new Pose(socket.Position - rotation * entry.LocalPosition, rotation);
        }

        internal static Pose LadderPose(FactorySewerModule hatch)
        {
            return new Pose(hatch.transform.TransformPoint(new Vector3(-1, .11f, -1.67f)), hatch.transform.rotation);
        }
    }
}
