using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;
using Rosinante.Enemies;

namespace Rosinante.Weapons;

/// <summary>
/// Pooled projectile renderer/simulator for M1. Uses swept segment tests so a
/// 1400 px/s bolt cannot tunnel through a 16 px target (PLAN §7.4). M2 replaces
/// this with the pooled weapon/projectile system, keeping the same sweep.
/// </summary>
public partial class ProjectileLayer : Node2D
{
    private const int MaxBolts = 256;
    private static readonly Color BoltColor = new("9ff5ff");

    private struct Bolt
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public bool Active;
    }

    private readonly Bolt[] _bolts = new Bolt[MaxBolts];
    private int _next;

    public IReadOnlyList<DummyTarget> Targets { get; set; } = System.Array.Empty<DummyTarget>();
    public int DamagePerHit = 4;

    public int ActiveCount { get; private set; }
    public long Hits { get; private set; }
    public long Kills => CountKills();

    public void Fire(Vector2 position, Vector2 direction, float speed, float life)
    {
        for (int attempt = 0; attempt < MaxBolts; attempt++)
        {
            int index = (_next + attempt) % MaxBolts;
            if (_bolts[index].Active) continue;

            _bolts[index] = new Bolt
            {
                Position = position,
                Velocity = direction * speed,
                Life = life,
                Active = true,
            };
            _next = (index + 1) % MaxBolts;
            return;
        }

        // Pool exhausted: overwrite the oldest slot rather than dropping the shot.
        _bolts[_next] = new Bolt
        {
            Position = position,
            Velocity = direction * speed,
            Life = life,
            Active = true,
        };
        _next = (_next + 1) % MaxBolts;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        ActiveCount = 0;

        for (int i = 0; i < MaxBolts; i++)
        {
            ref Bolt bolt = ref _bolts[i];
            if (!bolt.Active) continue;

            Vector2 from = bolt.Position;
            Vector2 to = from + bolt.Velocity * dt;

            bolt.Life -= dt;
            if (bolt.Life <= 0f)
            {
                bolt.Active = false;
                continue;
            }

            bool hit = false;
            foreach (var target in Targets)
            {
                if (!target.Alive) continue;
                if (!CircleHit.SegmentIntersectsCircle(from, to, target.Position, target.Radius)) continue;

                target.Hit(DamagePerHit);
                Hits++;
                hit = true;
                break;
            }

            if (hit)
            {
                bolt.Active = false;
                continue;
            }

            bolt.Position = to;
            ActiveCount++;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var bolt in _bolts)
        {
            if (!bolt.Active) continue;

            Vector2 back = bolt.Position - bolt.Velocity.Normalized() * 12f;
            DrawLine(back, bolt.Position, BoltColor, 2f, true);
            DrawCircle(bolt.Position, 2.5f, new Color(1f, 1f, 1f, 0.9f));
            DrawCircle(bolt.Position, 6f, new Color(BoltColor, 0.18f));
        }
    }

    private long CountKills()
    {
        long kills = 0;
        foreach (var target in Targets) kills += target.Kills;
        return kills;
    }
}
