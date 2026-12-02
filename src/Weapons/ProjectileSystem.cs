using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Pooled bolts, homing missiles and beam visuals (PLAN §7.4). Projectiles are
/// not physics bodies: they move as segments and test swept against the world's
/// grid, so a 1400 px/s round cannot tunnel through a 14 px rock.
/// </summary>
public sealed class ProjectileSystem
{
    public const int MaxBolts = 512;
    public const int MaxMissiles = 64;

    public struct Bolt
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public float Radius;
        public float Damage;
        public int PierceLeft;
        public float AoeDamage;
        public float AoeRadius;
        public bool Hostile;
        public bool Active;
    }

    public struct Missile
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public float Radius;
        public float Damage;
        public float AoeDamage;
        public float AoeRadius;
        public float Speed;
        public float TurnRate;
        public float RetargetRange;
        public ArcadeBody? Target;
        public object? Owner;
        public bool Active;
    }

    public readonly struct Beam
    {
        public readonly Vector2 From;
        public readonly Vector2 To;
        public readonly float Width;
        public readonly float Alpha;
        public readonly Color Color;

        public Beam(Vector2 from, Vector2 to, float width, float alpha, Color color)
        {
            From = from;
            To = to;
            Width = width;
            Alpha = alpha;
            Color = color;
        }
    }

    public readonly Bolt[] Bolts = new Bolt[MaxBolts];
    public readonly Missile[] Missiles = new Missile[MaxMissiles];
    public readonly List<Beam> Beams = new(32);

    /// <summary>Fired for every applied projectile/AoE damage tick.</summary>
    public event Action<ArcadeBody, float>? BodyHit;

    /// <summary>Fired when a missile detonates (position, radius).</summary>
    public event Action<Vector2, float>? Explosion;

    private readonly List<ArcadeBody> _candidates = new(64);
    private readonly List<(float T, ArcadeBody Body)> _hits = new(16);
    private int _nextBolt;
    private int _nextMissile;

    public int ActiveBolts { get; private set; }
    public int ActiveMissiles { get; private set; }

    public void FireBolt(Vector2 position, Vector2 direction, float speed, float damage,
        float life, float radius, int pierce, bool hostile = false,
        float aoeDamage = 0f, float aoeRadius = 0f)
    {
        int index = FindFreeBolt();
        Bolts[index] = new Bolt
        {
            Position = position,
            Velocity = direction * speed,
            Life = life,
            Radius = radius,
            Damage = damage,
            PierceLeft = pierce,
            AoeDamage = aoeDamage,
            AoeRadius = aoeRadius,
            Hostile = hostile,
            Active = true,
        };
        _nextBolt = (index + 1) % MaxBolts;
    }

    public void FireMissile(Vector2 position, Vector2 direction, ArcadeBody? target,
        float speed, float turnRate, float damage, float aoeDamage, float aoeRadius,
        float life, float radius, float retargetRange, object? owner)
    {
        int index = FindFreeMissile();
        Missiles[index] = new Missile
        {
            Position = position,
            Velocity = direction * speed,
            Life = life,
            Radius = radius,
            Damage = damage,
            AoeDamage = aoeDamage,
            AoeRadius = aoeRadius,
            Speed = speed,
            TurnRate = turnRate,
            RetargetRange = retargetRange,
            Target = target,
            Owner = owner,
            Active = true,
        };
        _nextMissile = (index + 1) % MaxMissiles;
    }

    public int CountActiveMissiles(object owner)
    {
        int count = 0;
        foreach (var missile in Missiles)
            if (missile.Active && ReferenceEquals(missile.Owner, owner)) count++;
        return count;
    }

    public void ShowBeam(Vector2 from, Vector2 to, float width, float alpha, Color color)
        => Beams.Add(new Beam(from, to, width, alpha, color));

    public void ClearBeams() => Beams.Clear();

    public void Reset()
    {
        for (int i = 0; i < MaxBolts; i++) Bolts[i].Active = false;
        for (int i = 0; i < MaxMissiles; i++) Missiles[i].Active = false;
        Beams.Clear();
        ActiveBolts = 0;
        ActiveMissiles = 0;
        _nextBolt = 0;
        _nextMissile = 0;
    }

    public void Step(double delta, CollisionWorld world)
    {
        float dt = (float)delta;
        StepBolts(dt, world);
        StepMissiles(dt, world);
    }

    private void StepBolts(float dt, CollisionWorld world)
    {
        ActiveBolts = 0;

        for (int i = 0; i < MaxBolts; i++)
        {
            ref Bolt bolt = ref Bolts[i];
            if (!bolt.Active) continue;

            bolt.Life -= dt;
            if (bolt.Life <= 0f)
            {
                if (bolt.AoeRadius > 0f)
                    ExplodeAt(bolt.Position, bolt.AoeDamage, bolt.AoeRadius, null, world, 70f);
                bolt.Active = false;
                continue;
            }

            Vector2 from = bolt.Position;
            Vector2 to = from + bolt.Velocity * dt;
            Vector2 segment = to - from;
            float segmentLengthSquared = segment.LengthSquared();

            _hits.Clear();
            _candidates.Clear();
            world.QuerySegmentBodies(from, to, _candidates);

            foreach (var body in _candidates)
            {
                if (!body.Alive) continue;
                CollisionLayer targets = bolt.Hostile
                    ? CollisionLayer.Ship
                    : CollisionLayer.Enemy | CollisionLayer.Asteroid;

                if ((body.Layer & targets) == 0) continue;

                float reach = body.Radius + bolt.Radius;
                if (CapsuleHit.DistanceSquaredSegmentToBody(from, to, body) > reach * reach) continue;

                float t = segmentLengthSquared <= 1e-6f
                    ? 0f
                    : Mathf.Clamp((body.Position - from).Dot(segment) / segmentLengthSquared, 0f, 1f);
                _hits.Add((t, body));
            }

            if (_hits.Count > 0)
            {
                _hits.Sort(static (x, y) => x.T.CompareTo(y.T));

                foreach (var hit in _hits)
                {
                    ApplyDamage(hit.Body, bolt.Damage);

                    if (bolt.AoeRadius > 0f)
                    {
                        ExplodeAt(hit.Body.Position, bolt.AoeDamage, bolt.AoeRadius,
                            hit.Body, world, 70f);
                        bolt.Active = false;
                        break;
                    }

                    if (bolt.PierceLeft <= 0)
                    {
                        bolt.Active = false;
                        break;
                    }
                    bolt.PierceLeft--;
                }

                if (!bolt.Active) continue;
            }

            bolt.Position = to;
            ActiveBolts++;
        }
    }

    private void StepMissiles(float dt, CollisionWorld world)
    {
        ActiveMissiles = 0;

        for (int i = 0; i < MaxMissiles; i++)
        {
            ref Missile missile = ref Missiles[i];
            if (!missile.Active) continue;

            if (missile.Target is not { Alive: true })
            {
                // The original target died: prefer the closest enemy, then fall
                // back to asteroids only if no enemy is in range.
                missile.Target = FindMissileTarget(world, missile.Position, missile.RetargetRange);
            }

            if (missile.Target is { Alive: true })
            {
                Vector2 toTarget = missile.Target.Position - missile.Position;
                if (toTarget.LengthSquared() > 1e-4f)
                {
                    float desired = toTarget.Angle();
                    float current = missile.Velocity.Angle();
                    float steered = Mathf.RotateToward(current, desired, missile.TurnRate * dt);
                    missile.Velocity = new Vector2(Mathf.Cos(steered), Mathf.Sin(steered)) * missile.Speed;
                }
            }

            missile.Life -= dt;
            Vector2 from = missile.Position;
            Vector2 to = from + missile.Velocity * dt;

            _hits.Clear();
            _candidates.Clear();
            world.QuerySegmentBodies(from, to, _candidates);

            ArcadeBody? direct = null;
            float closest = float.MaxValue;

            foreach (var body in _candidates)
            {
                if (!body.Alive) continue;
                if (body.Layer is not (CollisionLayer.Enemy or CollisionLayer.Asteroid)) continue;

                float reach = body.Radius + missile.Radius;
                if (CapsuleHit.DistanceSquaredSegmentToBody(from, to, body) > reach * reach) continue;

                float distance = from.DistanceSquaredTo(body.Position);
                if (distance >= closest) continue;

                closest = distance;
                direct = body;
            }

            if (direct is not null)
            {
                Explode(ref missile, world, direct);
                continue;
            }

            missile.Position = to;

            if (missile.Life <= 0f)
            {
                Explode(ref missile, world, null);
                continue;
            }

            ActiveMissiles++;
        }
    }

    private static ArcadeBody? FindMissileTarget(CollisionWorld world, Vector2 from, float range)
    {
        return world.FindNearest(from, range, CollisionLayer.Enemy)
            ?? world.FindNearest(from, range, CollisionLayer.Asteroid);
    }

    private void Explode(ref Missile missile, CollisionWorld world, ArcadeBody? direct)
    {
        if (direct is not null) ApplyDamage(direct, missile.Damage);
        ExplodeAt(missile.Position, missile.AoeDamage, missile.AoeRadius, direct, world, 130f);
        missile.Active = false;
    }

    private void ExplodeAt(Vector2 position, float aoeDamage, float aoeRadius,
        ArcadeBody? direct, CollisionWorld world, float impulse)
    {
        _candidates.Clear();
        world.QueryCircle(position, aoeRadius, _candidates);

        foreach (var body in _candidates)
        {
            if (!body.Alive || ReferenceEquals(body, direct)) continue;
            if (body.Layer is not (CollisionLayer.Enemy or CollisionLayer.Asteroid)) continue;

            float distance = body.Position.DistanceTo(position);
            if (distance > aoeRadius + body.Radius) continue;

            float falloff = Mathf.Clamp(1f - distance / Mathf.Max(1f, aoeRadius), 0f, 1f);
            ApplyDamage(body, aoeDamage * falloff);

            if (body.Mass > 0f && distance > 1e-3f)
                body.ApplyImpulse((body.Position - position).Normalized() * (impulse * falloff));
        }

        Explosion?.Invoke(position, aoeRadius);
    }

    private void ApplyDamage(ArcadeBody body, float amount)
    {
        if (amount <= 0f || !body.Alive) return;

        body.Damage(amount);
        BodyHit?.Invoke(body, amount);
    }

    private int FindFreeBolt()
    {
        for (int attempt = 0; attempt < MaxBolts; attempt++)
        {
            int index = (_nextBolt + attempt) % MaxBolts;
            if (!Bolts[index].Active) return index;
        }

        // Pool exhausted: reuse the next slot so fire rate never silently drops.
        return _nextBolt;
    }

    private int FindFreeMissile()
    {
        for (int attempt = 0; attempt < MaxMissiles; attempt++)
        {
            int index = (_nextMissile + attempt) % MaxMissiles;
            if (!Missiles[index].Active) return index;
        }

        return _nextMissile;
    }
}
