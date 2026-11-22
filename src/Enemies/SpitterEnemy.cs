using Godot;

namespace Rosinante.Enemies;

/// <summary>Keeps a firing ring at ~260 px and lobs slow plasma at the ship.</summary>
public sealed class SpitterEnemy : EnemyUnit
{
    private const double ShotInterval = 2.0;
    private const double ChargeSeconds = 0.55;
    private const float PreferredRange = 260f;

    private readonly double _firstShotAt;
    private double _nextShot;

    public override EnemyKind Kind => EnemyKind.Spitter;
    public override float ContactDamage => 6f;
    public override int Xp => 2;

    /// <summary>0..1 glow ramp over the last half second before a plasma shot.</summary>
    public float Charge01(double now)
    {
        double remaining = _nextShot - now;
        if (remaining < 0.0 || remaining > ChargeSeconds) return 0f;
        return Mathf.Clamp(1f - (float)(remaining / ChargeSeconds), 0f, 1f);
    }

    public SpitterEnemy(Core.Physics.CollisionWorld world, Vector2 position, float firstShotDelay)
        : base(world, position, radius: 14f, hp: 30f, mass: 0.8f, speed: 70f)
    {
        _firstShotAt = firstShotDelay;
        _nextShot = firstShotDelay;
    }

    public override void Update(double delta, in EnemyContext ctx)
    {
        Vector2 toShip = ToShip(ctx);
        float distance = toShip.Length();
        if (distance < 1f) return;

        Vector2 radial = toShip / distance;
        Vector2 tangent = radial.Orthogonal();

        if (distance > PreferredRange + 40f) Body.Velocity = radial * Speed;
        else if (distance < PreferredRange - 40f) Body.Velocity = -radial * Speed;
        else Body.Velocity = tangent * (Speed * 0.6f);

        if (ctx.Now < _nextShot || distance > 650f) return;

        _nextShot = ctx.Now + ShotInterval;
        Vector2 muzzle = Body.Position + radial * 14f;
        ctx.Projectiles.FireBolt(muzzle, radial, 240f, 6f, 3.5f, 4f, 0, hostile: true);
    }
}
