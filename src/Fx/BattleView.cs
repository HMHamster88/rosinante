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
///
/// Performance notes: this is the hot path with a busy screen. All shapes are
/// transformed into reused buffers (zero per-frame allocations), projectiles and
/// pickups are batched into single multiline calls, and anything outside the
/// camera bounds is skipped. Physics costs ~0.8 ms at 200 bodies; drawing used to
/// cost 45 ms and was the actual frame-time problem.
/// </summary>
public partial class BattleView : Node2D
{
    private static readonly Color BoltColor = new("9ff5ff");
    private static readonly Color HostileBoltColor = new("ff4fd8");
    private static readonly Color RockColor = new("9aa7b4");
    private static readonly Color EliteColor = new("c084fc");
    private static readonly Color DebugColor = new(0.2f, 1f, 0.6f, 0.55f);
    private static readonly Vector2 Offscreen = new(-100000f, -100000f);

    private readonly Vector2[] _orbSegments = new Vector2[PickupSystem.MaxOrbs * 8];
    private readonly Vector2[] _boltSegments = new Vector2[ProjectileSystem.MaxBolts * 2];
    private readonly Vector2[] _hostileSegments = new Vector2[ProjectileSystem.MaxBolts * 2];

    private readonly Vector2[] _flame = new Vector2[3];
    private readonly Vector2[] _shape3 = new Vector2[3];
    private readonly Vector2[] _shape4 = new Vector2[4];
    private readonly Vector2[] _shape6 = new Vector2[6];
    private readonly Vector2[] _shapeOutline6 = new Vector2[7];
    private readonly Vector2[] _rockPoints = new Vector2[9];
    private readonly Vector2[] _rockOutline = new Vector2[10];
    private readonly Vector2[] _missileBody = new Vector2[6];
    private readonly Vector2[] _missileFin = new Vector2[3];

    public CollisionWorld World = null!;
    public ProjectileSystem Projectiles = null!;
    public ShipController Ship = null!;
    public IReadOnlyList<EnemyUnit> Enemies = Array.Empty<EnemyUnit>();
    public IReadOnlyList<Asteroid> Asteroids = Array.Empty<Asteroid>();
    public PickupSystem? Pickups;
    public ArcadeBody? AimTarget;
    public bool DebugShapes;
    public Vector2 ViewCenter;

    public float[]? HardpointFlashes;
    public int HardpointCount = Hardpoints.Count;

    private struct ExplosionFx
    {
        public Vector2 Position;
        public float Radius;
        public float Age;
        public float Life;
    }

    private readonly List<ExplosionFx> _explosions = new();
    public float DamageFlash;
    public bool ShipInvulnerable;

    private Rect2 _viewBounds;
    private long _drawUsec;
    private long _drawFrames;

    /// <summary>Average CPU time spent in this node's draw call since the last query.</summary>
    public double TakeAverageDrawMs()
    {
        if (_drawFrames == 0) return 0.0;
        double average = _drawUsec / 1000.0 / _drawFrames;
        _drawUsec = 0;
        _drawFrames = 0;
        return average;
    }

    public override void _Ready()
    {
        if (Projectiles is not null)
            Projectiles.Explosion += AddExplosion;
    }

    public override void _ExitTree()
    {
        if (Projectiles is not null)
            Projectiles.Explosion -= AddExplosion;
    }

    /// <summary>Adds a short expanding blast effect at a torpedo detonation.</summary>
    public void AddExplosion(Vector2 position, float radius)
    {
        _explosions.Add(new ExplosionFx
        {
            Position = position,
            Radius = Mathf.Max(8f, radius),
            Life = 0.38f,
        });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        DamageFlash = Mathf.Max(0f, DamageFlash - dt * 3f);

        for (int i = _explosions.Count - 1; i >= 0; i--)
        {
            ExplosionFx fx = _explosions[i];
            fx.Age += dt;
            if (fx.Age >= fx.Life) _explosions.RemoveAt(i);
            else _explosions[i] = fx;
        }

        // The spawn ring sits outside the viewport, so culling removes a large
        // share of enemies, rocks and orbs before they cost a draw call.
        _viewBounds = new Rect2(
            ViewCenter - new Vector2(700f, 440f),
            new Vector2(1400f, 880f));

        QueueRedraw();
    }

