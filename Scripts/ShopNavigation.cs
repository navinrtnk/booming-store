// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>Any-angle routes with body clearance, connected regions and Euclidean travel costs.</summary>
public sealed class ShopNavigation
{
    public int Revision { get; private set; }
    public const int Width = 48, Depth = 40;
    public const float Clearance = .25f;
    private const int Count = Width * Depth;
    private static readonly Vector2I[] Directions = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, -1), new(-1, 1), new(1, 1)];
    private readonly List<Rect2> _obstacles = [];
    private readonly List<Rect2> _partitions = [];
    private readonly List<Rect2> _entryObstacles = [];
    private readonly int[] _links = new int[Count], _regions = new int[Count];
    private readonly bool[] _blocked = new bool[Count];
    private Vector3? _searchFrom;
    private readonly HashSet<int> _sourceRegions = [];
    public Vector3 Entrance { get; private set; } = new(0, 0, 4.65f);
    public Vector3 EntranceDirection { get; private set; } = Vector3.Forward;
    public Vector3 ArrivalSpot { get; private set; }
    public bool HasEntrance { get; private set; }
    public static Vector2I Cell(Vector3 p) => new(Mathf.Clamp((int)Mathf.Floor((p.X + 6) * 4), 0, Width - 1),
        Mathf.Clamp((int)Mathf.Floor((p.Z + 5) * 4), 0, Depth - 1));
    public static Vector3 Point(Vector2I c) => new(c.X * .25f - 5.875f, 0, c.Y * .25f - 4.875f);
    private static int Index(Vector2I c) => c.Y * Width + c.X;
    private static Vector3 Point(int index) => Point(new Vector2I(index % Width, index / Width));
    private int _halfWidth = 6, _halfDepth = 5;
    private bool InLot(Vector3 p) => p.IsFinite() && p.X >= -_halfWidth && p.X < _halfWidth &&
        p.Z >= -_halfDepth && p.Z < _halfDepth;

    public void Rebuild(StoreState state)
    {
        _halfWidth = state.HalfWidth; _halfDepth = state.HalfDepth;
        Revision++; _searchFrom = null; _obstacles.Clear(); _partitions.Clear(); _entryObstacles.Clear();
        Array.Clear(_links); Array.Fill(_regions, -1);
        foreach (var item in state.Items.Where(i => i.Stock == 1 && BlockingFootprint(state, i)))
        {
            var size = item.Footprint;
            if (item.Kind == "checkout") size += new Vector2(.06f, .06f);
            _obstacles.Add(Footprint(item.Position, size));
        }
        foreach (var wall in state.Walls.Where(w => w.Kind != "door"))
        {
            var padding = Vector2.One * (Clearance + .077f);
            var segment = wall.AlongX ? Vector2.Right : Vector2.Down;
            _obstacles.Add(new(new Vector2(wall.X, wall.Z) - padding, segment + padding * 2));
            if (wall.Kind == "wall")
            {
                var edge = Vector2.One * .045f;
                _partitions.Add(new(new Vector2(wall.X, wall.Z) - edge, segment + edge * 2));
            }
        }
        foreach (var wall in state.Walls.Where(w => w.Kind == "door"))
        {
            var start = new Vector2(wall.X, wall.Z);
            var axis = wall.AlongX ? Vector2.Right : Vector2.Down;
            var frame = wall.AlongX ? new Vector2(.065f, .19f) : new Vector2(.19f, .065f);
            foreach (var end in new[] { .04f, .96f })
            {
                var center = start + axis * end;
                _obstacles.Add(Footprint(new(center.X, 0, center.Y), frame));
            }
        }
        for (var i = 0; i < Count; i++) _blocked[i] = !CanStand(Point(i));
        for (var i = 0; i < Count; i++)
        {
            if (_blocked[i]) continue;
            var cell = new Vector2I(i % Width, i / Width);
            for (var d = 0; d < Directions.Length; d++)
            {
                var q = cell + Directions[d];
                if (q.X < 0 || q.X >= Width || q.Y < 0 || q.Y >= Depth || _blocked[Index(q)]) continue;
                if (IsSegmentClear(Point(i), Point(q))) _links[i] |= 1 << d;
            }
        }
        var frontier = new Queue<int>(); var region = 0;
        for (var i = 0; i < Count; i++)
        {
            if (_blocked[i] || _regions[i] >= 0) continue;
            frontier.Enqueue(i); _regions[i] = region++;
            while (frontier.TryDequeue(out var current))
                foreach (var next in Neighbors(current))
                    if (_regions[next] < 0) { _regions[next] = _regions[current]; frontier.Enqueue(next); }
        }
        var entries = new List<(Vector3 Point, Vector3 Inward)>();
        for (var x = -_halfWidth; x < _halfWidth; x++) foreach (var z in new[] { -_halfDepth, _halfDepth })
            if (!state.Walls.Any(w => w.AlongX && w.X == x && w.Z == z && w.Kind != "door"))
                entries.Add((new(x + .5f, 0, z - Math.Sign(z) * .35f), new(0, 0, -Math.Sign(z))));
        for (var z = -_halfDepth; z < _halfDepth; z++) foreach (var x in new[] { -_halfWidth, _halfWidth })
            if (!state.Walls.Any(w => !w.AlongX && w.X == x && w.Z == z && w.Kind != "door"))
                entries.Add((new(x - Math.Sign(x) * .35f, 0, z + .5f), new(-Math.Sign(x), 0, 0)));
        var entrance = entries.OrderBy(p => p.Point.DistanceSquaredTo(new(0, 0, _halfDepth)))
            .FirstOrDefault(p => CanStand(p.Point));
        HasEntrance = entrance.Inward != Vector3.Zero;
        Entrance = HasEntrance ? entrance.Point : new(0, 0, _halfDepth - .35f);
        EntranceDirection = HasEntrance ? entrance.Inward : Vector3.Forward;
        if (HasEntrance)
        {
            var threshold = Entrance - EntranceDirection * .35f;
            var area = new Rect2(new(threshold.X - 1.75f, threshold.Z - 1.75f), new(3.5f, 3.5f));
            foreach (var obstacle in _obstacles)
                if (obstacle.Intersects(area)) _entryObstacles.Add(obstacle);
        }
        ArrivalSpot = new[] { 1.25f, .85f, .45f }.Select(depth => Entrance + EntranceDirection * depth)
            .FirstOrDefault(point => IsSegmentClear(Entrance, point), Entrance);
    }

    public bool CanStand(Vector3 point)
    {
        if (!InLot(point)) return false;
        foreach (var r in _obstacles)
            if (point.X > r.Position.X + .0001f && point.X < r.End.X - .0001f && point.Z > r.Position.Y + .0001f && point.Z < r.End.Y - .0001f) return false;
        return true;
    }

    /// <summary>Sweep the person's footprint along an entire segment, including walls and furniture.</summary>
    public bool IsSegmentClear(Vector3 from, Vector3 to)
    {
        if (!InLot(from) || !InLot(to)) return false;
        return ClearSegment(from, to, _obstacles);
    }

    internal static Rect2 Footprint(Vector3 center, Vector2 size)
    {
        var half = size / 2 + Vector2.One * Clearance;
        return new(new Vector2(center.X, center.Z) - half, half * 2);
    }

    internal static bool BlockingFootprint(StoreState state, StoreItem item)
    {
        if (item.Kind == "rug") return false;
        if (item.Y < .1f) return true;
        if (item.Y >= 1.9f || item.ParentId == 0) return false;
        var support = state.Items.FirstOrDefault(candidate => candidate.Id == item.ParentId);
        return support == null || !new Rect2(new Vector2(support.X, support.Z) - support.Footprint / 2, support.Footprint)
            .Encloses(new Rect2(new Vector2(item.X, item.Z) - item.Footprint / 2, item.Footprint));
    }

    internal static bool HasRoomFor(StoreState state, StoreItem item, IEnumerable<PersonActor> people)
    {
        if (!BlockingFootprint(state, item)) return true;
        var room = Footprint(item.Position, item.Footprint);
        return !people.Any(person => room.HasPoint(new(person.Position.X, person.Position.Z)));
    }

    internal static bool ClearSegment(Vector3 from, Vector3 to, List<Rect2> obstacles)
    {
        var a = new Vector2(from.X, from.Z); var delta = new Vector2(to.X - from.X, to.Z - from.Z);
        foreach (var box in obstacles)
        {
            var near = 0f; var far = 1f;
            for (var axis = 0; axis < 2; axis++)
            {
                var min = box.Position[axis] + .0001f; var max = box.End[axis] - .0001f;
                if (Mathf.Abs(delta[axis]) < .00001f)
                { if (a[axis] <= min || a[axis] >= max) { far = -1; break; } continue; }
                var first = (min - a[axis]) / delta[axis]; var last = (max - a[axis]) / delta[axis];
                near = Mathf.Max(near, Mathf.Min(first, last)); far = Mathf.Min(far, Mathf.Max(first, last));
                if (near > far) break;
            }
            if (near <= far) return false;
        }
        return true;
    }
    public bool CanStep(Vector3 from, Vector3 to) => IsSegmentClear(from, to);
    internal bool CanCrossEntrance(Vector3 from, Vector3 to)
    {
        if (!HasEntrance || !from.IsFinite() || !to.IsFinite()) return false;
        if (InLot(from) && InLot(to)) return ClearSegment(from, to, _obstacles);
        var threshold = Entrance - EntranceDirection * .35f;
        static bool InLane(Vector3 offset, Vector3 inward) =>
            Math.Abs(offset.Dot(Vector3.Up.Cross(inward))) < .5f - Clearance &&
            offset.Dot(inward) is > -1.15f and < 1.75f;
        return InLane(from - threshold, EntranceDirection) && InLane(to - threshold, EntranceDirection) &&
            ClearSegment(from, to, _entryObstacles);
    }
    private IEnumerable<int> Neighbors(int index)
    {
        var cell = new Vector2I(index % Width, index / Width);
        for (var d = 0; d < Directions.Length; d++) if ((_links[index] & (1 << d)) != 0) yield return Index(cell + Directions[d]);
    }
    private IEnumerable<int> Connections(Vector3 point)
    {
        var cell = Cell(point);
        for (var z = Math.Max(0, cell.Y - 4); z <= Math.Min(Depth - 1, cell.Y + 4); z++)
            for (var x = Math.Max(0, cell.X - 4); x <= Math.Min(Width - 1, cell.X + 4); x++)
            {
                var i = z * Width + x;
                if (!_blocked[i] && IsSegmentClear(point, Point(i))) yield return i;
            }
    }
    public bool CanReach(Vector3 from, Vector3 to)
    {
        if (!CanStand(from) || !CanStand(to)) return false;
        if (IsSegmentClear(from, to)) return true;
        if (_searchFrom != from)
        { _searchFrom = from; _sourceRegions.Clear(); foreach (var i in Connections(from)) _sourceRegions.Add(_regions[i]); }
        return Connections(to).Any(i => _sourceRegions.Contains(_regions[i]));
    }

    /// <summary>Theta* uses visible ancestors and Euclidean costs, then removes redundant turns.</summary>
    public List<Vector3>? Path(Vector3 from, Vector3 to, Func<Vector3, Vector3, bool>? clearPeople = null)
    {
        bool Clear(Vector3 a, Vector3 b) => IsSegmentClear(a, b) && (clearPeople?.Invoke(a, b) ?? true);
        if (!CanStand(from) || !CanStand(to)) return null;
        if (Clear(from, to)) return from.DistanceTo(to) < .001f ? [] : [to];
        if (!CanReach(from, to)) return null;
        var costs = Enumerable.Repeat(float.PositiveInfinity, Count).ToArray();
        var parents = Enumerable.Repeat(-1, Count).ToArray(); var closed = new bool[Count];
        var open = new PriorityQueue<int, float>();
        foreach (var seed in Connections(from))
        { if (clearPeople?.Invoke(from, Point(seed)) == false) continue; costs[seed] = from.DistanceTo(Point(seed)); open.Enqueue(seed, costs[seed] + Point(seed).DistanceTo(to)); }
        var best = float.PositiveInfinity; var end = -1;
        while (open.TryDequeue(out var current, out var priority))
        {
            if (priority >= best) break;
            if (closed[current]) continue; closed[current] = true;
            var p = Point(current);
            if (Clear(p, to)) { best = costs[current] + p.DistanceTo(to); end = current; }
            foreach (var next in Neighbors(current))
            {
                if (closed[next] || clearPeople?.Invoke(p, Point(next)) == false) continue;
                var ancestor = parents[current]; var origin = ancestor < 0 ? from : Point(ancestor);
                var nextPoint = Point(next); var visible = Clear(origin, nextPoint);
                var parent = visible ? ancestor : current;
                var cost = visible ? (ancestor < 0 ? 0 : costs[ancestor]) + origin.DistanceTo(nextPoint) : costs[current] + p.DistanceTo(nextPoint);
                if (cost >= costs[next]) continue;
                parents[next] = parent; costs[next] = cost; open.Enqueue(next, cost + nextPoint.DistanceTo(to));
            }
        }
        if (end < 0) return null;
        var route = new List<Vector3> { to };
        for (var i = end; i >= 0; i = parents[i]) route.Add(Point(i));
        route.Reverse();
        var result = new List<Vector3>(); var anchor = from; var index = 0;
        while (index < route.Count)
        {
            var farthest = route.Count - 1;
            while (farthest > index && !Clear(anchor, route[farthest])) farthest--;
            anchor = route[farthest]; result.Add(anchor); index = farthest + 1;
        }
        return result;
    }

    public IEnumerable<Vector3> ViewingSpots(StoreState state, StoreItem item, bool waiting = false)
    {
        var rotation = Mathf.DegToRad(item.Rotation);
        var front = Vector3.Back.Rotated(Vector3.Up, rotation);
        var right = Vector3.Right.Rotated(Vector3.Up, rotation);
        var center = new Vector3(item.X, 0, item.Z);
        var surface = item.ParentId == 0 ? item : state.Items.FirstOrDefault(i => i.Id == item.ParentId) ?? item;
        var half = surface.Footprint / 2;
        var room = Math.Max(item.Product.Depth / 2, half.X * Math.Abs(front.X) + half.Y * Math.Abs(front.Z) + (surface.Position - item.Position).Dot(front));
        var width = Math.Clamp(item.Product.Width / 2 + .22f, .56f, 1.14f);
        // The mesh's local +Z is its front. Wider offsets share a display without looking from behind it.
        foreach (var extra in waiting ? new[] { .93f, 1.25f, .68f } : new[] { .62f, .92f, 1.23f })
        foreach (var offset in new[] { 0, -width, width, -width * 1.45f, width * 1.45f })
        {
            var forward = room + extra;
            if (Math.Abs(offset) > forward * 1.36f) continue;
            yield return center + front * forward + right * offset;
        }
    }

    public Vector3? ViewProduct(StoreState state, StoreItem item, Vector3 from, Func<Vector3, bool>? free = null, bool waiting = false)
    {
        Vector3? best = null;
        var nearest = float.PositiveInfinity;
        foreach (var point in ViewingSpots(state, item, waiting))
        {
            var distance = point.DistanceSquaredTo(from);
            if (distance >= nearest || free != null && !free(point) ||
                !ClearSegment(point, item.Position, _partitions) || !CanReach(from, point)) continue;
            best = point;
            nearest = distance;
        }
        return best;
    }

    public Vector3? Approach(StoreItem item, Vector3 from)
    {
        var h = item.Footprint / 2;
        ReadOnlySpan<Vector3> options = item.ParentId != 0
            ? [new(item.X, 0, item.Z + .9f), new(item.X, 0, item.Z - .9f), new(item.X + 1.4f, 0, item.Z), new(item.X - 1.4f, 0, item.Z)]
            : [new(item.X, 0, item.Z + h.Y + .5f), new(item.X + h.X + .5f, 0, item.Z), new(item.X, 0, item.Z - h.Y - .5f), new(item.X - h.X - .5f, 0, item.Z)];
        Vector3? best = null; var shortest = float.PositiveInfinity;
        foreach (var point in options)
        {
            var path = Path(from, point); if (path == null) continue;
            var length = 0f; var previous = from;
            foreach (var step in path) { length += previous.DistanceTo(step); previous = step; }
            if (length >= shortest) continue;
            best = point; shortest = length;
        }
        return best;
    }
}
