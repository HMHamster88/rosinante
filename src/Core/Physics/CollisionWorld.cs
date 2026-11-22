using System;
using System.Collections.Generic;
using Godot;

namespace Rosinante.Core.Physics;

public readonly struct Impact
{
    public readonly ArcadeBody A;
    public readonly ArcadeBody B;

    /// <summary>Closing speed along the contact normal, px/s.</summary>
    public readonly float Speed;

    /// <summary>Unit normal pointing from B toward A.</summary>
    public readonly Vector2 Normal;

    public Impact(ArcadeBody a, ArcadeBody b, float speed, Vector2 normal)
    {
        A = a;
        B = b;
        Speed = speed;
        Normal = normal;
    }
}

/// <summary>
/// Kinematic collision world (PLAN §7.2). Owns integration, broadphase and
/// impulse resolution for solid bodies. Projectiles are not solid and are
/// handled by <see cref="Weapons.ProjectileSystem"/> using this world's queries.
/// </summary>
public sealed class CollisionWorld
{
    public readonly List<ArcadeBody> Bodies = new(128);

    private readonly SpatialGrid _grid = new(128f);
    private readonly List<ArcadeBody> _neighbors = new(32);
    private int _nextId = 1;

    public Action<Impact>? OnImpact;

    /// <summary>Broadphase pair tests performed in the last step (debug/stat).</summary>
    public int PairChecks { get; private set; }

    /// <summary>Impacts resolved in the last step.</summary>
    public int ImpactCount { get; private set; }

    public ArcadeBody Add(ArcadeBody body)
    {
        body.Id = _nextId++;
        Bodies.Add(body);
        return body;
    }

    public void Step(float dt)
    {
        PairChecks = 0;
        ImpactCount = 0;

        for (int i = 0; i < Bodies.Count; i++)
        {
            var body = Bodies[i];
            if (!body.Alive) continue;

            body.Position += (body.Velocity + body.ExternalVelocity) * dt;
            body.ExternalVelocity *= Mathf.Exp(-body.ExternalDecay * dt);
        }

        RebuildGrid();

        for (int i = 0; i < Bodies.Count; i++)
        {
            var a = Bodies[i];
            if (!a.Alive) continue;

            _neighbors.Clear();
            _grid.Query(a.ComputeAabb(), _neighbors);

            foreach (var b in _neighbors)
            {
                // Each unordered pair once, by creation id.
                if (b.Id <= a.Id) continue;
                if (!b.Alive) continue;
                if (!SolidPair(a.Layer, b.Layer)) continue;

                PairChecks++;
                if (!CapsuleHit.Overlap(a, b, out Vector2 normal, out float penetration)) continue;

                Resolve(a, b, normal, penetration);
            }
        }
    }

    public void Remove(ArcadeBody body)
    {
        Bodies.Remove(body);
    }

    public void RebuildGrid() => _grid.Rebuild(Bodies);

    /// <summary>Bodies whose core lies within <paramref name="range"/> of a segment.</summary>
    public void QuerySegmentBodies(Vector2 from, Vector2 to, List<ArcadeBody> results)
    {
        Vector2 min = new(Mathf.Min(from.X, to.X), Mathf.Min(from.Y, to.Y));
        Vector2 max = new(Mathf.Max(from.X, to.X), Mathf.Max(from.Y, to.Y));
        _grid.Query(new Rect2(min, max - min), results);
    }

    public void QueryCircle(Vector2 center, float radius, List<ArcadeBody> results)
    {
        _grid.Query(new Rect2(center - new Vector2(radius, radius), new Vector2(radius, radius) * 2f), results);
    }

    public ArcadeBody? FindNearest(Vector2 from, float range, CollisionLayer mask,
        Func<ArcadeBody, bool>? filter = null)
    {
        ArcadeBody? best = null;
        float bestDistanceSquared = range * range;

        foreach (var body in Bodies)
        {
            if (!body.Alive || (body.Layer & mask) == 0) continue;
            if (filter is not null && !filter(body)) continue;

            float distanceSquared = from.DistanceSquaredTo(body.Position);
            if (distanceSquared > bestDistanceSquared) continue;

            bestDistanceSquared = distanceSquared;
            best = body;
        }

        return best;
    }

    public int CountAlive(CollisionLayer layer)
    {
        int count = 0;
        foreach (var body in Bodies)
            if (body.Alive && body.Layer == layer) count++;
        return count;
    }

    /// <summary>
    /// Which layer pairs have physical response. Shots and pickups are resolved
    /// by their own systems; asteroids and enemies are mutually solid so the rock
    /// field can shove drones around (PLAN §7.4).
    /// </summary>
    public static bool SolidPair(CollisionLayer a, CollisionLayer b)
    {
        if (a == b) return a is CollisionLayer.Enemy or CollisionLayer.Asteroid;

        bool aHazard = a is CollisionLayer.Enemy or CollisionLayer.Asteroid;
        bool bHazard = b is CollisionLayer.Enemy or CollisionLayer.Asteroid;

        if (a == CollisionLayer.Ship) return bHazard;
        if (b == CollisionLayer.Ship) return aHazard;

        return aHazard && bHazard;
    }

    private void Resolve(ArcadeBody a, ArcadeBody b, Vector2 normal, float penetration)
    {
        float inverseA = a.Mass > 0f ? 1f / a.Mass : 0f;
        float inverseB = b.Mass > 0f ? 1f / b.Mass : 0f;
        float inverseSum = inverseA + inverseB;
        if (inverseSum <= 0f) return;

        // Split positional correction by inverse mass so a heavy rock barely moves.
        a.Position += normal * (penetration * inverseA / inverseSum);
        b.Position -= normal * (penetration * inverseB / inverseSum);

        float closingSpeed = -(a.TotalVelocity - b.TotalVelocity).Dot(normal);
        if (closingSpeed <= 0f) return;

        float restitution = Mathf.Min(a.Restitution, b.Restitution);
        float impulse = (1f + restitution) * closingSpeed / inverseSum;

        // Impulses go to ExternalVelocity: intentional velocity stays owned by
        // the controller/AI, so a rewrite next tick cannot erase knockback.
        a.ExternalVelocity += normal * (impulse * inverseA);
        b.ExternalVelocity -= normal * (impulse * inverseB);

        ImpactCount++;
        OnImpact?.Invoke(new Impact(a, b, closingSpeed, normal));
    }
}
