using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Hazards;

/// <summary>
/// Maintains a density band of rocks around the ship, split-aware. Density goes
/// up when the music is quiet, per PLAN §9 — rocks are the pressure in breakdowns.
/// </summary>
public sealed class AsteroidField
{
    public IReadOnlyList<Asteroid> Asteroids => _asteroids;
    public int Spawned { get; private set; }

    /// <summary>Raised once when a rock is destroyed, before it splits.</summary>
    public Action<Asteroid>? AsteroidDestroyed;

    private readonly List<Asteroid> _asteroids = new();
    private Random _random = new(424242);
    private double _spawnTimer;
    private float _lastIntensity;

    public void Update(double delta, double now, float intensity, Vector2 shipPos, CollisionWorld world)
    {
        _lastIntensity = intensity;

        for (int i = _asteroids.Count - 1; i >= 0; i--)
        {
            var asteroid = _asteroids[i];
            asteroid.Decay(delta);

            if (!asteroid.Body.Alive)
            {
                AsteroidDestroyed?.Invoke(asteroid);
                if (asteroid.Size > 0) Split(asteroid, world);
                world.Remove(asteroid.Body);
                _asteroids.RemoveAt(i);
                continue;
            }

            if (shipPos.DistanceSquaredTo(asteroid.Body.Position) > 2000f * 2000f)
            {
                world.Remove(asteroid.Body);
                _asteroids.RemoveAt(i);
            }
        }

        int target = Mathf.RoundToInt((6f + (float)now / 60f * 2f) * (1.25f - 0.6f * intensity));
        target = Mathf.Clamp(target, 5, 18);

        _spawnTimer += delta;
        if (_asteroids.Count >= target || _spawnTimer < 0.8) return;

        _spawnTimer = 0.0;
        SpawnLarge(shipPos, world);
    }

    public void Reset(CollisionWorld world)
    {
        foreach (var asteroid in _asteroids) world.Remove(asteroid.Body);
        _asteroids.Clear();
        _spawnTimer = 0;
        Spawned = 0;
        _random = new Random(424242);
    }

    /// <summary>Debug-only spawn at an exact position (stress tests).</summary>
    public void DebugSpawn(Vector2 position, CollisionWorld world, int size)
    {
        float angle = (float)_random.NextDouble() * Mathf.Tau;
        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        _asteroids.Add(new Asteroid(world, position, direction * 40f, size, _random));
    }

    private void SpawnLarge(Vector2 shipPos, CollisionWorld world)
    {
        float angle = (float)_random.NextDouble() * Mathf.Tau;
        float radius = 650f + (float)_random.NextDouble() * 350f;
        Vector2 position = shipPos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

        float speed = 40f + (float)_random.NextDouble() * 50f;
        Vector2 direction = new Vector2(Mathf.Cos(angle + Mathf.Pi), Mathf.Sin(angle + Mathf.Pi));

        int size = _random.NextDouble() < 0.25 ? 1 : 2;
        _asteroids.Add(new Asteroid(world, position, direction * speed, size, _random));
        Spawned++;
    }

    private void Split(Asteroid parent, CollisionWorld world)
    {
        int childSize = parent.Size - 1;
        Vector2 velocity = parent.Body.Velocity;
        float speed = velocity.Length() * 1.15f + 25f;

        for (int i = 0; i < 2; i++)
        {
            float angle = velocity.Angle() + (i == 0 ? -0.5f : 0.5f);
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 position = parent.Body.Position + direction.Orthogonal() * (i == 0 ? -12f : 12f);

            _asteroids.Add(new Asteroid(world, position, direction * speed, childSize, _random));
            Spawned++;
        }
    }

    public float Intensity => _lastIntensity;
}
