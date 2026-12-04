using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Cardboard.Editor.FactorySewerModules;

namespace Cardboard.Editor
{
    public static class FactorySewerMigration
    {
        const string FactoryScene = "Assets/Scenes/FactoryShift.unity";

        public static void InstallBatch()
        {
            var scene = EditorSceneManager.OpenScene(FactoryScene);
            Install(scene);
            FactorySewerModularVerification.Verify(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save the modular sewer in FactoryShift.");
        }

        internal static void Install(Scene scene)
        {
            var sewer = FactorySewer(scene);
            if (!sewer) throw new InvalidOperationException("Откройте сцену FactoryShift с бета-канализацией.");
            if (FindLayout(sewer)) throw new InvalidOperationException("В FactoryShift уже есть сеть модулей.");
            foreach (var definition in Catalog.Where(definition => definition.Location == null)) ModelParts(definition);

            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Заменить канализацию модульной сетью");
            try
            {
                var tiles = sewer.Find("Tunnel tiles");
                var lights = sewer.Find("Lamps and route markers");
                if (tiles) Undo.DestroyObjectImmediate(tiles.gameObject);
                if (lights) Undo.DestroyObjectImmediate(lights.gameObject);
                var layout = CreateLayout(scene, sewer, true);
                BuildInitialLayout(layout);
                Refresh(sewer, layout);
                Undo.CollapseUndoOperations(undo);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static void BuildInitialLayout(Transform layout)
        {
            var first = Create(layout, Get("pipe_4x2.8m"), new Pose(new Vector3(-28, -16.4f, -.8f),
                Quaternion.Euler(0, 180, 0)), true);
            Undo.RecordObject(first, "Назначить вход A");
            first.hatchA = 0;
            int denIndex = 0;
            MarkDen(first);

            var main = first;
            foreach (string id in new[] { "pipe_3x2.8m", "pipe_4x2.8m", "pipe_4x2.8m", "pipe_3x2.8m" })
                main = Append(main, 1, id);
            main = Append(main, 1, "pipe_joint_turn_4x2.8m");
            main = Append(main, 1, "pipe_4x2.8m");
            main = Append(main, 1, "pipe_3x2.8m");
            main = Append(main, 1, "pipe_joint_turn_4x2.8m", 1);
            main = Append(main, 0, "pipe_4x2.8m");

            var junction = Append(main, 1, "pipe_joint_2.8to2_3x2.8-2m");
            main = junction;
            foreach (string id in new[] { "pipe_4x2.8m", HatchId, "pipe_3x2.8m", "pipe_4x2.8m", "pipe_3x2.8m" })
                main = Append(main, 1, id);
            Undo.RecordObject(main, "Назначить вход B");
            main.hatchB = 1;

            var branch = Append(junction, 2, "pipe_3x2m");
            branch = Append(branch, 1, "pipe_joint_turn_2.4x2m");
            branch = Append(branch, 1, "pipe_4x2m");
            Append(branch, 1, "pipe_3x2m");

            void MarkDen(FactorySewerModule module)
            {
                Undo.RecordObject(module, "Назначить нору");
                module.ratDen = denIndex++ % 2 == 0 ? FactorySewerModule.DenSide.Left : FactorySewerModule.DenSide.Right;
            }

            FactorySewerModule Append(FactorySewerModule existing, int socket, string id, int entry = 0)
            {
                var definition = Get(id);
                var target = PortsOf(existing).Single(port => port.Index == socket);
                if (target.Port.Profile != definition.Ports[entry].Profile)
                    throw new InvalidOperationException("Incompatible modules in the initial sewer layout.");
                var module = Create(layout, definition, Attach(target, definition.Ports[entry], layout), true);
                if (definition.SupportsDen) MarkDen(module);
                return module;
            }
        }

        internal static void UpdateRatHunt(Transform sewer, Transform layout)
        {
            if (!sewer || !layout || layout.parent != sewer || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Откройте модульную канализацию FactoryShift в режиме редактирования.");
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Обновить канализацию и маршруты крыс");
            try
            {
                Refresh(sewer, layout);
                Undo.CollapseUndoOperations(undo);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static void Refresh(Transform sewer, Transform layout)
        {
            var hunt = sewer.GetComponentInParent<CardboardFactoryGame>()?.ratHunt;
            var maintenance = sewer.Find("Maintenance hatches");
            if (!hunt || !maintenance)
                throw new InvalidOperationException("В FactoryShift должны быть настроены охота и входы из цеха.");

            foreach (var module in layout.GetComponentsInChildren<FactorySewerModule>())
            {
                foreach (var closure in module.transform.Cast<Transform>().Where(child =>
                    child.name.StartsWith("End wall ", StringComparison.Ordinal)).ToArray())
                    Undo.DestroyObjectImmediate(closure.gameObject);
            }

            var routes = new FactorySewerRoutes(layout);
            var firstAccess = HatchSocket(routes, maintenance, true, out bool bindFirst);
            var secondAccess = HatchSocket(routes, maintenance, false, out bool bindSecond);
            if (firstAccess.Module == secondAccess.Module && firstAccess.Index == secondAccess.Index)
                throw new InvalidOperationException("У люков A и B должны быть разные торцы.");
            var placements = routes.PlaceRats(firstAccess, secondAccess);
            if (bindFirst) BindAccess(maintenance, "A", firstAccess, routes.Landing(firstAccess));
            if (bindSecond) BindAccess(maintenance, "B", secondAccess, routes.Landing(secondAccess));
            FactoryRatHuntBuilder.ReplaceTargets(hunt, placements);

            foreach (var socket in routes.Sockets.Where(socket => !routes.Sockets.Any(other => Matches(socket, other))))
                AddEndWall(socket);

            foreach (var module in layout.GetComponentsInChildren<FactorySewerModule>())
            {
                var definition = Get(module.moduleId);
                if (definition == null || definition.Ports.Length == 0 || module.transform.Find("Service lamp")) continue;
                float height = definition.Ports[0].Profile == Small ? 1.76f : 2.47f;
                if (definition.Location != null) height += definition.Hub.y;
                AddLamp(module, new Vector3(definition.Hub.x, height, definition.Hub.z), true);
            }
            EditorSceneManager.MarkSceneDirty(sewer.gameObject.scene);
        }

        const float HatchLandingLift = .16f;

        static Socket HatchSocket(FactorySewerRoutes routes, Transform maintenance, bool first, out bool bind)
        {
            var sockets = routes.Sockets;
            var candidates = sockets.Where(socket => socket.Index == (first ? socket.Module.hatchA : socket.Module.hatchB)).ToArray();
            string label = first ? "A" : "B";
            bind = candidates.Length == 1;
            if (candidates.Length == 0)
            {
                // An existing hatch can remain at its landing when a tunnel extends beyond its old end.
                var landing = maintenance.Find(label + " • sewer landing");
                if (landing)
                {
                    Vector3 floor = landing.position - Vector3.up * HatchLandingLift;
                    var previousSockets = sockets.Where(socket => (routes.Landing(socket) - floor).sqrMagnitude < .0025f).ToArray();
                    if (previousSockets.Length == 1) return previousSockets[0];
                }
            }
            if (!bind)
                throw new InvalidOperationException("Назначьте один свободный торец для входа " + label + ".");
            var socket = candidates[0];
            if (sockets.Any(other => Matches(socket, other)))
                throw new InvalidOperationException("Вход " + label + " должен оканчиваться свободным торцом.");
            return socket;
        }

        static void BindAccess(Transform maintenance, string label, Socket socket, Vector3 landingPosition)
        {
            var landing = maintenance.Find(label + " • sewer landing");
            var climb = maintenance.Find(label + " • climb to workshop");
            if (!landing || !climb) throw new InvalidOperationException("В сцене отсутствует вход " + label + ".");
            Undo.RecordObjects(new UnityEngine.Object[] { landing, climb }, "Привязать вход " + label);
            float scale = UniformScale(socket.Module.transform);
            landing.SetPositionAndRotation(landingPosition + Vector3.up * HatchLandingLift, Quaternion.LookRotation(-socket.Outward));
            climb.SetPositionAndRotation(socket.Position + (-socket.Outward * .24f + Vector3.up * 1.38f) * scale,
                Quaternion.LookRotation(socket.Outward));
            climb.localScale = Vector3.one * (scale / UniformScale(maintenance));
        }

        internal static string EndWallName(int index) => "End wall " + index;

        static void AddEndWall(Socket socket)
        {
            bool small = socket.Port.Profile == Small;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = EndWallName(socket.Index);
            wall.layer = EnvironmentLayer;
            wall.transform.SetParent(socket.Module.transform, false);
            var offset = (socket.Outward * .07f + Vector3.up * (small ? .90f : 1.33f)) * UniformScale(socket.Module.transform);
            wall.transform.SetPositionAndRotation(socket.Position + offset,
                Quaternion.LookRotation(socket.Outward));
            wall.transform.localScale = new Vector3(small ? 2.24f : 3.10f, small ? 2.10f : 2.92f, .20f);
            var renderer = wall.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetFolder + "Sewer Iron.mat");
            renderer.renderingLayerMask = LightLayer;
            Undo.RegisterCreatedObjectUndo(wall, "Закрыть свободный торец");
        }
    }
}
