using Godot;

namespace Rosinante.Core.Physics;

/// <summary>
/// Capsule/circle narrowphase (PLAN §7.4). A capsule is a core segment plus a
/// radius; every shape in the game is a degenerate case of that, so one distance
/// routine handles ship-vs-rock, shot-vs-ship and everything in between.
/// </summary>
public static class CapsuleHit
{
    public static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        if (lengthSquared <= 1e-8f) return a;

        float t = Mathf.Clamp((point - a).Dot(ab) / lengthSquared, 0f, 1f);
        return a + ab * t;
    }

    /// <summary>
    /// Closest points between two segments (Ericson, Real-Time Collision Detection
    /// 5.1.9). Used for capsule-vs-capsule and for segment-vs-capsule queries.
    /// </summary>
    public static void ClosestPointsSegmentSegment(
        Vector2 p1, Vector2 q1, Vector2 p2, Vector2 q2,
        out Vector2 c1, out Vector2 c2)
    {
        Vector2 d1 = q1 - p1;
        Vector2 d2 = q2 - p2;
        Vector2 r = p1 - p2;

        float a = d1.Dot(d1);
        float e = d2.Dot(d2);
        float f = d2.Dot(r);
        const float epsilon = 1e-8f;

        float s, t;

        if (a <= epsilon && e <= epsilon)
        {
            c1 = p1;
            c2 = p2;
            return;
        }

        if (a <= epsilon)
        {
            s = 0f;
            t = Mathf.Clamp(f / e, 0f, 1f);
        }
        else
        {
            float c = d1.Dot(r);
            if (e <= epsilon)
            {
                t = 0f;
                s = Mathf.Clamp(-c / a, 0f, 1f);
            }
            else
            {
                float b = d1.Dot(d2);
                float denominator = a * e - b * b;

                s = denominator > epsilon ? Mathf.Clamp((b * f - c * e) / denominator, 0f, 1f) : 0f;
                t = (b * s + f) / e;

                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp(-c / a, 0f, 1f);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp((b - c) / a, 0f, 1f);
                }
            }
        }

        c1 = p1 + d1 * s;
        c2 = p2 + d2 * t;
    }

    /// <summary>Closest points between the core shapes (point or segment) of two bodies.</summary>
    public static float CoreDistanceSquared(ArcadeBody a, ArcadeBody b, out Vector2 coreA, out Vector2 coreB)
    {
        if (!a.IsCapsule && !b.IsCapsule)
        {
            coreA = a.Position;
            coreB = b.Position;
            return coreA.DistanceSquaredTo(coreB);
        }

        if (!a.IsCapsule)
        {
            coreA = a.Position;
            coreB = ClosestPointOnSegment(a.Position, b.SegmentA, b.SegmentB);
            return coreA.DistanceSquaredTo(coreB);
        }

        if (!b.IsCapsule)
        {
            coreA = ClosestPointOnSegment(b.Position, a.SegmentA, a.SegmentB);
            coreB = b.Position;
            return coreA.DistanceSquaredTo(coreB);
        }

        ClosestPointsSegmentSegment(a.SegmentA, a.SegmentB, b.SegmentA, b.SegmentB,
            out coreA, out coreB);
        return coreA.DistanceSquaredTo(coreB);
    }

    public static bool Overlap(ArcadeBody a, ArcadeBody b, out Vector2 normal, out float penetration)
    {
        float distanceSquared = CoreDistanceSquared(a, b, out Vector2 coreA, out Vector2 coreB);
        float radiusSum = a.Radius + b.Radius;

        if (distanceSquared > radiusSum * radiusSum)
        {
            normal = Vector2.Zero;
            penetration = 0f;
            return false;
        }

        float distance = Mathf.Sqrt(distanceSquared);

        if (distance > 1e-5f)
        {
            // Normal points from B toward A: A is pushed along +normal.
            normal = (coreA - coreB) / distance;
        }
        else
        {
            // Coincident cores: fall back to centre separation, then up.
            Vector2 fallback = a.Position - b.Position;
            normal = fallback.LengthSquared() > 1e-6f ? fallback.Normalized() : Vector2.Up;
        }

        penetration = radiusSum - distance;
        return true;
    }

    /// <summary>Distance from a body's core to a segment (for beam / swept queries).</summary>
    public static float DistanceSquaredSegmentToBody(Vector2 from, Vector2 to, ArcadeBody body)
    {
        if (!body.IsCapsule)
            return CircleHit.DistanceSquaredPointSegment(body.Position, from, to);

        ClosestPointsSegmentSegment(from, to, body.SegmentA, body.SegmentB,
            out Vector2 onSegment, out Vector2 onBody);
        return onSegment.DistanceSquaredTo(onBody);
    }
}
