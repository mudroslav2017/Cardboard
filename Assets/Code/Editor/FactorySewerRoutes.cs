using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Cardboard.Editor.FactorySewerModules;

namespace Cardboard.Editor
{
    internal sealed class FactorySewerRoutes
    {
        const int Mask = 1 << EnvironmentLayer;
        const float Clearance = .13f;
        const float Inside = .15f;
        readonly Dictionary<FactorySewerModule, Node> hubs = new Dictionary<FactorySewerModule, Node>();
        readonly Dictionary<(FactorySewerModule module, int index), Node> ports =
            new Dictionary<(FactorySewerModule module, int index), Node>();
        internal readonly Socket[] Sockets;

        sealed class Node
        {
            public readonly Vector3 Point;
            public readonly List<Node> Neighbors = new List<Node>();
            public Node(Vector3 point) => Point = point;
        }

        internal FactorySewerRoutes(Transform layout)
        {
            Physics.SyncTransforms();
            Sockets = FactorySewerModules.Sockets(layout);
            foreach (var group in Sockets.GroupBy(socket => socket.Module))
            {
                var definition = Get(group.Key.moduleId);
                var hub = new Node(Floor(group.Key.transform.TransformPoint(definition.Hub), group.Key.name));
                hubs.Add(group.Key, hub);
                foreach (var socket in group)
                {
                    float inset = group.Key.transform.Find(FactorySewerMigration.EndWallName(socket.Index)) ? .43f : Inside;
                    var port = new Node(Floor(socket.Position - socket.Outward * (inset * UniformScale(group.Key.transform)),
                        group.Key.name));
                    ports.Add((group.Key, socket.Index), port);
                    ConnectWithin(hub, port, group.Key);
                }
            }

            for (int i = 0; i < Sockets.Length; i++)
            {
                var socket = Sockets[i];
                var matches = Sockets.Skip(i + 1).Where(other => Matches(socket, other)).ToArray();
                if (matches.Length > 1 || Sockets.Take(i).Count(other => Matches(socket, other)) + matches.Length > 1)
                    throw new InvalidOperationException("На одном торце установлено несколько деталей: " + socket.Module.name);
                if (matches.Length == 0) continue;
                var match = matches[0];
                var from = ports[(socket.Module, socket.Index)];
                var to = ports[(match.Module, match.Index)];
                if (!Walkable(from.Point, to.Point))
                    throw new InvalidOperationException("Непроходимый стык: " + socket.Module.name + " → " + match.Module.name);
                Connect(from, to);
            }
        }

        void ConnectWithin(Node hub, Node port, FactorySewerModule module)
        {
            if (Walkable(hub.Point, port.Point))
            {
                Connect(hub, port);
                return;
            }

            var delta = port.Point - hub.Point;
            var side = Vector3.Cross(Vector3.up, delta).normalized * UniformScale(module.transform);
            foreach (float offset in new[] { -.35f, .35f, -.65f, .65f, -.9f, .9f })
            {
                var candidate = (hub.Point + port.Point) * .5f + side * offset;
                if (!TryFloor(candidate, out var floor) || !Walkable(hub.Point, floor) || !Walkable(floor, port.Point)) continue;
                var bend = new Node(floor);
                Connect(hub, bend);
                Connect(bend, port);
                return;
            }
            throw new InvalidOperationException("Нет прохода к торцу секции " + module.name);
        }

        internal Vector3 Landing(Socket socket) =>
            Floor(socket.Position - socket.Outward * (.80f * UniformScale(socket.Module.transform)), socket.Module.name);

        internal IEnumerable<(Vector3 from, Vector3 to)> Passages()
        {
            var visited = new HashSet<Node>();
            foreach (var hub in hubs.Values)
            {
                if (visited.Contains(hub)) continue;
                foreach (var node in PathsFrom(hub).Keys)
                {
                    if (!visited.Add(node)) continue;
                    foreach (var neighbor in node.Neighbors)
                        if (!visited.Contains(neighbor)) yield return (node.Point, neighbor.Point);
                }
            }
        }

