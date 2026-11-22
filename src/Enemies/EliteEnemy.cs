using Godot;

namespace Rosinante.Enemies;

/// <summary>Tanky orbiter with a three-shot spread. The run's first real threat.</summary>
public sealed class EliteEnemy : EnemyUnit
{
    private const double ShotInterval = 2.5;
    private const double ChargeSeconds = 0.7;
    private const float OrbitRadius = 340f;

    private double _nextShot;

    public override EnemyKind Kind => EnemyKind.Elite;
    public override float ContactDamage => 10f;
    public override int Xp => 12;

    /// <summary>0..1 pod glow ramp before the three-shot spread leaves the ship.</summary>
    public float Charge01(double now)
    {
        double remaining = _nextShot - now;
        if (remaining < 0.0 || remaining > ChargeSeconds) return 0f;
        return Mathf.Clamp(1f - (float)(remaining / ChargeSeconds), 0f, 1f);
    }

    public EliteEnemy(Core.Physics.CollisionWorld world, Vector2 position, float firstShotDelay)
        : base(world, position, radius: 26f, hp: 220f, mass: 3.2f, speed: 90f)
    {
        _nextShot = firstShotDelay;
    }

    public override void Update(double delta, in EnemyContext ctx)
    {
        Vector2 toShip = ToShip(ctx);
        float distance = toShip.Length();
        if (distance < 1f) return;

        Vector2 radial = toShip / distance;
        Vector2 tangent = radial.Orthogonal();
        float radialError = distance - OrbitRadius;

        Vector2 desired = tangent * Speed - radial * (radialError * 1.6f);
        if (desired.Length() > 200f) desired = desired.Normalized() * 200f;
        Body.Velocity = desired;

        if (ctx.Now < _nextShot || distance > 900f) return;

        _nextShot = ctx.Now + ShotInterval;
        Vector2 muzzle = Body.Position + radial * 26f;

        foreach (float offset in new[] { -0.16f, 0f, 0.16f })
        {
            Vector2 direction = radial.Rotated(offset);
            ctx.Projectiles.FireBolt(muzzle, direction, 280f, 8f, 3.0f, 5f, 0, hostile: true);
        }
    }
}