    public override void _Draw()
    {
        long start = (long)Time.GetTicksUsec();

        DrawArena();
        DrawBeams();
        DrawBolts();
        DrawMissiles();
        DrawOrbs();

        foreach (var asteroid in Asteroids)
        {
            if (asteroid.Body.Alive && _viewBounds.HasPoint(asteroid.Body.Position))
                DrawAsteroid(asteroid);
        }

        foreach (var enemy in Enemies)
        {
            if (enemy.Body.Alive && _viewBounds.HasPoint(enemy.Body.Position))
                DrawEnemy(enemy);
        }

        DrawExplosions();
        DrawShip();
        DrawReticle();

        if (DebugShapes) DrawDebugShapes();

        if (DamageFlash > 0f)
        {
            Vector2 size = GetViewportRect().Size;
            DrawRect(new Rect2(Vector2.Zero, size), new Color(1f, 0.1f, 0.2f, 0.18f * DamageFlash));
        }

        _drawUsec += (long)Time.GetTicksUsec() - start;
        _drawFrames++;
    }

    private void DrawArena()
    {
        // The barrier only matters near the edge; skip it for most of the run.
        float distance = ViewCenter.Length();
        if (distance + 900f >= Arena.SoftRadius)
        {
            DrawArc(Vector2.Zero, Arena.SoftRadius, 0f, Mathf.Tau, 96,
                new Color(0.3f, 0.55f, 1f, 0.07f), 2f, false);
        }

        if (distance + 900f >= Arena.HardRadius)
        {
            DrawArc(Vector2.Zero, Arena.HardRadius, 0f, Mathf.Tau, 96,
                new Color(0.45f, 0.7f, 1f, 0.16f), 3f, false);
        }
    }

