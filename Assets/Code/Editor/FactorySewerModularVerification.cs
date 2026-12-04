using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using static Cardboard.Editor.FactorySewerModules;

namespace Cardboard.Editor
{
    public static class FactorySewerModularVerification
    {
        public static void VerifyFactoryBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/FactoryShift.unity");
            Verify(scene);
            var sewer = FactorySewer(scene);
            VerifyJump(sewer);
            var layout = FindLayout(sewer);
            var hunt = sewer.GetComponentInChildren<FactoryRatHunt>();
            int before = hunt.targets.Count(target => target.food == FactoryRatFood.LiveRat);
            var den = layout.GetComponentsInChildren<FactorySewerModule>()
                .First(module => module.ratDen != FactorySewerModule.DenSide.None);
            Undo.RecordObject(den, "Toggle den for verification");
            den.ratDen = FactorySewerModule.DenSide.None;
            Undo.FlushUndoRecordObjects();
            FactorySewerMigration.UpdateRatHunt(sewer, layout);
            if (hunt.targets.Count(target => target.food == FactoryRatFood.LiveRat) != before - 1)
                throw new InvalidOperationException("Rebuilding the hunt did not remove the disabled den.");
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            if (hunt.targets.Count(target => target && target.food == FactoryRatFood.LiveRat) != before)
                throw new InvalidOperationException("Undo did not restore the previous rat routes and targets.");
            Debug.Log("Modular sewer editing verified: den toggle, rebuild, and Undo.");
            FactoryRatHuntVerification.RunBatch();
        }

