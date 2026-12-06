using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtCombat
{
    // Enemies share scene obstacles and reuse pathfinding buffers.
    internal sealed class EnemyNavigation
    {
        const float CellSize = 0.45f;
        const float Padding = 7f;
        const int MaxGridCells = 24000;
        const int MaxSearchNodes = 1800;
        const string CourtyardBoundary = "Walkable courtyard boundary";
        static readonly Dictionary<Scene, EnemyNavigation> Scenes = new Dictionary<Scene, EnemyNavigation>();

        readonly Scene scene;
        readonly PhysicsScene2D physics;
        readonly ContactFilter2D solid = new ContactFilter2D { useTriggers = false };
        readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);
        readonly List<Collider2D> overlaps = new List<Collider2D>(8);
        readonly List<OpenNode> open = new List<OpenNode>(80);
        readonly List<Vector2> reversedRoute = new List<Vector2>(32);
        readonly List<EnemyMotor> motors = new List<EnemyMotor>(48);
        readonly Vector2[] boundary;
        readonly Rect courtyard;

        Rect grid;
        int width;
        int height;
        float gridRadius;
        byte[] passability;
        byte[] checkedLinks;
        byte[] clearLinks;
        int[] marks;
        int[] closed;
        int[] parent;
        float[] cost;
        int search;
        double nextInvalidation;
        double nextPlayerLookup;
        CircleCollider2D player;

        public IReadOnlyList<EnemyMotor> Motors => motors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetScenes()
        {
            Scenes.Clear();
            SceneManager.sceneUnloaded -= RemoveScene;
            SceneManager.sceneUnloaded += RemoveScene;
        }

        static void RemoveScene(Scene unloaded) => Scenes.Remove(unloaded);

        public static EnemyNavigation For(Scene scene)
        {
            if (!Scenes.TryGetValue(scene, out EnemyNavigation result))
            {
                result = new EnemyNavigation(scene);
                Scenes.Add(scene, result);
            }
            return result;
        }

        EnemyNavigation(Scene scene)
        {
            this.scene = scene;
            physics = scene.GetPhysicsScene2D();
            FindBoundary(scene, out boundary, out courtyard);
        }

        public void Register(EnemyMotor motor)
        {
            if (!motors.Contains(motor)) motors.Add(motor);
        }

        public void Unregister(EnemyMotor motor) => motors.Remove(motor);

        public CircleCollider2D PlayerFootprint()
        {
            if (player != null || Time.timeAsDouble < nextPlayerLookup) return player;
            nextPlayerLookup = Time.timeAsDouble + 0.35;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var walker = root.GetComponentInChildren<OrbiWalker>();
                if (walker != null && walker.TryGetComponent(out player)) break;
            }
            return player;
        }

        public bool CanStand(Vector2 point, float radius)
        {
            if (!HasBoundaryClearance(point, radius)) return false;
            int count = physics.OverlapCircle(point, radius, solid, overlaps);
            for (int i = 0; i < count; i++)
                if (IsWorldObstacle(overlaps[i])) return false;
            return true;
        }

        public bool ClearSight(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.001f) return true;
            int count = physics.Raycast(from, delta / distance, distance, solid, hits);
            for (int i = 0; i < count; i++)
                if (IsWorldObstacle(hits[i].collider)) return false;
            return true;
        }

        public bool CanTraverse(Vector2 from, Vector2 to, float radius)
        {
            if (!HasBoundaryClearance(to, radius)) return false;
            Vector2 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.001f) return true;
            int count = physics.CircleCast(from, radius, delta / distance, distance, solid, hits);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = hits[i];
                if (!IsWorldObstacle(hit.collider)) continue;

                // Let an actor leave a wall it overlaps after a resize or reposition.
                if (hit.distance < 0.001f)
                {
                    Vector2 away = from - hit.collider.ClosestPoint(from);
                    if (away.sqrMagnitude > 0.0001f && Vector2.Dot(away, delta) > 0) continue;
                }
                return false;
            }
            return true;
        }

        bool IsWorldObstacle(Collider2D collider) => collider != null && collider.gameObject.scene == scene &&
            (collider.attachedRigidbody == null || collider.attachedRigidbody.bodyType == RigidbodyType2D.Static);

        public void Invalidate(bool immediate = false)
        {
            if (passability == null || !immediate && Time.timeAsDouble < nextInvalidation) return;
            Array.Clear(passability, 0, passability.Length);
            Array.Clear(checkedLinks, 0, checkedLinks.Length);
            Array.Clear(clearLinks, 0, clearLinks.Length);
            nextInvalidation = Time.timeAsDouble + 0.75;
        }

        public bool FindRoute(Vector2 from, Vector2 destination, float radius, List<Vector2> route)
        {
            route.Clear();
            if (CanTraverse(from, destination, radius))
            {
                route.Add(destination);
                return true;
            }

            if (!EnsureGrid(from, destination, radius)) return false;
            int start = FindNearbyNode(from, radius, requireAccess: true);
            int end = FindNearbyNode(destination, radius, requireAccess: false);
            if (start == -1 || end == -1) return false;

            if (search == int.MaxValue)
            {
                Array.Clear(marks, 0, marks.Length);
                Array.Clear(closed, 0, closed.Length);
                search = 0;
            }
            search++;
            open.Clear();
            marks[start] = search;
            cost[start] = 0;
            parent[start] = -1;
            Push(new OpenNode(start, Heuristic(start, end)));

            int checkedNodes = 0;
            while (open.Count != 0 && checkedNodes < MaxSearchNodes)
            {
                int current = Pop().Index;
                if (closed[current] == search) continue;
                if (current == end)
                {
                    BuildRoute(from, destination, radius, end, route);
                    return route.Count > 0;
                }
                closed[current] = search;
                checkedNodes++;
                VisitNeighbors(current, end);
            }
            return false;
        }

        void VisitNeighbors(int current, int end)
        {
            int x = current % width;
            int y = current / width;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 || !InGrid(x + dx, y + dy)) continue;
                int next = Index(x + dx, y + dy);
                if (closed[next] == search || !Passable(next)) continue;
                bool diagonal = dx != 0 && dy != 0;
                if (diagonal && (!Passable(Index(x + dx, y)) || !Passable(Index(x, y + dy)))) continue;
                float distance = cost[current] + (diagonal ? 1.41421356f : 1f);
                if (marks[next] == search && distance >= cost[next]) continue;
                if (!LinkIsClear(current, next, dx, dy)) continue;

                marks[next] = search;
                cost[next] = distance;
                parent[next] = current;
                Push(new OpenNode(next, distance + Heuristic(next, end)));
            }
        }

        bool LinkIsClear(int current, int next, int dx, int dy)
        {
            int direction = (dy + 1) * 3 + dx + 1;
            // Skip bit 4, which represents the center cell.
            int edge = 1 << (direction > 4 ? direction - 1 : direction);
            if ((checkedLinks[current] & edge) != 0) return (clearLinks[current] & edge) != 0;
            checkedLinks[current] |= (byte)edge;
            if (!CanTraverse(World(current), World(next), gridRadius)) return false;

            clearLinks[current] |= (byte)edge;
            return true;
        }

        void BuildRoute(Vector2 from, Vector2 destination, float radius, int end, List<Vector2> route)
        {
            reversedRoute.Clear();
            if (CanTraverse(World(end), destination, radius)) reversedRoute.Add(destination);
            for (int node = end; node != -1; node = parent[node]) reversedRoute.Add(World(node));

            // Skip waypoints only when the full collider can pass.
            int remaining = reversedRoute.Count;
            while (remaining > 0)
            {
                int next = remaining - 1;
                for (int i = 0; i < next; i++)
                {
                    if (!CanTraverse(from, reversedRoute[i], radius)) continue;
                    next = i;
                    break;
                }

                Vector2 point = reversedRoute[next];
                if ((point - from).sqrMagnitude > 0.0004f) route.Add(point);
                from = point;
                remaining = next;
            }
        }

        bool EnsureGrid(Vector2 from, Vector2 to, float radius)
        {
            float requiredRadius = Mathf.Max(0.32f, Mathf.Ceil((radius + 0.015f) * 10) * 0.1f);
            if (passability != null && gridRadius >= requiredRadius &&
                (boundary != null || grid.Contains(from) && grid.Contains(to))) return true;

            Rect bounds = boundary != null ? courtyard : Rect.MinMaxRect(Mathf.Min(from.x, to.x) - Padding,
                Mathf.Min(from.y, to.y) - Padding, Mathf.Max(from.x, to.x) + Padding, Mathf.Max(from.y, to.y) + Padding);
            if (bounds.width > CellSize * MaxGridCells || bounds.height > CellSize * MaxGridCells) return false;
            int columns = Mathf.CeilToInt(bounds.width / CellSize);
            int rows = Mathf.CeilToInt(bounds.height / CellSize);
            if (columns < 1 || rows < 1 || rows > MaxGridCells / columns) return false;
            int count = columns * rows;

            grid = bounds;
            width = columns;
            height = rows;
            gridRadius = Mathf.Max(gridRadius, requiredRadius);
            passability = new byte[count];
            checkedLinks = new byte[count];
            clearLinks = new byte[count];
            marks = new int[count];
            closed = new int[count];
            parent = new int[count];
            cost = new float[count];
            search = 0;
            return true;
        }

        int FindNearbyNode(Vector2 position, float radius, bool requireAccess)
        {
            int nearestX = Mathf.Clamp(Mathf.FloorToInt((position.x - grid.xMin) / CellSize), 0, width - 1);
            int nearestY = Mathf.Clamp(Mathf.FloorToInt((position.y - grid.yMin) / CellSize), 0, height - 1);
            float best = float.PositiveInfinity;
            int result = -1;
            for (int offset = 0; offset <= 5; offset++)
            {
                for (int row = -offset; row <= offset; row++)
                for (int col = -offset; col <= offset; col++)
                {
                    if (Mathf.Abs(row) != offset && Mathf.Abs(col) != offset || !InGrid(nearestX + col, nearestY + row))
                        continue;
                    int index = Index(nearestX + col, nearestY + row);
                    Vector2 point = World(index);
                    float distance = (point - position).sqrMagnitude;
                    if (distance >= best || !Passable(index) || requireAccess && !CanTraverse(position, point, radius))
                        continue;
                    result = index;
                    best = distance;
                }

                if (result >= 0 && (offset >= 1 || best < 0.01f)) break;
            }
            return result;
        }

        bool Passable(int index)
        {
            if (passability[index] == 0) passability[index] = CanStand(World(index), gridRadius) ? (byte)1 : (byte)2;
            return passability[index] == 1;
        }

        bool HasBoundaryClearance(Vector2 point, float radius)
        {
            if (!float.IsFinite(point.x) || !float.IsFinite(point.y)) return false;
            if (boundary == null) return true;
            if (!courtyard.Contains(point)) return false;
            bool inside = false;
            float clearance = radius * radius;
            for (int i = 1; i < boundary.Length; i++)
            {
                Vector2 a = boundary[i - 1];
                Vector2 b = boundary[i];
                Vector2 edge = b - a;
                float lengthSquared = edge.sqrMagnitude;
                if (lengthSquared <= 0.00001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, edge) / lengthSquared);
                if ((point - (a + edge * t)).sqrMagnitude < clearance) return false;
                if ((a.y > point.y) != (b.y > point.y) && point.x < a.x + (point.y - a.y) * edge.x / edge.y)
                    inside = !inside;
            }
            return inside;
        }

        static void FindBoundary(Scene scene, out Vector2[] points, out Rect limits)
        {
            EdgeCollider2D selected = null;
            float largestArea = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (EdgeCollider2D edge in root.GetComponentsInChildren<EdgeCollider2D>())
            {
                if (!edge.enabled || edge.isTrigger) continue;
                Vector2[] local = edge.points;
                if (local.Length < 4 || (local[0] - local[local.Length - 1]).sqrMagnitude > 0.0001f) continue;
                if (edge.name == CourtyardBoundary)
                {
                    selected = edge;
                    break;
                }
                if (selected != null && selected.name == CourtyardBoundary) continue;
                float area = 0;
                for (int i = 1; i < local.Length; i++)
                    area += local[i - 1].x * local[i].y - local[i].x * local[i - 1].y;
                Vector3 scale = edge.transform.lossyScale;
                area = Mathf.Abs(area * scale.x * scale.y);
                if (area <= largestArea) continue;
                largestArea = area;
                selected = edge;
            }

            limits = default;
            points = selected != null ? selected.points : null;
            if (points == null) return;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = selected.transform.TransformPoint(points[i] + selected.offset);
                min = Vector2.Min(min, points[i]);
                max = Vector2.Max(max, points[i]);
            }
            limits = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        bool InGrid(int x, int y) => x >= 0 && x < width && y >= 0 && y < height;
        int Index(int x, int y) => y * width + x;
        Vector2 World(int index) => grid.min + new Vector2((index % width + 0.5f) * CellSize,
            (index / width + 0.5f) * CellSize);

        float Heuristic(int start, int end)
        {
            int dx = Mathf.Abs(start % width - end % width);
            int dy = Mathf.Abs(start / width - end / width);
            return Mathf.Max(dx, dy) + 0.41421356f * Mathf.Min(dx, dy);
        }

        readonly struct OpenNode
        {
            public readonly int Index;
            public readonly float Priority;
            public OpenNode(int index, float priority) { Index = index; Priority = priority; }
        }

        void Push(OpenNode item)
        {
            int index = open.Count;
            open.Add(item);
            while (index > 0)
            {
                int above = (index - 1) / 2;
                if (open[above].Priority <= item.Priority) break;
                open[index] = open[above];
                index = above;
            }
            open[index] = item;
        }

        OpenNode Pop()
        {
            OpenNode first = open[0];
            int lastIndex = open.Count - 1;
            OpenNode last = open[lastIndex];
            open.RemoveAt(lastIndex);
            if (open.Count == 0) return first;

            int index = 0;
            int child = 1;
            while (child < open.Count)
            {
                if (child + 1 < open.Count && open[child + 1].Priority < open[child].Priority) child++;
                if (last.Priority <= open[child].Priority) break;
                open[index] = open[child];
                index = child;
                child = 2 * index + 1;
            }
            open[index] = last;
            return first;
        }
    }
}