    private void DrawShip()
    {
        var body = Ship.Body;
        if (!body.Alive) return;

        float thrust = Mathf.Clamp(body.TotalVelocity.Length() / Ship.MaxSpeed, 0.25f, 1f);
        float flameLength = 5f + 10f * thrust;

        DrawSetTransform(body.Position, body.Heading, Vector2.One);

        // Engine plume and casing sit behind the hull.
        _flame[0] = new Vector2(-29.6f, -2.4f);
        _flame[1] = new Vector2(-29.6f - flameLength, 0f);
        _flame[2] = new Vector2(-29.6f, 2.4f);
        DrawColoredPolygon(_flame, new Color(1f, 0.62f, 0.24f, 0.82f));

        DrawColoredPolygon(ShipArt.EngineBlock, new Color("101821"));
        DrawClosed(ShipArt.EngineBlock, ShipArt.PodEdge, 1f);
        DrawColoredPolygon(ShipArt.NozzleBell, ShipArt.EngineMetal);
        DrawClosed(ShipArt.NozzleBell, new Color("c9d1d8"), 1.2f);
        DrawCircle(new Vector2(-29.6f, 0f), 4.6f, new Color("05080d"));
        DrawCircle(new Vector2(-29.6f, 0f), 2.2f, new Color("ffb45c"));

        // Hardpoint sponsons first; the hull overlaps their inner edges.
        DrawColoredPolygon(ShipArt.PodForePort, ShipArt.PodFill);
        DrawColoredPolygon(ShipArt.PodForeStarboard, ShipArt.PodFill);
        DrawColoredPolygon(ShipArt.PodAftPort, ShipArt.PodFill);
        DrawColoredPolygon(ShipArt.PodAftStarboard, ShipArt.PodFill);
        DrawClosed(ShipArt.PodForePort, ShipArt.PodEdge, 1f);
        DrawClosed(ShipArt.PodForeStarboard, ShipArt.PodEdge, 1f);
        DrawClosed(ShipArt.PodAftPort, ShipArt.PodEdge, 1f);
        DrawClosed(ShipArt.PodAftStarboard, ShipArt.PodEdge, 1f);

        Color hull = ShipInvulnerable ? ShipArt.HullEdge.Lerp(Colors.White, 0.5f) : ShipArt.HullFill;
        DrawColoredPolygon(ShipArt.Hull, hull);
        DrawClosed(ShipArt.Hull, ShipArt.HullEdge, 1.5f);

        DrawColoredPolygon(ShipArt.DeckUpper, ShipArt.DeckLight);
        DrawColoredPolygon(ShipArt.DeckLower, ShipArt.DeckDark);
        DrawColoredPolygon(ShipArt.RailTop, ShipArt.PodFill);
        DrawColoredPolygon(ShipArt.RailBottom, ShipArt.PodFill);
        DrawColoredPolygon(ShipArt.NoseRed, ShipArt.Red);
        DrawClosed(ShipArt.NoseRed, ShipArt.RedBright, 1f);

        DrawLine(new Vector2(-10.8f, -1f), new Vector2(12f, -1f), ShipArt.HullTrim, 0.8f);
        DrawLine(new Vector2(-10.8f, 1f), new Vector2(12f, 1f), ShipArt.HullTrim, 0.8f);
        DrawLine(new Vector2(-9.5f, -1.8f), new Vector2(10.5f, -1.8f), ShipArt.Panel, 0.7f);
        DrawLine(new Vector2(-9.5f, 1.8f), new Vector2(10.5f, 1.8f), ShipArt.Panel, 0.7f);
        DrawLine(new Vector2(-9.5f, -2.9f), new Vector2(9.5f, -2.9f), ShipArt.Red, 0.9f);
        DrawLine(new Vector2(-12f, 3.4f), new Vector2(13f, 3.4f), ShipArt.Red, 0.8f);

        DrawColoredPolygon(ShipArt.CenterTurret, new Color("162635"));
        DrawPolyline(ShipArt.CenterTurret, ShipArt.PodEdge, 0.8f, true);

        // Hardpoint bases and barrels; the barrel follows the slot's clamped aim.
        for (int i = 0; i < Hardpoints.Count; i++)
        {
            Vector2 mount = Hardpoints.Local[i];
            if (i >= HardpointCount)
            {
                DrawCircle(mount, 1.5f, new Color("0b1119"));
                continue;
            }

            Vector2 localAim = Ship.ClampAimToHardpoint(i, Ship.AimDirection)
                .Rotated(-body.Heading);
            Color accent = Hardpoints.Accents[i];
            DrawLine(mount, mount + localAim * 3.6f, accent, 1.2f, true);
            DrawCircle(mount, 1.7f, accent);
            DrawCircle(mount, 0.8f, new Color("071018"));

            float flash = HardpointFlashes is not null && i < HardpointFlashes.Length
                ? HardpointFlashes[i]
                : 0f;
            if (flash > 0f)
            {
                DrawCircle(Hardpoints.Muzzle[i], 1.2f + 2.4f * flash,
                    new Color(1f, 0.95f, 0.7f, flash));
            }
        }

        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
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
                _shape3[0] = body.Position + forward * body.Radius;
                _shape3[1] = body.Position + forward.Rotated(2.4f) * body.Radius;
                _shape3[2] = body.Position + forward.Rotated(-2.4f) * body.Radius;
                DrawColoredPolygon(_shape3, color);
                break;

            case EnemyKind.Spitter:
                BuildPolygon(body.Position, body.Radius, 6, body.Heading, _shape6);
                DrawColoredPolygon(_shape6, new Color(color, 0.35f));
                BuildOutline(_shape6, _shapeOutline6);
                DrawPolyline(_shapeOutline6, color, 1.5f, false);
                break;

            case EnemyKind.Rammer:
                BuildPolygon(body.Position, body.Radius, 4, body.Heading + Mathf.Pi * 0.25f, _shape4);
                DrawColoredPolygon(_shape4, new Color(color, 0.35f));
                if (enemy is RammerEnemy rammer && rammer.State == RammerState.Telegraph)
                {
                    float progress = rammer.TelegraphProgress;
                    DrawArc(body.Position, body.Radius + 8f + 26f * progress, 0f, Mathf.Tau, 20,
                        new Color(1f, 0.35f, 0.25f, 0.8f * (1f - progress)), 2f, false);
                }
                break;

            case EnemyKind.Elite:
                DrawArc(body.Position, body.Radius, 0f, Mathf.Tau, 28, color, 3f, false);
                DrawArc(body.Position, body.Radius * 0.55f, 0f, Mathf.Tau, 20, new Color(color, 0.7f), 2f, false);
                DrawCircle(body.Position, 3f, color);
                break;
        }

