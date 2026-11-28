using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Auto-aim for a single fixed mount. Every mount has a full field of fire, so
/// the mount picks the nearest enemy in range, falls back to asteroids, and can
/// spread fire across the nearest few targets.
/// </summary>
public static class HardpointAim
{
    /// <summary>
    /// Aim for one mount: the nearest target when there is one, otherwise the
    /// ship's current aim direction.
    /// </summary>
    public static Vector2 Resolve(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 fallbackAim)
    {
        ArcadeBody? target = FindTarget(world, muzzle, range);
        if (target is not null)
        {
            Vector2 toTarget = target.Position - muzzle;
            if (toTarget.LengthSquared() > 1e-6f) return toTarget.Normalized();
        }

        return fallbackAim.LengthSquared() > 1e-6f ? fallbackAim.Normalized() : Vector2.Right;
    }

    public static ArcadeBody? FindTarget(CollisionWorld world, Vector2 muzzle, float range)
    {
        return world.FindNearest(muzzle, range, CollisionLayer.Enemy)
               ?? world.FindNearest(muzzle, range, CollisionLayer.Asteroid);
    }

    /// <summary>
    /// One of the nearest <paramref name="limit"/> targets, chosen with
    /// <paramref name="random"/>. Enemies are preferred; asteroids are used only
    /// when no enemy is in range.
    /// </summary>
    public static ArcadeBody? PickTarget(CollisionWorld world, Vector2 muzzle, float range,
        int limit, List<ArcadeBody> buffer, Random random)
    {
        FindTargets(world, muzzle, range, limit, buffer);
        if (buffer.Count == 0) return null;
        return buffer[random.Next(buffer.Count)];
    }

    /// <summary>
    /// Collects up to <paramref name="limit"/> closest enemies in range, or
    /// asteroids when no enemy is in range. Results are ordered by distance.
    /// </summary>
    public static void FindTargets(CollisionWorld world, Vector2 muzzle, float range,
        int limit, List<ArcadeBody> results)
    {
        results.Clear();
        if (limit <= 0) return;

        Collect(world, muzzle, range, CollisionLayer.Enemy, limit, results);
        if (results.Count == 0)
            Collect(world, muzzle, range, CollisionLayer.Asteroid, limit, results);
    }

    public static bool IsValidTarget(ArcadeBody? body, Vector2 muzzle, float range)
    {
        if (body is null || !body.Alive) return false;
        return muzzle.DistanceSquaredTo(body.Position) <= range * range;
    }

    private static void Collect(CollisionWorld world, Vector2 muzzle, float range,
        CollisionLayer mask, int limit, List<ArcadeBody> results)
    {
        foreach (ArcadeBody body in world.Bodies)
        {
            if (!body.Alive || (body.Layer & mask) == 0) continue;
            if (!IsValidTarget(body, muzzle, range)) continue;
            results.Add(body);
        }

        results.Sort((a, b) =>
            muzzle.DistanceSquaredTo(a.Position).CompareTo(muzzle.DistanceSquaredTo(b.Position)));
        if (results.Count > limit)
            results.RemoveRange(limit, results.Count - limit);
    }
}
