using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;
using Rosinante.Enemies;
using Rosinante.Hazards;
using Rosinante.Player;
using Rosinante.Progression;
using Rosinante.Weapons;

namespace Rosinante.Fx;

/// <summary>
/// Draws the simulation: ship, enemies, asteroids, projectiles, beams, arena and
/// reticle. Separated from the physics so the world stays headless-testable.
/// </summary>
public partial class BattleView : Node2D
{
    private static readonly Color HullColor = new("7fe7ff");
    private static readonly Color TrimColor = new("2aa8c4");
    private static readonly Color BoltColor = new("9ff5ff");
    private static readonly Color HostileBoltColor = new("ff4fd8");
    private static readonly Color BeamColor = new("62fff0");
    private static readonly Color RockColor = new("9aa7b4");
    private static readonly Color EliteColor = new("c084fc");

    public CollisionWorld World = null!;
    public ProjectileSystem Projectiles = null!;
    public ShipController Ship = null!;
    public IReadOnlyList<EnemyUnit> Enemies = Array.Empty<EnemyUnit>();
    public IReadOnlyList<Asteroid> Asteroids = Array.Empty<Asteroid>();
    public PickupSystem? Pickups;
    public ArcadeBody? AimTarget;
    public bool DebugShapes;

    public float MuzzleFlash;
    public float DamageFlash;
    public bool ShipInvulnerable;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        MuzzleFlash = Mathf.Max(0f, MuzzleFlash - dt * 8f);
        DamageFlash = Mathf.Max(0f, DamageFlash - dt * 3f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawArena();
        DrawBeams();
        DrawBolts();
        DrawMissiles();
        DrawOrbs();

        foreach (var asteroid in Asteroids)
        {
            if (asteroid.Body.Alive) DrawAsteroid(asteroid);
        }

        foreach (var enemy in Enemies)
        {
            if (enemy.Body.Alive) DrawEnemy(enemy);
        }

        DrawShip();
        DrawReticle();

        if (DebugShapes) DrawDebugShapes();

        if (DamageFlash > 0f)
        {
            Vector2 size = GetViewportRect().Size;
            DrawRect(new Rect2(Vector2.Zero, size), new Color(1f, 0.1f, 0.2f, 0.18f * DamageFlash));
        }
    }

    private void DrawArena()
    {
        DrawArc(Vector2.Zero, Arena.SoftRadius, 0f, Mathf.Tau, 256,
            new Color(0.3f, 0.55f, 1f, 0.07f), 2f, true);
        DrawArc(Vector2.Zero, Arena.HardRadius, 0f, Mathf.Tau, 256,
            new Color(0.45f, 0.7f, 1f, 0.16f), 3f, true);
    }

    private void DrawShip()
    {
        var body = Ship.Body;
        if (!body.Alive) return;

        float cos = Mathf.Cos(body.Heading);
        float sin = Mathf.Sin(body.Heading);

        Vector2[] local =
        {
            new(24, 0), new(12, 7), new(-10, 9), new(-20, 6),
            new(-20, -6), new(-10, -9), new(12, -7),
        };

        var world = new Vector2[local.Length];
        for (int i = 0; i < local.Length; i++)
        {
            world[i] = body.Position + new Vector2(
                local[i].X * cos - local[i].Y * sin,
                local[i].X * sin + local[i].Y * cos);
        }

        Color hull = ShipInvulnerable ? HullColor.Lerp(Colors.White, 0.5f) : HullColor;
        DrawColoredPolygon(world, hull);

        Vector2[] outline = new Vector2[world.Length + 1];
        world.CopyTo(outline, 0);
        outline[^1] = world[0];
        DrawPolyline(outline, TrimColor, 1.5f, true);

        float thrust = Mathf.Clamp(body.TotalVelocity.Length() / Ship.MaxSpeed, 0.25f, 1f);
        float length = 6f + 12f * thrust;
        DrawColoredPolygon(new[]
        {
            body.Position + new Vector2((-20 * cos) + (4 * sin), (-20 * sin) - (4 * cos)),
            body.Position + new Vector2((-20 - length) * cos, (-20 - length) * sin),
            body.Position + new Vector2((-20 * cos) - (4 * sin), (-20 * sin) + (4 * cos)),
        }, new Color(1f, 0.7f, 0.28f, 0.85f));

        if (MuzzleFlash > 0f)
        {
            Vector2 muzzle = Ship.Muzzle;
            DrawCircle(muzzle, 3f + 5f * MuzzleFlash, new Color(1f, 0.95f, 0.7f, MuzzleFlash));
        }

        // Independent turret: the hull flies, the gun tracks.
        Vector2 turretTip = body.Position + Ship.AimDirection * 15f;
        DrawLine(body.Position, turretTip, TrimColor, 3f, true);
        DrawCircle(body.Position, 4f, TrimColor);
        DrawCircle(body.Position, 2f, new Color(1f, 1f, 1f, 0.9f));
    }