        float health = body.MaxHp > 0f ? body.Hp / body.MaxHp : 0f;
        if (health < 0.999f)
        {
            DrawArc(body.Position, body.Radius + 5f, -Mathf.Pi * 0.5f,
                -Mathf.Pi * 0.5f + Mathf.Tau * health, 20, new Color(color, 0.85f), 2f, false);
        }
    }

    private void DrawAsteroid(Asteroid asteroid)
    {
        var body = asteroid.Body;
        Color color = RockColor.Lerp(Colors.White, asteroid.Flash);
        int count = Math.Min(asteroid.Shape.Length, _rockPoints.Length);

        for (int i = 0; i < count; i++)
        {
            float angle = asteroid.Spin + i * Mathf.Tau / count;
            float radius = body.Radius * asteroid.Shape[i];
            _rockPoints[i] = body.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            _rockOutline[i] = _rockPoints[i];
        }

        DrawColoredPolygon(_rockPoints, new Color(0.36f, 0.4f, 0.46f, 0.9f));

        _rockOutline[count] = _rockPoints[0];
        DrawPolyline(_rockOutline, color, 1.5f, true);
    }

    private void DrawOrbs()
    {
        if (Pickups is null) return;

        int used = 0;
        foreach (var orb in Pickups.Orbs)
        {
            if (!orb.Active) continue;
            if (!_viewBounds.HasPoint(orb.Position)) continue;
            if (used >= _orbSegments.Length - 8) break;

            // Small spinning gem rather than a flat dash.
            float angle = orb.Age * 1.6f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            var axisX = new Vector2(cos, sin) * 4.2f;
            var axisY = new Vector2(-sin, cos) * 4.2f;
            Vector2 p = orb.Position;
            Vector2 top = p - axisY;
            Vector2 right = p + axisX;
            Vector2 bottom = p + axisY;
            Vector2 left = p - axisX;

            _orbSegments[used++] = top;
            _orbSegments[used++] = right;
            _orbSegments[used++] = right;
            _orbSegments[used++] = bottom;
            _orbSegments[used++] = bottom;
            _orbSegments[used++] = left;
            _orbSegments[used++] = left;
            _orbSegments[used++] = top;
        }

        if (used == 0) return;

        FillTail(_orbSegments, used);
        DrawMultiline(_orbSegments, new Color("8dffb0"), 1.8f, false);
    }

    private void DrawBolts()
    {
        int friendly = 0;
        int hostile = 0;

        foreach (var bolt in Projectiles.Bolts)
        {
            if (!bolt.Active) continue;
            if (!_viewBounds.HasPoint(bolt.Position)) continue;

            Vector2 back = bolt.Position - bolt.Velocity.Normalized() * 12f;

            if (bolt.Hostile)
            {
                if (hostile >= _hostileSegments.Length - 2) continue;
                _hostileSegments[hostile++] = back;
                _hostileSegments[hostile++] = bolt.Position;
            }
            else
            {
                if (friendly >= _boltSegments.Length - 2) continue;
                _boltSegments[friendly++] = back;
                _boltSegments[friendly++] = bolt.Position;
            }
        }

        if (friendly > 0)
        {
            FillTail(_boltSegments, friendly);
            DrawMultiline(_boltSegments, BoltColor, 2f, false);
        }

        if (hostile > 0)
        {
            FillTail(_hostileSegments, hostile);
            DrawMultiline(_hostileSegments, HostileBoltColor, 2f, false);
        }
    }

    private void DrawExplosions()
    {
        foreach (ExplosionFx fx in _explosions)
        {
            float t = Mathf.Clamp(fx.Age / fx.Life, 0f, 1f);
            float ease = 1f - (1f - t) * (1f - t);
            float radius = fx.Radius * (0.18f + 0.92f * ease);
            float fade = 1f - t;

            DrawCircle(fx.Position, radius * 0.55f,
                new Color(1f, 0.45f, 0.1f, 0.16f * fade));
            DrawCircle(fx.Position, radius * 0.28f,
                new Color(1f, 0.9f, 0.55f, 0.22f * fade));
            DrawArc(fx.Position, radius, 0f, Mathf.Tau, 28,
                new Color(1f, 0.72f, 0.24f, 0.85f * fade), 2.2f, false);
            DrawArc(fx.Position, radius * 0.7f, 0f, Mathf.Tau, 22,
                new Color(1f, 1f, 0.85f, 0.45f * fade), 1.1f, false);

            for (int spark = 0; spark < 8; spark++)
            {
                float angle = spark * Mathf.Tau / 8f + fx.Position.X * 0.013f;
                Vector2 direction = Vector2.FromAngle(angle);
                float inner = radius * (0.55f + 0.12f * (spark % 3));
                float outer = radius * (1.05f + 0.12f * ((spark + 1) % 3));
                DrawLine(fx.Position + direction * inner,
                    fx.Position + direction * outer,
                    new Color(1f, 0.62f, 0.2f, 0.7f * fade), 1.5f, true);
            }
        }
    }

    private void DrawMissiles()
    {
        foreach (var missile in Projectiles.Missiles)
        {
            if (!missile.Active) continue;
            if (!_viewBounds.HasPoint(missile.Position)) continue;

            Vector2 forward = missile.Velocity.LengthSquared() > 1e-4f
                ? missile.Velocity.Normalized()
                : Vector2.Right;
            Vector2 side = forward.Orthogonal();
            Vector2 tail = missile.Position - forward * 6f;

            // Swept space-torpedo hull: long body, pointed warhead, rear fins.
            _missileBody[0] = missile.Position + forward * 9f;
            _missileBody[1] = missile.Position + forward * 5f + side * 2.4f;
            _missileBody[2] = missile.Position - forward * 3f + side * 2.8f;
            _missileBody[3] = tail;
            _missileBody[4] = missile.Position - forward * 3f - side * 2.8f;
            _missileBody[5] = missile.Position + forward * 5f - side * 2.4f;
            DrawColoredPolygon(_missileBody, new Color("5f7180"));
            DrawClosed(_missileBody, new Color("c5d2dc"), 0.9f);
            DrawLine(_missileBody[0], _missileBody[3], new Color("9fb0bd"), 0.8f);

            // Red warhead tip.
            _missileFin[0] = missile.Position + forward * 9.2f;
            _missileFin[1] = missile.Position + forward * 5.2f + side * 2.15f;
            _missileFin[2] = missile.Position + forward * 5.2f - side * 2.15f;
            DrawColoredPolygon(_missileFin, new Color("e54b3f"));
            DrawClosed(_missileFin, new Color("ffb09a"), 0.8f);
            DrawCircle(missile.Position + forward * 7.6f, 1.1f, new Color("bff7ff"));

            // Rear stabilizer fins.
            _missileFin[0] = tail + side * 1.8f;
            _missileFin[1] = tail + side * 5.8f - forward * 1.8f;
            _missileFin[2] = tail + side * 1.8f + forward * 2.0f;
            DrawColoredPolygon(_missileFin, new Color("9dacb8"));
            _missileFin[0] = tail - side * 1.8f;
            _missileFin[1] = tail - side * 5.8f - forward * 1.8f;
            _missileFin[2] = tail - side * 1.8f + forward * 2.0f;
            DrawColoredPolygon(_missileFin, new Color("9dacb8"));

            // Single rocket exhaust: bright nozzle plus a short fading plume.
            DrawLine(tail, tail - forward * 10f,
                new Color(1f, 0.48f, 0.16f, 0.28f), 3.5f, false);
            DrawLine(tail - forward * 1f, tail - forward * 7f,
                new Color(1f, 0.78f, 0.32f, 0.7f), 1.8f, false);
            DrawCircle(tail, 2.2f, new Color("ffb45c"));
        }
    }

    private void DrawBeams()
    {
        foreach (var beam in Projectiles.Beams)
        {
            DrawLine(beam.From, beam.To, new Color(beam.Color, 0.18f * beam.Alpha), beam.Width * 3f, false);
            DrawLine(beam.From, beam.To, new Color(beam.Color, 0.9f * beam.Alpha), beam.Width, false);
            DrawLine(beam.From, beam.To, new Color(1f, 1f, 1f, 0.85f * beam.Alpha), beam.Width * 0.35f, false);
        }
    }

    private void DrawReticle()
    {
        if (AimTarget is null || !AimTarget.Alive) return;

        DrawLine(Ship.Body.Position, AimTarget.Position, new Color(0.55f, 0.95f, 1f, 0.12f), 1f);
        float radius = AimTarget.Radius + 7f;
        DrawArc(AimTarget.Position, radius, -Mathf.Pi * 0.35f, Mathf.Pi * 0.35f, 10,
            new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, false);
        DrawArc(AimTarget.Position, radius, Mathf.Pi * 0.65f, Mathf.Pi * 1.35f, 10,
            new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, false);
    }

    private void DrawDebugShapes()
    {
        var body = Ship.Body;
        Vector2 a = body.SegmentA;
        Vector2 b = body.SegmentB;
        Vector2 side = body.Direction.Orthogonal() * body.Radius;

        DrawLine(a + side, b + side, DebugColor, 1f);
        DrawLine(a - side, b - side, DebugColor, 1f);
        DrawArc(a, body.Radius, body.Heading + Mathf.Pi * 0.5f, body.Heading + Mathf.Pi * 1.5f,
            10, DebugColor, 1f, false);
        DrawArc(b, body.Radius, body.Heading - Mathf.Pi * 0.5f, body.Heading + Mathf.Pi * 0.5f,
            10, DebugColor, 1f, false);

        foreach (var other in World.Bodies)
        {
            if (!other.Alive) continue;
            DrawCircle(other.Position, other.Radius, new Color(0.2f, 1f, 0.6f, 0.1f));
        }
    }

    private static void BuildPolygon(Vector2 center, float radius, int sides, float rotation, Vector2[] buffer)
    {
        for (int i = 0; i < sides && i < buffer.Length; i++)
        {
            float angle = rotation + i * Mathf.Tau / sides;
            buffer[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
    }

    private void DrawClosed(Vector2[] points, Color color, float width)
    {
        DrawPolyline(points, color, width, true);
        DrawLine(points[^1], points[0], color, width, true);
    }

    private static void BuildOutline(Vector2[] points, Vector2[] outline)
    {
        int count = outline.Length - 1;
        for (int i = 0; i < count; i++) outline[i] = points[i];
        outline[count] = points[0];
    }

    /// <summary>
    /// Unused slots are parked far off-screen: DrawMultiline needs a full array
    /// and we refuse to allocate a trimmed copy every frame.
    /// </summary>
    private static void FillTail(Vector2[] buffer, int used)
    {
        for (int i = used; i < buffer.Length; i++) buffer[i] = Offscreen;
    }

    private static Color KindColor(EnemyKind kind) => kind switch
    {
        EnemyKind.Drone => new Color("ff6b9d"),
        EnemyKind.Spitter => new Color("ffb86b"),
        EnemyKind.Rammer => new Color("ff5252"),
        EnemyKind.Elite => EliteColor,
        _ => Colors.White,
    };
}