        static void VerifyJump(Transform sewer)
        {
            const float step = .02f;
            const string playerUpdatesInEditMode = "RUN_PLAYER_UPDATES_IN_EDIT_MODE";
            var player = sewer.GetComponentInParent<CardboardFactoryGame>()
                .GetComponentsInChildren<CardboardRunner>().Single(runner => runner.isPlayer);
            var body = player.GetComponent<CharacterController>();
            var landing = sewer.Find("Maintenance hatches/A • sewer landing");
            var surface = sewer.Find("Maintenance hatches/A • workshop hatch/Workshop landing");
            var previousKeyboard = Keyboard.current;
            var settings = InputSystem.settings;
            Keyboard keyboard = null;
            GameObject ceiling = null;
            try
            {
                settings.SetInternalFeatureFlag(playerUpdatesInEditMode, true);
                keyboard = InputSystem.AddDevice<Keyboard>();
                keyboard.MakeCurrent();
                player.UseSewerAccess(landing, surface);
                Physics.SyncTransforms();
                for (int i = 0; i < 20; i++) player.TickMovement(step);
                float ground = player.transform.position.y;
                if (!body.isGrounded) throw new InvalidOperationException("The sewer jump test needs a grounded player.");

                SendKeys(Key.Space);
                if (body.isGrounded || player.transform.position.y <= ground + .02f || player.JumpHeight != 0)
                    throw new InvalidOperationException($"Space must move the capsule: held {keyboard.spaceKey.isPressed}, " +
                        $"pressed {keyboard.spaceKey.wasPressedThisFrame}, grounded {body.isGrounded}, " +
                        $"rise {player.transform.position.y - ground:F3}, visual offset {player.JumpHeight:F3}.");
                SendKeys();
                for (int i = 0; i < 21; i++) player.TickMovement(step);
                float before = player.transform.position.y;
                SendKeys(Key.Space);
                if (player.transform.position.y >= before)
                    throw new InvalidOperationException("A second press must not restart the jump in the air.");
                SendKeys();
                for (int i = 0; i < 45; i++) player.TickMovement(step);
                if (!body.isGrounded || Mathf.Abs(player.transform.position.y - ground) > .05f)
                    throw new InvalidOperationException("The player did not land back on the sewer floor.");

                ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ceiling.layer = EnvironmentLayer;
                ceiling.transform.position = player.transform.position + Vector3.up * (body.center.y + body.height / 2 + .42f);
                ceiling.transform.localScale = new Vector3(2f, .20f, 2f);
                Physics.SyncTransforms();
                SendKeys(Key.Space);
                SendKeys();
                float peak = player.transform.position.y;
                for (int i = 0; i < 45; i++)
                {
                    player.TickMovement(step);
                    peak = Mathf.Max(peak, player.transform.position.y);
                }
                if (!body.isGrounded || peak - ground < .12f || peak - ground > .46f)
                    throw new InvalidOperationException("The sewer jump must hit a low ceiling and return to the floor.");
                Debug.Log("Sewer jump verified: Space, physical takeoff, no air jump, low ceiling and landing.");
            }
            finally
            {
                if (ceiling) UnityEngine.Object.DestroyImmediate(ceiling);
                if (player.InSewer) player.LeaveSewer();
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                settings.SetInternalFeatureFlag(playerUpdatesInEditMode, false);
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
            }

            void SendKeys(params Key[] keys)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                InputSystem.Update();
                player.TickMovement(step);
            }
        }

        public static void VerifyCatalogBatch()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var layout = CreateLayout(scene, null, false);
            int attached = 0;
            for (int i = 0; i < Catalog.Length; i++)
            {
                var definition = Catalog[i];
                if (definition.Id == LadderId || definition.Location != null) continue;
                var module = Create(layout, definition, new Pose(Vector3.right * (15 * i), Quaternion.identity), false);
                foreach (var socket in PortsOf(module))
                {
                    var straight = Get(socket.Port.Profile == Small ? "pipe_3x2m" : "pipe_3x2.8m");
                    var neighbor = Create(layout, straight, Attach(socket, straight.Ports[0], layout), false);
                    if (!Matches(socket, PortsOf(neighbor).First()))
                        throw new InvalidOperationException("Catalog socket does not snap: " + definition.Id);
                    attached++;
                }
                if (definition.Id == HatchId)
                    Create(module.transform, Get(LadderId), LadderPose(module), false);
            }
            var graph = new FactorySewerRoutes(layout);
            if (graph.Sockets.Count(socket => graph.Sockets.Any(other => Matches(socket, other))) != attached * 2)
                throw new InvalidOperationException("Unexpected overlap between catalog sockets.");
            VerifyAdapterPlacement(scene);
            VerifyLocations(scene);
            VerifyRemoval(scene);
            Debug.Log($"Modular sewer catalog verified: {Catalog.Length} modules, {attached} walkable pipe socket pairs.");
        }

        static void VerifyAdapterPlacement(Scene scene)
        {
            var layout = CreateLayout(scene, null, false);
            var adapter = Get("pipe_joint_2.8to2_3x2.8-2m");
            var smallPipe = Get("pipe_3x2m");
            var largePipe = Get("pipe_3x2.8m");
            if (CompatiblePortIndex(adapter, 1, Large) != 1 || CompatiblePortIndex(smallPipe, 0, Large) != -1)
                throw new InvalidOperationException("Port matching must preserve a compatible choice and reject unsupported profiles.");

            AttachFromPipe(smallPipe, largePipe, 0, new Vector3(0, 0, 55));
            layout.localScale = Vector3.one * 1.4f;
            // Repeat placement after scaling the whole network, including its nonzero port offsets.
            AttachFromPipe(largePipe, smallPipe, 2, new Vector3(20, 0, 55));
            VerifyPassages(new FactorySewerRoutes(layout));
            Debug.Log("Sewer adapter verified: automatic port choice from 2 m and 2.8 m pipes.");

            void AttachFromPipe(Definition first, Definition last, int preferred, Vector3 start)
            {
                var existing = Create(layout, first, new Pose(start, Quaternion.identity), false);
                var target = PortsOf(existing).Last();
                int port = CompatiblePortIndex(adapter, preferred, target.Port.Profile);
                if (port < 0) throw new InvalidOperationException("The adapter did not choose a compatible port.");
                var placed = Create(layout, adapter, Attach(target, adapter.Ports[port], layout), false);
                var sockets = PortsOf(placed).ToArray();
                if (!Matches(target, sockets[port]))
                    throw new InvalidOperationException("The adapter did not snap to the pipe.");
                var exit = sockets.First(socket => socket.Port.Profile != target.Port.Profile);
                var next = Create(layout, last, Attach(exit, last.Ports[0], layout), false);
                if (!Matches(exit, PortsOf(next).First()))
                    throw new InvalidOperationException("The pipe did not snap to the other side of the adapter.");
            }
        }

        static void VerifyRemoval(Scene scene)
        {
            var layout = CreateLayout(scene, null, false);
            var pose = new Pose(Vector3.up * 25f, Quaternion.identity);
            var hatch = Create(layout, Get(HatchId), pose, false);
            var opening = PortsOf(hatch).Last();
            var tube = Get("pipe_3x2.8m");
            var neighbor = Create(layout, tube, Attach(opening, tube.Ports.First(), layout), false);
            var ladder = Create(hatch.transform, Get(LadderId), LadderPose(hatch), false);
            var mesh = neighbor.GetComponentInChildren<MeshFilter>().gameObject;
            var otherNetwork = CreateLayout(scene, null, false);
            var outside = Create(otherNetwork, tube, pose, false);

            var nested = FactorySewerWindow.RemovalTargets(layout, new[] { hatch.gameObject, ladder.gameObject });
            if (nested.Length != 1 || nested[0] != hatch)
                throw new InvalidOperationException("Selecting a module and its child must delete the parent once.");

            var selected = FactorySewerWindow.RemovalTargets(layout, new[] { neighbor.gameObject, mesh, ladder.gameObject, outside.gameObject });
            if (selected.Length != 2 || !selected.Contains(neighbor) || !selected.Contains(ladder))
                throw new InvalidOperationException("Deletion must resolve the selected mesh to its module and stay in the active layout.");
            FactorySewerWindow.DeleteModules(selected);
            if (neighbor || ladder || !outside || Sockets(layout).Any(socket => Matches(opening, socket)))
                throw new InvalidOperationException("Deleting modules must leave the neighboring socket free.");

            Undo.PerformUndo();
            if (layout.GetComponentsInChildren<FactorySewerModule>().Length != 3 ||
                !Sockets(layout).Any(socket => Matches(opening, socket)))
                throw new InvalidOperationException("One Undo must restore all deleted modules and their connections.");
            Debug.Log("Sewer removal verified: child selection, bulk deletion, freed socket and Undo.");
        }

        static void VerifyLocations(Scene scene)
        {
            var layout = CreateLayout(scene, null, false);
            var locations = Catalog.Where(definition => definition.Location != null).ToArray();
            for (int i = 0; i < locations.Length; i++)
            {
                var location = locations[i];
                var entrance = location.Ports.Single();
                var tube = Get(entrance.Profile == Small ? "pipe_3x2m" : "pipe_3x2.8m");
                var anchor = Create(layout, tube, new Pose(new Vector3(60 * i, 0, 100),
                    Quaternion.Euler(0, 37f * i, 0)), false);
                var target = PortsOf(anchor).Last();
                var room = Create(layout, location, Attach(target, entrance, layout), false);
                if (!Matches(target, PortsOf(room).Single()))
                    throw new InvalidOperationException("Location entrance does not snap: " + location.Id);
            }
            int segments = VerifyPassages(new FactorySewerRoutes(layout));
            Debug.Log($"Sewer locations verified: {locations.Length} entrances, {segments} walkable segments.");
        }

        internal static void Verify(Scene scene)
        {
            var sewer = FactorySewerModules.FactorySewer(scene);
            var layout = FactorySewerModules.FindLayout(sewer);
            if (!layout) throw new InvalidOperationException("FactoryShift has no modular sewer.");
            var game = sewer.GetComponentInParent<CardboardFactoryGame>();
            var live = game.ratHunt.targets.Where(target => target.food == FactoryRatFood.LiveRat).ToArray();
            if (live.Length < FactoryRatHunt.Quota || live.Any(rat => rat.roamRoutes == null || rat.roamRoutes.Length == 0))
                throw new InvalidOperationException("The initial sewer needs at least ten reachable rat dens.");

            var routes = new FactorySewerRoutes(layout);
            var source = game.GetComponentsInChildren<CardboardRunner>().Single(runner => runner.isPlayer)
                .GetComponent<CharacterController>();
            int count = VerifyPassages(routes, source);
            Debug.Log($"Modular sewer verified: {routes.Sockets.Length} sockets, {count} walkable segments, {live.Length} rat dens.");
        }

        static int VerifyPassages(FactorySewerRoutes routes, CharacterController source = null)
        {
            var probe = new GameObject("Sewer clearance probe")
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = source ? source.gameObject.layer : 9
            };
            try
            {
                var body = probe.AddComponent<CharacterController>();
                body.height = source ? source.height : 1.8f;
                body.radius = source ? source.radius : .28f;
                body.center = source ? source.center : Vector3.up * .76f;
                body.skinWidth = source ? source.skinWidth : .035f;
                if (source) body.slopeLimit = source.slopeLimit;
                body.stepOffset = .32f;
                int count = 0;
                foreach (var (from, to) in routes.Passages())
                {
                    if (!CanWalk(body, from, to) || !CanWalk(body, to, from))
                        throw new InvalidOperationException($"Player cannot walk sewer segment {from:F3} ↔ {to:F3}.");
                    count++;
                }
                return count;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        static bool CanWalk(CharacterController body, Vector3 start, Vector3 goal)
        {
            body.enabled = false;
            body.transform.position = start + Vector3.up * .08f;
            body.enabled = true;
            Physics.SyncTransforms();
            int steps = Mathf.CeilToInt(Vector3.Distance(start, goal) / .062f) + 35;
            for (int i = 0; i < steps; i++)
            {
                var remaining = goal - body.transform.position;
                var horizontal = Vector3.ProjectOnPlane(remaining, Vector3.up);
                if (horizontal.magnitude < .085f && Mathf.Abs(remaining.y) < .20f) return true;
                body.Move(Vector3.ClampMagnitude(horizontal, .064f) + Vector3.down * .035f);
            }
            return false;
        }
    }
}
