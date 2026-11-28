using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Auto-aim for a single fixed mount. Each hardpoint picks the nearest enemy in
/// its own fan, then falls back to asteroids, so the weapon never has to spray
/// along an arc edge when the target sits behind the mount. On fire the mount
/// may instead pick one of the nearest few targets to spread its shots.
/// </summary>
public static class HardpointAim
{
    /// <summary>
    /// Aim for one mount: the nearest in-fan target when there is one, otherwise
    /// the centre of the fan. Returning the centre keeps a blocked mount stable
    /// while the hull rotates instead of flipping to the opposite arc edge.
    /// </summary>
    public static Vector2 Resolve(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle)
    {
        ArcadeBody? target = FindTarget(world, muzzle, range, arcCenter, arcHalfAngle);
        return target is null ? arcCenter : (target.Position - muzzle).Normalized();
    }

    public static ArcadeBody? FindTarget(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle)
    {
        return world.FindNearest(muzzle, range, CollisionLayer.Enemy,
                   body => IsValidTarget(body, muzzle, range, arcCenter, arcHalfAngle))
               ?? world.FindNearest(muzzle, range, CollisionLayer.Asteroid,
                   body => IsValidTarget(body, muzzle, range, arcCenter, arcHalfAngle));
    }

    /// <summary>
    /// One of the nearest <paramref name="limit"/> in-fan targets, chosen with
    /// <paramref name="random"/>. Enemies are preferred; asteroids are used only
    /// when no enemy is in the fan.
    /// </summary>
    public static ArcadeBody? PickTarget(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle, int limit, List<ArcadeBody> buffer,
        Random random)
    {
        FindTargets(world, muzzle, range, arcCenter, arcHalfAngle, limit, buffer);
        if (buffer.Count == 0) return null;
        return buffer[random.Next(buffer.Count)];
    }

    /// <summary>
    /// Collects up to <paramref name="limit"/> closest enemies in the fan, or
    /// asteroids when the fan has no enemy. Results are ordered by distance.
    /// </summary>
    public static void FindTargets(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle, int limit, List<ArcadeBody> results)
    {
        results.Clear();
        if (limit <= 0) return;

        Collect(world, muzzle, range, arcCenter, arcHalfAngle, CollisionLayer.Enemy,
            limit, results);
        if (results.Count == 0)
            Collect(world, muzzle, range, arcCenter, arcHalfAngle, CollisionLayer.Asteroid,
                limit, results);
    }

    public static bool IsValidTarget(ArcadeBody? body, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle)
    {
        if (body is null || !body.Alive) return false;
        if (muzzle.DistanceSquaredTo(body.Position) > range * range) return false;
        return InArc(muzzle, arcCenter, arcHalfAngle, body.Position);
    }

    public static bool InArc(Vector2 muzzle, Vector2 arcCenter, float arcHalfAngle,
        Vector2 point)
    {
        if (arcHalfAngle >= Mathf.Pi) return true;

        Vector2 direction = point - muzzle;
        if (direction.LengthSquared() < 1e-6f) return false;
        return Mathf.Abs(arcCenter.AngleTo(direction.Normalized())) <= arcHalfAngle;
    }

    private static void Collect(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle, CollisionLayer mask, int limit,
        List<ArcadeBody> results)
    {
        foreach (ArcadeBody body in world.Bodies)
        {
            if (!body.Alive || (body.Layer & mask) == 0) continue;
            if (!IsValidTarget(body, muzzle, range, arcCenter, arcHalfAngle)) continue;
            results.Add(body);
        }

        results.Sort((a, b) =>
            muzzle.DistanceSquaredTo(a.Position).CompareTo(muzzle.DistanceSquaredTo(b.Position)));
        if (results.Count > limit)
            results.RemoveRange(limit, results.Count - limit);
    }
}
