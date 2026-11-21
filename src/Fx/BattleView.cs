using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core.Physics;
using Rosinante.Enemies;
using Rosinante.Player;
using Rosinante.Weapons;

namespace Rosinante.Fx;

/// <summary>
/// Draws the simulation: bodies, projectiles, beams, reticle. Kept separate from
/// the physics so the world stays headless-testable and renderable at any size.
/// </summary>
public partial class BattleView : Node2D
{
    private static readonly Color HullColor = new("7fe7ff");
    private static readonly Color TrimColor = new("2aa8c4");
    private static readonly Color EnemyColor = new("ff6b9d");
    private static readonly Color BoltColor = new("9ff5ff");
    private static readonly Color BeamColor = new("62fff0");

    public CollisionWorld World = null!;
    public ProjectileSystem Projectiles = null!;
    public ShipController Ship = null!;
    public IReadOnlyList<DummyUnit> Dummies = Array.Empty<DummyUnit>();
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
        DrawBeams();
        DrawBolts();
        DrawMissiles();
        DrawShip();

        foreach (var dummy in Dummies)
        {
            if (dummy.Body.Alive) DrawDummy(dummy);
        }

        DrawReticle();

        if (DebugShapes) DrawDebugShapes();

        if (DamageFlash > 0f)
        {
            Vector2 size = GetViewportRect().Size;
            DrawRect(new Rect2(Vector2.Zero, size), new Color(1f, 0.1f, 0.2f, 0.18f * DamageFlash));
        }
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

        // Engine flare, scaled by how hard the ship is moving.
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

    private void DrawDummy(DummyUnit dummy)
    {
        var body = dummy.Body;
        Color color = EnemyColor.Lerp(Colors.White, dummy.Flash);
        DrawCircle(body.Position, body.Radius, new Color(color, 0.18f));
        DrawArc(body.Position, body.Radius, 0f, Mathf.Tau, 26, color, 2f, true);

        float health = body.MaxHp > 0f ? body.Hp / body.MaxHp : 0f;
        DrawArc(body.Position, body.Radius + 4f, -Mathf.Pi * 0.5f,
            -Mathf.Pi * 0.5f + Mathf.Tau * health, 26, new Color(color, 0.8f), 2f, true);

        DrawCircle(body.Position, 3f, color);
    }

    private void DrawBolts()
    {
        foreach (var bolt in Projectiles.Bolts)
        {
            if (!bolt.Active) continue;

            Vector2 back = bolt.Position - bolt.Velocity.Normalized() * 12f;
            DrawLine(back, bolt.Position, BoltColor, 2f, true);
            DrawCircle(bolt.Position, 6f, new Color(BoltColor, 0.16f));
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
            if (other.IsCapsule) continue;
            DrawCircle(other.Position, other.Radius, new Color(0.2f, 1f, 0.6f, 0.12f));
        }
    }
}