    private void DrawEnemy(EnemyUnit enemy)
    {
        var body = enemy.Body;
        Color color = KindColor(enemy.Kind).Lerp(Colors.White, enemy.Flash);
        Vector2 forward = body.TotalVelocity.LengthSquared() > 4f
            ? body.TotalVelocity.Normalized()
            : Vector2.Right;

        switch (enemy.Kind)
        {
            case EnemyKind.Drone:
                DrawColoredPolygon(new[]
                {
                    body.Position + forward * body.Radius,
                    body.Position + forward.Rotated(2.4f) * body.Radius,
                    body.Position + forward.Rotated(-2.4f) * body.Radius,
                }, color);
                break;

            case EnemyKind.Spitter:
                DrawPolygon(body.Position, body.Radius, 6, body.Heading, new Color(color, 0.25f), color);
                DrawCircle(body.Position, 3f, color);
                break;

            case EnemyKind.Rammer:
                DrawPolygon(body.Position, body.Radius, 4, body.Heading + Mathf.Pi * 0.25f,
                    new Color(color, 0.3f), color);
                if (enemy is RammerEnemy rammer && rammer.State == RammerState.Telegraph)
                {
                    float progress = rammer.TelegraphProgress;
                    DrawArc(body.Position, body.Radius + 8f + 26f * progress, 0f, Mathf.Tau, 24,
                        new Color(1f, 0.35f, 0.25f, 0.8f * (1f - progress)), 2f, true);
                }
                break;

            case EnemyKind.Elite:
                DrawCircle(body.Position, body.Radius, new Color(EliteColor, 0.16f));
                DrawArc(body.Position, body.Radius, 0f, Mathf.Tau, 36, color, 3f, true);
                DrawArc(body.Position, body.Radius * 0.55f, 0f, Mathf.Tau, 24,
                    new Color(color, 0.7f), 2f, true);
                for (int i = 0; i < 3; i++)
                {
                    float angle = body.Heading + i * Mathf.Tau / 3f;
                    DrawCircle(body.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * body.Radius * 0.75f,
                        3f, color);
                }
                break;
        }

        float health = body.MaxHp > 0f ? body.Hp / body.MaxHp : 0f;
        if (health < 0.999f)
        {
            DrawArc(body.Position, body.Radius + 5f, -Mathf.Pi * 0.5f,
                -Mathf.Pi * 0.5f + Mathf.Tau * health, 24, new Color(color, 0.85f), 2f, true);
        }
    }

    private void DrawAsteroid(Asteroid asteroid)
    {
        var body = asteroid.Body;
        Color color = RockColor.Lerp(Colors.White, asteroid.Flash);
        int count = asteroid.Shape.Length;

        var points = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float angle = asteroid.Spin + i * Mathf.Tau / count;
            float radius = body.Radius * asteroid.Shape[i];
            points[i] = body.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        DrawColoredPolygon(points, new Color(0.36f, 0.4f, 0.46f, 0.9f));

        var outline = new Vector2[count + 1];
        points.CopyTo(outline, 0);
        outline[^1] = points[0];
        DrawPolyline(outline, color, 1.5f, true);

        // A couple of craters so rotation is readable.
        DrawCircle(body.Position + new Vector2(body.Radius * 0.25f, -body.Radius * 0.15f),
            body.Radius * 0.12f, new Color(color, 0.35f));
        DrawCircle(body.Position + new Vector2(-body.Radius * 0.3f, body.Radius * 0.2f),
            body.Radius * 0.08f, new Color(color, 0.28f));
    }

    private void DrawOrbs()
    {
        if (Pickups is null) return;

        foreach (var orb in Pickups.Orbs)
        {
            if (!orb.Active) continue;

            Vector2 p = orb.Position;
            float pulse = 3f + Mathf.Sin(orb.Age * 8f) * 0.8f;

            DrawCircle(p, 8f, new Color(0.45f, 1f, 0.7f, 0.10f));
            DrawColoredPolygon(new[]
            {
                p + new Vector2(0f, -4f),
                p + new Vector2(3f, 0f),
                p + new Vector2(0f, 4f),
                p + new Vector2(-3f, 0f),
            }, new Color("8dffb0"));
            DrawCircle(p, pulse - 2f, new Color(1f, 1f, 1f, 0.65f));
        }
    }

