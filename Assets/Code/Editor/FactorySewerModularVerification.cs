using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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

        public static void VerifyCatalogBatch()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var layout = CreateLayout(scene, null, false);
            int attached = 0;
            for (int i = 0; i < Catalog.Length; i++)
            {
                var definition = Catalog[i];
                if (definition.Id == LadderId) continue;
                var module = Create(layout, definition, new Pose(Vector3.right * (15 * i), Quaternion.identity), false);
                foreach (var socket in PortsOf(module))
                {
                    var straight = Get(socket.Port.Profile == Small ? "pipe_3x2m" : "pipe_3x2.8m");
                    var neighbor = Create(layout, straight, Attach(socket, straight.Ports[0]), false);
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
            Debug.Log($"Modular sewer catalog verified: {Catalog.Length} meshes, {attached} walkable socket pairs.");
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
            var probe = new GameObject("Sewer clearance probe") { hideFlags = HideFlags.HideAndDontSave, layer = source.gameObject.layer };
            try
            {
                var body = probe.AddComponent<CharacterController>();
                body.height = source.height;
                body.radius = source.radius;
                body.center = source.center;
                body.skinWidth = source.skinWidth;
                body.slopeLimit = source.slopeLimit;
                body.stepOffset = .32f;
                int count = 0;
                foreach (var (from, to) in routes.Passages())
                {
                    if (!CanWalk(body, from, to) || !CanWalk(body, to, from))
                        throw new InvalidOperationException($"Player cannot walk sewer segment {from:F3} ↔ {to:F3}.");
                    count++;
                }
                Debug.Log($"Modular sewer verified: {routes.Sockets.Length} sockets, {count} walkable segments, {live.Length} rat dens.");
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
