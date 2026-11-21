using Godot;

namespace Rosinante.Enemies;

/// <summary>Straight-line chaser. Cheap, plentiful, the baseline pressure.</summary>
public sealed class DroneEnemy : EnemyUnit
{
    public override EnemyKind Kind => EnemyKind.Drone;
    public override float ContactDamage => 8f;
    public override int Xp => 1;

    public DroneEnemy(Core.Physics.CollisionWorld world, Vector2 position)
        : base(world, position, radius: 12f, hp: 18f, mass: 0.6f, speed: 130f)
    {
    }

    public override void Update(double delta, in EnemyContext ctx)
    {
        Vector2 toShip = ToShip(ctx);
        if (toShip.LengthSquared() < 1f) return;

        Body.Velocity = toShip.Normalized() * Speed;
    }
}