        internal IReadOnlyList<FactoryRatHuntBuilder.Placement> PlaceRats(Socket firstAccess, Socket secondAccess)
        {
            var reachable = PathsFrom(ports[(firstAccess.Module, firstAccess.Index)]);
            if (!reachable.ContainsKey(ports[(secondAccess.Module, secondAccess.Index)]))
                throw new InvalidOperationException("Между люками A и B нет проходимого маршрута.");
            var placements = new List<FactoryRatHuntBuilder.Placement>();
            foreach (var (module, hub) in hubs)
            {
                if (module.ratDen == FactorySewerModule.DenSide.None) continue;
                if (!reachable.ContainsKey(hub))
                    throw new InvalidOperationException("От люков нет прохода к норе в секции " + module.name);
                var definition = Get(module.moduleId);
                if (!definition.SupportsDen)
                    throw new InvalidOperationException("В этой секции нельзя настроить нору: " + module.name);
                bool small = definition.Ports[0].Profile == Small;
                float scale = UniformScale(module.transform);
                var side = module.transform.forward * (module.ratDen == FactorySewerModule.DenSide.Left ? 1 : -1);
                var along = module.transform.right;
                var mouth = Floor(hub.Point + side * ((small ? .35f : .44f) * scale), module.name);
                var den = Floor(hub.Point + side * ((small ? .59f : .68f) * scale), module.name);
                var forage = Floor(hub.Point + along * (.30f * scale), module.name);
                var waste = Floor(hub.Point - (side * .57f + along * .66f) * scale, module.name);
                if (!Walkable(mouth, forage) || !Walkable(forage, hub.Point))
                    throw new InvalidOperationException("У норы нет свободного прохода: " + module.name);
                var routes = RoamingRoutes(hub);
                if (routes.Length == 0)
                    throw new InvalidOperationException("Нора не связана с другим модулем: " + module.name);
                placements.Add(new FactoryRatHuntBuilder.Placement(mouth, -side, den, forage, waste, routes, scale));
            }
            if (placements.Count == 0)
                throw new InvalidOperationException("Отметьте хотя бы одну нору на прямой трубе.");
            return placements;
        }

        FactoryRatTarget.Route[] RoamingRoutes(Node start)
        {
            var paths = PathsFrom(start);
            return hubs.Values.Where(node => node != start && paths.ContainsKey(node))
                .OrderBy(node => Mathf.Abs(Vector3.Distance(start.Point, node.Point) - 15f))
                .Take(2)
                .Select(end =>
                {
                    var points = new List<Vector3>();
                    for (var node = end; node != null; node = paths[node]) points.Add(node.Point);
                    points.Reverse();
                    return new FactoryRatTarget.Route { points = points.ToArray() };
                }).ToArray();
        }

        static Dictionary<Node, Node> PathsFrom(Node start)
        {
            var cameFrom = new Dictionary<Node, Node> { [start] = null };
            var remaining = new Queue<Node>();
            remaining.Enqueue(start);
            while (remaining.Count > 0)
            {
                var node = remaining.Dequeue();
                foreach (var next in node.Neighbors)
                {
                    if (cameFrom.ContainsKey(next)) continue;
                    cameFrom.Add(next, node);
                    remaining.Enqueue(next);
                }
            }
            return cameFrom;
        }

        static void Connect(Node first, Node second)
        {
            first.Neighbors.Add(second);
            second.Neighbors.Add(first);
        }

        static Vector3 Floor(Vector3 point, string context)
        {
            if (TryFloor(point, out var floor)) return floor;
            throw new InvalidOperationException("Не найден пол в секции " + context + " у точки " + point.ToString("F2"));
        }

        static bool TryFloor(Vector3 point, out Vector3 floor) => FactoryRatHuntBuilder.FloorAt(point, out floor);

        internal static bool Walkable(Vector3 from, Vector3 to)
        {
            var above = Vector3.up * .20f;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance > .01f && Physics.SphereCast(from + above, Clearance, delta / distance, out _, distance, Mask,
                    QueryTriggerInteraction.Ignore)) return false;
            int samples = Mathf.Max(1, Mathf.CeilToInt(distance / .22f));
            for (int i = 0; i <= samples; i++)
            {
                var point = Vector3.Lerp(from, to, i / (float)samples);
                if (TryFloor(point, out var floor) && Mathf.Abs(point.y - floor.y) < .24f) continue;
                if (distance <= .01f || !TryFloor(point + delta.normalized * .035f, out floor) ||
                    Mathf.Abs(point.y - floor.y) >= .24f) return false;
            }
            return true;
        }
    }
}
