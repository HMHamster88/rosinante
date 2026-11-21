using Godot;
using Rosinante.Core.Physics;
using Rosinante.Weapons;

namespace Rosinante.Enemies;

public enum EnemyKind
{
    Drone,
    Spitter,
    Rammer,
    Elite,
}

/// <summary>Everything an enemy needs to decide and shoot, without owning the world.</summary>
public readonly struct EnemyContext
{
    public readonly Vector2 ShipPosition;
    public readonly CollisionWorld World;
    public readonly ProjectileSystem Projectiles;
    public readonly double Now;

    public EnemyContext(Vector2 shipPosition, CollisionWorld world, ProjectileSystem projectiles, double now)
    {
        ShipPosition = shipPosition;
        World = world;
        Projectiles = projectiles;
        Now = now;
    }
}

/// <summary>
/// Shared enemy body + bookkeeping. Behaviour lives in the subclass; the body is
/// a normal <see cref="ArcadeBody"/> so collision, knockback and projectile hits
/// are identical for every enemy (PLAN §8).
/// </summary>
public abstract class EnemyUnit
{
    public ArcadeBody Body { get; }
    public abstract EnemyKind Kind { get; }
    public abstract float ContactDamage { get; }
    public abstract int Xp { get; }

    public float Flash { get; set; }
    public float Speed { get; protected set; }

    protected EnemyUnit(CollisionWorld world, Vector2 position, float radius, float hp, float mass, float speed)
    {
        Speed = speed;
        Body = world.Add(new ArcadeBody
        {
            Position = position,
            Radius = radius,
            Mass = mass,
            Hp = hp,
            MaxHp = hp,
            Restitution = 0.12f,
            ExternalDecay = 2.5f,
            Layer = CollisionLayer.Enemy,
            Owner = this,
        });
    }

    public abstract void Update(double delta, in EnemyContext ctx);

    public void RegisterHit() => Flash = 1f;

    public void DecayFlash(double delta)
    {
        Flash = Mathf.Max(0f, Flash - (float)delta * 6f);
    }

    protected Vector2 ToShip(in EnemyContext ctx) => ctx.ShipPosition - Body.Position;
}
