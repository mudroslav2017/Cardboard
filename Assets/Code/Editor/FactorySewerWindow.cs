using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static Cardboard.Editor.FactorySewerModules;

namespace Cardboard.Editor
{
    public sealed class FactorySewerWindow : EditorWindow
    {
        enum ToolMode { Select, Place, Remove }

        static readonly string[] ToolLabels = { "Выбор", "Размещение", "Удаление" };
        static readonly Color SmallColor = new Color(.30f, .82f, 1f);
        static readonly Color LargeColor = new Color(.64f, 1f, .52f);
        static readonly Color UnavailableColor = new Color(1f, .43f, .30f);
        const float PickRadius = 21f;

        [SerializeField] Transform layout;
        [SerializeField] int selected;
        [SerializeField] int entry;
        [SerializeField] float startHeight = -16.2f;
        [SerializeField] float startYaw;
        Vector2 scroll;
        ToolMode mode;
        Material ghost;
        SceneView hoverView;
        FactorySewerModule hoveredModule;
        string status;
        MessageType statusType;
        int group;

        Definition Part => Catalog[Mathf.Clamp(selected, 0, Catalog.Length - 1)];
        Transform FactoryRoot => FactorySewer(SceneManager.GetActiveScene());

        [MenuItem("Cardboard/Sewer Builder")]
        public static void Open()
        {
            var window = GetWindow<FactorySewerWindow>("Канализация");
            window.minSize = new Vector2(300, 385);
        }

        void OnEnable()
        {
            SceneView.duringSceneGui += DrawScene;
            Selection.selectionChanged += Repaint;
            Undo.undoRedoPerformed += RepaintAll;
        }

        void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScene;
            Selection.selectionChanged -= Repaint;
            Undo.undoRedoPerformed -= RepaintAll;
            if (ghost) DestroyImmediate(ghost);
            SceneView.RepaintAll();
        }

        void RepaintAll()
        {
            Repaint();
            SceneView.RepaintAll();
        }

        void FindLayout()
        {
            var scene = SceneManager.GetActiveScene();
            if (layout && layout.gameObject.scene == scene) return;
            layout = FactorySewerModules.FindLayout(FactoryRoot) ??
                scene.GetRootGameObjects().FirstOrDefault(root => root.name == LayoutName)?.transform;
        }

