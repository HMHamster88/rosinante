using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Enemies;

public static class EnemyFactory
{
    public static EnemyUnit Create(EnemyKind kind, CollisionWorld world, Vector2 position, System.Random random)
    {
        float phase = 1.0f + (float)random.NextDouble() * 2.0f;

        return kind switch
        {
            EnemyKind.Drone => new DroneEnemy(world, position),
            EnemyKind.Spitter => new SpitterEnemy(world, position, phase),
            EnemyKind.Rammer => new RammerEnemy(world, position),
            EnemyKind.Elite => new EliteEnemy(world, position, phase),
            _ => new DroneEnemy(world, position),
        };
    }
}
