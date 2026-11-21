using System.Collections.Generic;
using Godot;

namespace Rosinante.Core.Physics;

/// <summary>
/// Uniform-grid broadphase. Bodies are inserted once, at their AABB centre;
/// queries expand by the largest body radius so a big asteroid still overlaps a
/// query whose rect only covers its own edge. That removes duplicates without
/// per-body cell bookkeeping.
/// </summary>
public sealed class SpatialGrid
{
    private readonly float _cellSize;
    private readonly Dictionary<long, List<ArcadeBody>> _cells = new();
    private readonly Stack<List<ArcadeBody>> _freeLists = new();
    private int _count;
    private float _maxRadius;

    public SpatialGrid(float cellSize = 128f)
    {
        _cellSize = Mathf.Max(16f, cellSize);
    }

    public void Clear()
    {
        foreach (var list in _cells.Values)
        {
            list.Clear();
            _freeLists.Push(list);
        }
        _cells.Clear();
        _count = 0;
        _maxRadius = 0f;
    }

    public void Rebuild(IReadOnlyList<ArcadeBody> bodies)
    {
        Clear();

        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            if (!body.Alive) continue;

            _maxRadius = Mathf.Max(_maxRadius, body.Radius + body.HalfSegment);
            CellOf(body.Position).Add(body);
            _count++;
        }
    }

    public void Query(Rect2 area, List<ArcadeBody> results)
    {
        if (_maxRadius > 0f)
            area = area.Grow(_maxRadius);

        int minX = CellIndex(area.Position.X);
        int minY = CellIndex(area.Position.Y);
        int maxX = CellIndex(area.End.X);
        int maxY = CellIndex(area.End.Y);

        // Guard against absurd rects (e.g. a huge segment) turning into a scan.
        long cells = (long)(maxX - minX + 1) * (maxY - minY + 1);
        if (cells > 4096)
        {
            foreach (var list in _cells.Values) results.AddRange(list);
            return;
        }

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                if (_cells.TryGetValue(Key(x, y), out var list)) results.AddRange(list);
            }
        }
    }

    public int BodyCount => _count;

    private List<ArcadeBody> CellOf(Vector2 position)
    {
        long key = Key(CellIndex(position.X), CellIndex(position.Y));
        if (_cells.TryGetValue(key, out var list)) return list;

        list = _freeLists.Count > 0 ? _freeLists.Pop() : new List<ArcadeBody>(8);
        _cells[key] = list;
        return list;
    }

    private int CellIndex(float value) => (int)Mathf.Floor(value / _cellSize);

    private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
}