        void OnGUI()
        {
            FindLayout();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                EditorGUI.BeginChangeCheck();
                SetMode((ToolMode)GUILayout.Toolbar((int)mode, ToolLabels));
                using (new EditorGUI.DisabledScope(!layout))
                {
                    if (GUILayout.Button("Показать сеть")) FrameLayout();
                }
                if (layout && GUILayout.Button("Изолировать трубы в Scene View"))
                {
                    SceneVisibilityManager.instance.Isolate(new[] { layout.gameObject }, true);
                    FrameLayout();
                }
                if (SceneVisibilityManager.instance.IsCurrentStageIsolated() && GUILayout.Button("Выйти из изоляции"))
                    SceneVisibilityManager.instance.ExitIsolation();

                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    HandleDeleteKey(Event.current);
                var selection = RemovalTargets(layout, Selection.gameObjects);
                if (mode == ToolMode.Remove || selection.Length > 0)
                {
                    using (new EditorGUI.DisabledScope(selection.Length == 0))
                    {
                        string label = selection.Length > 0 ? $"Удалить выбранное ({selection.Length})" : "Удалить выбранное";
                        if (GUILayout.Button(label)) Delete(selection);
                    }
                }
                if (mode == ToolMode.Remove)
                    EditorGUILayout.HelpBox("Наведите на модуль и кликните. Esc возвращает режим выбора.", MessageType.None);

                scroll = EditorGUILayout.BeginScrollView(scroll);
                if (!layout && FactoryRoot && FactoryRoot.Find("Tunnel tiles") &&
                    GUILayout.Button("Заменить бету стартовой сетью"))
                {
                    Run(() =>
                    {
                        FactorySewerMigration.Install(SceneManager.GetActiveScene());
                        FindLayout();
                        FrameLayout();
                        return "Стартовая сеть установлена.";
                    });
                }
                DrawSelection();
                DrawRatControls();
                if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, statusType);
                if (mode != ToolMode.Remove) DrawPalette();
                EditorGUILayout.EndScrollView();
                if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            }
        }

        void SetMode(ToolMode next)
        {
            if (mode == next) return;
            mode = next;
            hoverView = null;
            hoveredModule = null;
            RepaintAll();
        }

        void DrawPalette()
        {
            string[] groups = new[] { "Все модули" }.Concat(Catalog.Select(definition => definition.Group).Distinct()).ToArray();
            group = EditorGUILayout.Popup("Каталог", group, groups);
            foreach (var category in Catalog.GroupBy(definition => definition.Group))
            {
                if (group > 0 && category.Key != groups[group]) continue;
                EditorGUILayout.LabelField(category.Key, EditorStyles.boldLabel);
                foreach (var definition in category)
                {
                    int index = Array.IndexOf(Catalog, definition);
                    if (GUILayout.Toggle(selected == index && mode == ToolMode.Place, definition.Label, "Button") &&
                        (index != selected || mode != ToolMode.Place))
                    {
                        selected = index;
                        entry = 0;
                        SetMode(ToolMode.Place);
                        status = null;
                    }
                }
            }
            if (Part.Ports.Length > 0)
            {
                entry = Mathf.Clamp(entry, 0, Part.Ports.Length - 1);
                if (Part.Ports.Length == 1)
                    EditorGUILayout.LabelField("Вход локации", Part.Ports[0].ProfileLabel);
                else
                    entry = EditorGUILayout.Popup("Торец детали", entry, Part.Ports.Select((port, index) =>
                        (index + 1) + " · " + port.ProfileLabel).ToArray());
            }
            if (!layout || layout.childCount == 0)
            {
                startHeight = EditorGUILayout.FloatField("Высота первого модуля", startHeight);
                startYaw = EditorGUILayout.FloatField("Поворот первого модуля", startYaw);
            }
            if (mode == ToolMode.Place)
            {
                string hint = Part.Id == LadderId ? "Наведите на установленную секцию с люком." :
                    layout && layout.childCount > 0 ? "Наведите на свободный торец. R меняет торец детали, Esc завершает размещение." :
                    "Кликните в сцене, чтобы поставить первый модуль.";
                EditorGUILayout.HelpBox(hint, MessageType.None);
            }
        }

        void DrawSelection()
        {
            var module = ModuleOf(layout, Selection.activeGameObject);
            if (!module) return;
            var definition = Get(module.moduleId);
            if (definition == null) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Выбранная секция", definition.Label);
            if (definition.SupportsDen)
            {
                var den = (FactorySewerModule.DenSide)EditorGUILayout.Popup("Нора крысы", (int)module.ratDen,
                    new[] { "Без норы", "Слева", "Справа" });
                if (den != module.ratDen)
                {
                    Undo.RecordObject(module, "Изменить нору крысы");
                    module.ratDen = den;
                    SetStatus("Нора обновлена. Пересоберите маршруты крыс.", MessageType.Info);
                }
            }
            if (layout.parent != FactoryRoot || !FactoryRoot) return;
            var sockets = Sockets(layout);
            foreach (var socket in PortsOf(module))
            {
                if (sockets.Any(other => Matches(socket, other))) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"Торец {socket.Index + 1} · {socket.Port.ProfileLabel}");
                    using (new EditorGUI.DisabledScope(module.hatchA == socket.Index))
                        if (GUILayout.Button(module.hatchA == socket.Index ? "Вход A ✓" : "Вход A"))
                            BindHatch(socket, true);
                    using (new EditorGUI.DisabledScope(module.hatchB == socket.Index))
                        if (GUILayout.Button(module.hatchB == socket.Index ? "Вход B ✓" : "Вход B"))
                            BindHatch(socket, false);
                }
            }
        }

        void BindHatch(Socket socket, bool first)
        {
            var modules = layout.GetComponentsInChildren<FactorySewerModule>();
            Undo.RecordObjects(modules, "Переназначить вход канализации");
            foreach (var module in modules)
            {
                int port = module == socket.Module ? socket.Index : -1;
                if (first) module.hatchA = port;
                else module.hatchB = port;
            }
            SetStatus("Торец назначен. Обновите входы и маршруты крыс.", MessageType.Info);
        }

        void DrawRatControls()
        {
            if (!layout || layout.parent != FactoryRoot || !FactoryRoot) return;
            EditorGUILayout.Space();
            int dens = layout.GetComponentsInChildren<FactorySewerModule>().Count(module =>
                module.ratDen != FactorySewerModule.DenSide.None);
            EditorGUILayout.LabelField("Отмечено нор", dens.ToString());
            if (GUILayout.Button("Обновить входы и маршруты крыс")) Run(() =>
            {
                FactorySewerMigration.UpdateRatHunt(FactoryRoot, layout);
                return "Входы и маршруты крыс обновлены.";
            });
        }

        void FrameLayout()
        {
            var renderers = layout.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0 || !SceneView.lastActiveSceneView) return;
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            SceneView.lastActiveSceneView.Frame(bounds, false);
        }

        void DrawScene(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                return;
            var current = Event.current;
            if (mode == ToolMode.Select && current.type != EventType.KeyDown) return;
            FindLayout();
            if (HandleDeleteKey(current) || mode == ToolMode.Select) return;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                SetMode(ToolMode.Select);
                current.Use();
                return;
            }
            if (mode == ToolMode.Remove)
            {
                DrawRemoval(view, current);
                return;
            }
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.R)
            {
                if (Part.Ports.Length > 0) entry = (entry + 1) % Part.Ports.Length;
                if (!layout || layout.childCount == 0) startYaw = (startYaw + 90) % 360;
                current.Use();
                RepaintAll();
                return;
            }
            if (current.alt) return;
            if (current.type == EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (current.type == EventType.MouseMove) view.Repaint();
            if (current.type != EventType.Repaint && (current.type != EventType.MouseDown || current.button != 0)) return;

            if (Part.Id == LadderId)
            {
                DrawLadderPlacement(view, current);
                return;
            }

            var sockets = layout ? Sockets(layout) : Array.Empty<Socket>();
            if (sockets.Length == 0)
            {
                var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
                if (new Plane(Vector3.up, new Vector3(0, startHeight, 0)).Raycast(ray, out float distance))
                {
                    var rotation = Quaternion.Euler(0, startYaw, 0);
                    var offset = rotation * (Part.Ports[entry].LocalPosition * UniformScale(layout));
                    PlaceOrPreview(current, new Pose(ray.GetPoint(distance) - offset, rotation));
                }
                return;
            }

            Socket? nearest = null;
            float best = PickRadius * PickRadius;
            foreach (var socket in sockets)
            {
                if (sockets.Any(other => Matches(socket, other))) continue;
                var point = socket.Position + Vector3.up * .32f;
                var color = IsHatch(socket) ? Color.white : socket.Port.Profile == Small ? SmallColor : LargeColor;
                DrawSocket(point, socket.Outward, color);
                float distance = ScreenDistance(view, point, current);
                if (distance > best) continue;
                best = distance;
                nearest = socket;
            }
            if (!nearest.HasValue) return;
            var target = nearest.Value;
            int input = CompatiblePortIndex(Part, entry, target.Port.Profile);
            if (input < 0 || IsHatch(target))
            {
                DrawSocket(target.Position + Vector3.up * .32f, target.Outward, UnavailableColor);
                if (current.type == EventType.Repaint)
                    Handles.Label(target.Position + Vector3.up * .60f,
                        IsHatch(target) ? "Вход из цеха" : "Торец " + target.Port.ProfileLabel);
                if (current.type == EventType.MouseDown)
                {
                    SetStatus(IsHatch(target) ? "Переназначьте вход из цеха, чтобы освободить торец." :
                        "Выберите модуль с торцом " + target.Port.ProfileLabel + " или переходник.", MessageType.Warning);
                    current.Use();
                }
                return;
            }
            if (current.type == EventType.Repaint && input != entry)
                Handles.Label(target.Position + Vector3.up * .60f, $"Торец {input + 1} · {target.Port.ProfileLabel}");
            PlaceOrPreview(current, Attach(target, Part.Ports[input], layout));
        }

        static FactorySewerModule ModuleOf(Transform layout, GameObject target)
        {
            var module = target ? target.GetComponentInParent<FactorySewerModule>(true) : null;
            return layout && module && module.transform.IsChildOf(layout) ? module : null;
        }

        internal static FactorySewerModule[] RemovalTargets(Transform layout, IEnumerable<GameObject> selection)
        {
            var modules = selection.Select(target => ModuleOf(layout, target)).Where(module => module).Distinct().ToArray();
            return modules.Where(module => !modules.Any(other => other != module && module.transform.IsChildOf(other.transform)))
                .ToArray();
        }

        bool HandleDeleteKey(Event current)
        {
            if (current.type != EventType.KeyDown || current.keyCode != KeyCode.Delete || EditorGUIUtility.editingTextField)
                return false;
            var modules = RemovalTargets(layout, Selection.gameObjects);
            if (modules.Length == 0) return false;
            Delete(modules);
            current.Use();
            return true;
        }

        void DrawRemoval(SceneView view, Event current)
        {
            if (!layout || current.alt || Tools.viewToolActive) return;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
                HandleUtility.AddDefaultControl(control);
            else if (current.type == EventType.MouseMove)
            {
                hoverView = view;
                hoveredModule = ModuleOf(layout, HandleUtility.PickGameObject(current.mousePosition, false));
                view.Repaint();
            }
            else if (current.type == EventType.MouseLeaveWindow && hoverView == view)
            {
                hoveredModule = null;
                view.Repaint();
            }
            else if (current.type == EventType.Repaint && hoverView == view && hoveredModule)
            {
                Handles.DrawOutline(hoveredModule.GetComponentsInChildren<Renderer>(), UnavailableColor, 3f);
            }
            else if (current.type == EventType.MouseDown && current.button == 0 &&
                HandleUtility.nearestControl == control && GUIUtility.hotControl == 0)
            {
                var module = ModuleOf(layout, HandleUtility.PickGameObject(current.mousePosition, false));
                if (!module) return;
                Delete(new[] { module });
                current.Use();
            }
        }

        void Delete(FactorySewerModule[] modules)
        {
            var sewer = FactoryRoot;
            bool factoryLayout = sewer && layout.parent == sewer;
            bool hasAccess = factoryLayout && modules.SelectMany(module => module.GetComponentsInChildren<FactorySewerModule>(true))
                .Any(module => module.hatchA >= 0 || module.hatchB >= 0);
            DeleteModules(modules);
            hoveredModule = null;
            string message = $"Удалено модулей — {modules.Length}.";
            if (hasAccess) message += " Переназначьте вход из цеха на свободный торец.";
            if (factoryLayout) message += " После редактирования обновите входы и маршруты крыс.";
            SetStatus(message, hasAccess ? MessageType.Warning : MessageType.Info);
            RepaintAll();
        }

        internal static void DeleteModules(FactorySewerModule[] modules)
        {
            if (modules.Length == 0) return;
            const string action = "Удалить модули канализации";
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(action);
            foreach (var module in modules)
                if (module) Undo.DestroyObjectImmediate(module.gameObject);
            Undo.CollapseUndoOperations(undo);
        }

        static bool IsHatch(Socket socket) => socket.Index == socket.Module.hatchA || socket.Index == socket.Module.hatchB;

        void DrawLadderPlacement(SceneView view, Event current)
        {
            if (!layout) return;
            FactorySewerModule nearest = null;
            float best = PickRadius * PickRadius;
            foreach (var hatch in layout.GetComponentsInChildren<FactorySewerModule>())
            {
                if (hatch.moduleId != HatchId || hatch.GetComponentsInChildren<FactorySewerModule>().Length > 1) continue;
                var point = hatch.transform.TransformPoint(Get(HatchId).Hub) + Vector3.up * .32f;
                DrawSocket(point, Vector3.up, LargeColor);
                float distance = ScreenDistance(view, point, current);
                if (distance > best) continue;
                best = distance;
                nearest = hatch;
            }
            if (nearest) PlaceOrPreview(current, LadderPose(nearest), nearest.transform);
        }

        static float ScreenDistance(SceneView view, Vector3 point, Event current) =>
            view.camera.WorldToViewportPoint(point).z > 0 ?
                (HandleUtility.WorldToGUIPoint(point) - current.mousePosition).sqrMagnitude : float.PositiveInfinity;

        static void DrawSocket(Vector3 point, Vector3 outward, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var previous = Handles.zTest;
            try
            {
                Handles.zTest = CompareFunction.Always;
                using (new Handles.DrawingScope(color))
                {
                    float size = HandleUtility.GetHandleSize(point) * .10f;
                    Handles.SphereHandleCap(0, point, Quaternion.identity, size, EventType.Repaint);
                    Handles.DrawLine(point, point + outward * size * 2);
                }
            }
            finally { Handles.zTest = previous; }
        }

        void PlaceOrPreview(Event current, Pose pose, Transform parent = null)
        {
            if (current.type == EventType.Repaint)
            {
                try
                {
                    if (!ghost)
                    {
                        var shader = Shader.Find("Hidden/Internal-Colored");
                        if (!shader) return;
                        ghost = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                        ghost.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                        ghost.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                        ghost.SetInt("_ZWrite", 0);
                        ghost.SetColor("_Color", new Color(.26f, .90f, .78f, .40f));
                    }
                    var parts = ModelParts(Part);
                    float scale = UniformScale(parent ? parent : layout);
                    if (ghost.SetPass(0))
                        foreach (var part in parts) Graphics.DrawMeshNow(part.Mesh, part.Matrix(pose, scale));
                }
                catch (InvalidOperationException exception)
                {
                    SetStatus(exception.Message, MessageType.Error);
                }
                return;
            }

            Run(() =>
            {
                Undo.IncrementCurrentGroup();
                int undo = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Поставить модуль канализации");
                ModelParts(Part);
                if (!layout) layout = CreateLayout(SceneManager.GetActiveScene(), FactoryRoot, true);
                var module = Create(parent ? parent : layout, Part, pose, true);
                var sockets = Sockets(layout);
                foreach (var port in PortsOf(module))
                {
                    foreach (var other in sockets.Where(socket => Matches(port, socket)))
                    {
                        var wall = other.Module.transform.Find(FactorySewerMigration.EndWallName(other.Index));
                        if (wall) Undo.DestroyObjectImmediate(wall.gameObject);
                    }
                }
                Selection.activeGameObject = module.gameObject;
                Undo.CollapseUndoOperations(undo);
                return "Установлено: " + Part.Label;
            });
            current.Use();
        }

        void Run(Func<string> action)
        {
            try { SetStatus(action(), MessageType.Info); }
            catch (InvalidOperationException exception) { SetStatus(exception.Message, MessageType.Error); }
            RepaintAll();
        }

        void SetStatus(string message, MessageType type)
        {
            status = message;
            statusType = type;
            Repaint();
        }
    }
}