    private void DrawBolts()
    {
        foreach (var bolt in Projectiles.Bolts)
        {
            if (!bolt.Active) continue;

            Color color = bolt.Hostile ? HostileBoltColor : BoltColor;
            Vector2 back = bolt.Position - bolt.Velocity.Normalized() * 12f;
            DrawLine(back, bolt.Position, color, 2f, true);
            DrawCircle(bolt.Position, 6f, new Color(color, 0.16f));
            DrawCircle(bolt.Position, 2f, new Color(1f, 1f, 1f, 0.9f));
        }
    }

    private void DrawMissiles()
    {
        foreach (var missile in Projectiles.Missiles)
        {
            if (!missile.Active) continue;

            Vector2 forward = missile.Velocity.Normalized();
            Vector2 side = forward.Orthogonal();
            Vector2 tip = missile.Position + forward * 7f;
            Vector2 left = missile.Position - forward * 4f + side * 4f;
            Vector2 right = missile.Position - forward * 4f - side * 4f;

            DrawColoredPolygon(new[] { tip, left, right }, new Color(1f, 0.72f, 0.3f));
            DrawLine(missile.Position - forward * 14f, missile.Position - forward * 4f,
                new Color(1f, 0.55f, 0.2f, 0.5f), 3f, true);
        }
    }

    private void DrawBeams()
    {
        foreach (var beam in Projectiles.Beams)
        {
            DrawLine(beam.From, beam.To, new Color(BeamColor, 0.18f * beam.Alpha), beam.Width * 3f, true);
            DrawLine(beam.From, beam.To, new Color(BeamColor, 0.9f * beam.Alpha), beam.Width, true);
            DrawLine(beam.From, beam.To, new Color(1f, 1f, 1f, 0.9f * beam.Alpha), beam.Width * 0.35f, true);
        }
    }

    private void DrawReticle()
    {
        if (AimTarget is null || !AimTarget.Alive) return;

        DrawLine(Ship.Body.Position, AimTarget.Position, new Color(0.55f, 0.95f, 1f, 0.12f), 1f);
        float radius = AimTarget.Radius + 7f;
        DrawArc(AimTarget.Position, radius, -Mathf.Pi * 0.35f, Mathf.Pi * 0.35f, 12,
            new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, true);
        DrawArc(AimTarget.Position, radius, Mathf.Pi * 0.65f, Mathf.Pi * 1.35f, 12,
            new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, true);
    }

    private void DrawDebugShapes()
    {
        var body = Ship.Body;
        Vector2 a = body.SegmentA;
        Vector2 b = body.SegmentB;
        Vector2 side = body.Direction.Orthogonal() * body.Radius;
        var outline = new Color(0.2f, 1f, 0.6f, 0.55f);

        DrawLine(a + side, b + side, outline, 1f);
        DrawLine(a - side, b - side, outline, 1f);
        DrawArc(a, body.Radius, body.Heading + Mathf.Pi * 0.5f, body.Heading + Mathf.Pi * 1.5f,
            12, outline, 1f, true);
        DrawArc(b, body.Radius, body.Heading - Mathf.Pi * 0.5f, body.Heading + Mathf.Pi * 0.5f,
            12, outline, 1f, true);

        foreach (var other in World.Bodies)
        {
            if (!other.Alive) continue;
            DrawCircle(other.Position, other.Radius, new Color(0.2f, 1f, 0.6f, 0.1f));
        }
    }

    private static Color KindColor(EnemyKind kind) => kind switch
    {
        EnemyKind.Drone => new Color("ff6b9d"),
        EnemyKind.Spitter => new Color("ffb86b"),
        EnemyKind.Rammer => new Color("ff5252"),
        EnemyKind.Elite => EliteColor,
        _ => Colors.White,
    };

    private void DrawPolygon(Vector2 center, float radius, int sides, float rotation, Color fill, Color outline)
    {
        var points = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float angle = rotation + i * Mathf.Tau / sides;
            points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        DrawColoredPolygon(points, fill);

        var closed = new Vector2[sides + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        DrawPolyline(closed, outline, 1.5f, true);
    }
}
