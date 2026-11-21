using Godot;

namespace Rosinante.Core.Physics;

/// <summary>
/// Circle/segment intersection helpers. Everything collides as a circle in M1;
/// the ship capsule lands in M2 on top of these primitives.
/// </summary>
public static class CircleHit
{
    /// <summary>
    /// Squared distance from <paramref name="point"/> to segment AB. Squared to
    /// avoid a sqrt in the narrowphase.
    /// </summary>
    public static float DistanceSquaredPointSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        if (lengthSquared <= 1e-8f)
            return point.DistanceSquaredTo(a);

        float t = Mathf.Clamp((point - a).Dot(ab) / lengthSquared, 0f, 1f);
        Vector2 closest = a + ab * t;
        return point.DistanceSquaredTo(closest);
    }

    /// <summary>
    /// Swept test: does the segment travelled by a projectile this tick touch the
    /// circle? Catches fast bullets that would skip a target between frames.
    /// </summary>
    public static bool SegmentIntersectsCircle(Vector2 from, Vector2 to, Vector2 center, float radius)
    {
        float sum = radius;
        return DistanceSquaredPointSegment(center, from, to) <= sum * sum;
    }

    /// <summary>Point-in-circle, used for slower movers (enemy shots vs. ship).</summary>
    public static bool CircleIntersectsCircle(Vector2 a, float radiusA, Vector2 b, float radiusB)
    {
        float sum = radiusA + radiusB;
        return a.DistanceSquaredTo(b) <= sum * sum;
    }
}
