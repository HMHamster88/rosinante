using System;
using Godot;

namespace Rosinante.Core.Physics;

public enum BodyShape
{
    Circle,
    Capsule,
}

[Flags]
public enum CollisionLayer
{
    None = 0,
    Ship = 1 << 0,
    Enemy = 1 << 1,
    Asteroid = 1 << 2,
    PlayerShot = 1 << 3,
    EnemyShot = 1 << 4,
    Pickup = 1 << 5,
}

/// <summary>
/// Kinematic arcade body (PLAN §7.3). No Godot node, no physics server: a flat
/// object the world integrates, which is what makes collisions testable without
/// a scene tree.
///
/// <see cref="Velocity"/> is intentional movement (input, AI). Impulses —
/// recoil, knockback, blasts — live in <see cref="ExternalVelocity"/> so a
/// controller that rewrites Velocity every tick cannot erase them.
/// </summary>
public sealed class ArcadeBody
{
    public Vector2 Position;
    public Vector2 Velocity;
    public Vector2 ExternalVelocity;

    public float Radius = 10f;
    public BodyShape Shape = BodyShape.Circle;

    /// <summary>Capsule half-length; the core segment is Position ± Dir * HalfSegment.</summary>
    public float HalfSegment;
    public float Heading;

    public float Mass = 1f;
    public float Restitution = 0.15f;
    public float ExternalDecay = 4f;

    public CollisionLayer Layer = CollisionLayer.Enemy;

    public float Hp = 1f;
    public float MaxHp = 1f;
    public bool Alive = true;

    /// <summary>Gameplay owner (weapon, unit, player) — opaque to the physics layer.</summary>
    public object? Owner;

    public int Id { get; internal set; }

    public bool IsCapsule => Shape == BodyShape.Capsule;

    public Vector2 TotalVelocity => Velocity + ExternalVelocity;

    public Vector2 Direction => new(Mathf.Cos(Heading), Mathf.Sin(Heading));

    public Vector2 SegmentA => IsCapsule ? Position - Direction * HalfSegment : Position;

    public Vector2 SegmentB => IsCapsule ? Position + Direction * HalfSegment : Position;

    /// <summary>Capsule endpoints in world space, for debug drawing and tests.</summary>
    public (Vector2 A, Vector2 B) Core => (SegmentA, SegmentB);

    public void ApplyImpulse(Vector2 impulse)
    {
        if (Mass <= 0f) return;
        ExternalVelocity += impulse / Mass;
    }

    public void ClampExternal(float maxSpeed)
    {
        if (ExternalVelocity.LengthSquared() > maxSpeed * maxSpeed)
            ExternalVelocity = ExternalVelocity.Normalized() * maxSpeed;
    }

    public bool Damage(float amount)
    {
        if (!Alive) return false;

        Hp -= amount;
        if (Hp > 0f) return false;

        Hp = 0f;
        Alive = false;
        return true;
    }

    /// <summary>World-space AABB, accounting for capsule orientation.</summary>
    public Rect2 ComputeAabb()
    {
        Vector2 half = IsCapsule
            ? new Vector2(Mathf.Abs(Mathf.Cos(Heading)), Mathf.Abs(Mathf.Sin(Heading))) * HalfSegment
            : Vector2.Zero;

        Vector2 extent = half + new Vector2(Radius, Radius);
        return new Rect2(Position - extent, extent * 2f);
    }
}
