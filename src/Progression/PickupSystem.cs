using System;
using Godot;

namespace Rosinante.Progression;

/// <summary>
/// XP orbs (PLAN §6): drift, then accelerate toward the ship inside the magnet
/// radius. No physics bodies — they only need distance checks.
/// </summary>
public sealed class PickupSystem
{
    public const int MaxOrbs = 600;
    public const float CollectRadius = 22f;
    public const float MagnetAcceleration = 1400f;
    public const float MagnetMaxSpeed = 700f;

    /// <summary>After this long, an orb homes in regardless of magnet radius.</summary>
    public const float HomingDelaySeconds = 6f;

    public struct Orb
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public int Value;
        public float Age;
        public bool Active;
    }

    public readonly Orb[] Orbs = new Orb[MaxOrbs];
    public int ActiveCount { get; private set; }
    public int Spawned { get; private set; }
    public int Collected { get; private set; }

    private int _next;

    public void Spawn(Vector2 position, int value, Random random)
    {
        int index = FindFree();
        float angle = (float)random.NextDouble() * Mathf.Tau;
        float speed = 30f + (float)random.NextDouble() * 80f;

        Orbs[index] = new Orb
        {
            Position = position,
            Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
            Value = Mathf.Max(1, value),
            Active = true,
        };

        _next = (index + 1) % MaxOrbs;
        Spawned++;
    }

    /// <summary>Moves orbs, collects the ones that reach the ship, returns XP gained.</summary>
    public int Step(double delta, Vector2 shipPosition, float magnetRadius, Action<int>? onCollect = null)
    {
        float dt = (float)delta;
        int gained = 0;
        ActiveCount = 0;

        for (int i = 0; i < MaxOrbs; i++)
        {
            ref Orb orb = ref Orbs[i];
            if (!orb.Active) continue;

            orb.Age += dt;

            Vector2 toShip = shipPosition - orb.Position;
            float distance = toShip.Length();
            bool homing = orb.Age >= HomingDelaySeconds;

            if ((distance < magnetRadius || homing) && distance > 0.01f)
            {
                orb.Velocity += toShip / distance * (MagnetAcceleration * dt);
                if (orb.Velocity.Length() > MagnetMaxSpeed)
                    orb.Velocity = orb.Velocity.Normalized() * MagnetMaxSpeed;
            }
            else
            {
                orb.Velocity *= Mathf.Exp(-2f * dt);
            }

            orb.Position += orb.Velocity * dt;

            if (orb.Position.DistanceSquaredTo(shipPosition) <= CollectRadius * CollectRadius)
            {
                orb.Active = false;
                gained += orb.Value;
                Collected++;
                onCollect?.Invoke(orb.Value);
                continue;
            }

            if (orb.Position.LengthSquared() > 3000f * 3000f)
            {
                orb.Active = false;
                continue;
            }

            ActiveCount++;
        }

        return gained;
    }

    public void Reset()
    {
        for (int i = 0; i < MaxOrbs; i++) Orbs[i].Active = false;
        ActiveCount = 0;
        Spawned = 0;
        Collected = 0;
        _next = 0;
    }

    private int FindFree()
    {
        for (int attempt = 0; attempt < MaxOrbs; attempt++)
        {
            int index = (_next + attempt) % MaxOrbs;
            if (!Orbs[index].Active) return index;
        }

        return _next;
    }
}
