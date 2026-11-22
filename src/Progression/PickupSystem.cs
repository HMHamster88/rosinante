using System;
using Godot;

namespace Rosinante.Progression;

/// <summary>
/// XP orbs (PLAN §6): drift briefly, then fly straight into the ship once inside
/// the magnet radius. Homing has no sideways inertia, so orbs cannot loop around
/// the hull or take several seconds to close.
/// </summary>
public sealed class PickupSystem
{
    public const int MaxOrbs = 600;
    public const float CollectRadius = 28f;
    public const float MagnetMaxSpeed = 900f;

    /// <summary>After this long, an orb homes in regardless of magnet radius.</summary>
    public const float HomingDelaySeconds = 3f;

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
                // No lateral inertia in the magnet: fly straight at the ship.
                orb.Velocity = toShip / distance * MagnetMaxSpeed;
                orb.Position = orb.Position.MoveToward(shipPosition, MagnetMaxSpeed * dt);
            }
            else
            {
                orb.Velocity *= Mathf.Exp(-2f * dt);
                orb.Position += orb.Velocity * dt;
            }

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
