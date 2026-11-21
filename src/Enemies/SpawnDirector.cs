using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;
using Rosinante.Weapons;

namespace Rosinante.Enemies;

/// <summary>
/// Music-driven spawner (PLAN §9): budget = base(time) * (0.6 + 0.8 * intensity),
/// so quiet breakdowns breathe and drum fills escalate.
/// </summary>
public sealed class SpawnDirector
{
    public const int MaxEnemies = 80;

    public IReadOnlyList<EnemyUnit> Enemies => _enemies;
    public int Kills { get; private set; }
    public float SpawnRate { get; private set; }
    public float Intensity { get; private set; }

    /// <summary>Raised once when an enemy dies, before its body is removed.</summary>
    public Action<EnemyUnit>? EnemyKilled;

    private readonly List<EnemyUnit> _enemies = new();
    private Random _random = new(20261121);    private double _spawnAccumulator;
    private double _eliteTimer;

    public void Update(double delta, double now, float intensity, Vector2 shipPos,
        CollisionWorld world, ProjectileSystem projectiles)
    {
        Intensity = intensity;

        double minutes = now / 60.0;
        double baseRate = 1.2 + 0.15 * minutes;
        SpawnRate = (float)Math.Clamp(baseRate * (0.55 + 0.9 * intensity), 0.5, 8.0);

        _spawnAccumulator += SpawnRate * delta;
        while (_spawnAccumulator >= 1.0 && _enemies.Count < MaxEnemies)
        {
            _spawnAccumulator -= 1.0;
            SpawnEnemy(ChooseKind(now), shipPos, world);
        }
        if (_spawnAccumulator > 4.0) _spawnAccumulator = 4.0;

        if (now > 180.0 && now - _eliteTimer > 60.0)
        {
            _eliteTimer = now;
            SpawnEnemy(EnemyKind.Elite, shipPos, world);
        }

        var ctx = new EnemyContext(shipPos, world, projectiles, now);

        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            var enemy = _enemies[i];

            if (!enemy.Body.Alive)
            {
                Kills++;
                EnemyKilled?.Invoke(enemy);
                world.Remove(enemy.Body);
                _enemies.RemoveAt(i);
                continue;
            }

            // Cull stragglers so the field never fills with irrelevant bodies.
            if (shipPos.DistanceSquaredTo(enemy.Body.Position) > 1800f * 1800f)
            {
                world.Remove(enemy.Body);
                _enemies.RemoveAt(i);
                continue;
            }

            enemy.Update(delta, ctx);
            enemy.DecayFlash(delta);
        }
    }

    public void Reset(CollisionWorld world)
    {
        foreach (var enemy in _enemies) world.Remove(enemy.Body);
        _enemies.Clear();
        _spawnAccumulator = 0;
        _eliteTimer = 0;
        Kills = 0;
        SpawnRate = 0;
        _random = new Random(20261121);
    }

    /// <summary>Debug-only spawn at an exact position (stress tests).</summary>
    public void DebugSpawn(EnemyKind kind, Vector2 position, CollisionWorld world)
        => _enemies.Add(EnemyFactory.Create(kind, world, position, _random));

    private EnemyKind ChooseKind(double now)
    {
        double roll = _random.NextDouble();

        if (now < 45.0) return EnemyKind.Drone;
        if (now < 120.0) return roll < 0.7 ? EnemyKind.Drone : EnemyKind.Spitter;
        if (now < 200.0) return roll < 0.55 ? EnemyKind.Drone : roll < 0.85 ? EnemyKind.Spitter : EnemyKind.Rammer;
        return roll < 0.45 ? EnemyKind.Drone : roll < 0.75 ? EnemyKind.Spitter : EnemyKind.Rammer;
    }

    private void SpawnEnemy(EnemyKind kind, Vector2 shipPos, CollisionWorld world)
    {
        float angle = (float)_random.NextDouble() * Mathf.Tau;
        float radius = 750f + (float)_random.NextDouble() * 200f;
        Vector2 position = shipPos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

        _enemies.Add(EnemyFactory.Create(kind, world, position, _random));
    }
}
