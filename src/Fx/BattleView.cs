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
    private static readonly Color BoltColor = new("ff9e3d");
    // Shell palette echoes the ship: chrome body, cyan edge, magenta ogive,
    // with the reference round's banding in orange and cyan.
    private static readonly Color ShellBodyColor = new("dfeef8");
    private static readonly Color ShellRimColor = new("00f0ff");
    private static readonly Color ShellNoseColor = new("ff2e97");
    private static readonly Color ShellBandColor = new("ff9e3d");
    private static readonly Color ShellBandCool = new("00f0ff");
    private static readonly Color HostileBoltColor = new("ff4fd8");
    private static readonly Color RockColor = new("9d4edd");
    private static readonly Color EliteColor = new("c084fc");
    private static readonly Color DebugColor = new(0.2f, 1f, 0.6f, 0.55f);
    private static readonly Color DeepPurple = new("2a0f4a");
    private static readonly Color SpaceVoid = new("05020c");
    private static readonly Color NeonCyan = new("00f0ff");
    private static readonly Color NeonMagenta = new("ff2e97");
    private static readonly Vector2 Offscreen = new(-100000f, -100000f);

    private readonly List<Vector2> _stars = new(220);
    private ImageTexture? _vignette;

    private readonly Vector2[] _cannonBody = new Vector2[7];
    private readonly Vector2[] _cannonNose = new Vector2[5];
    private readonly Vector2[] _cannonBand = new Vector2[4];
    private readonly Vector2[] _orbSegments = new Vector2[PickupSystem.MaxOrbs * 8];
    private readonly Vector2[] _boltSegments = new Vector2[ProjectileSystem.MaxBolts * 2];
    private readonly Vector2[] _hostileSegments = new Vector2[ProjectileSystem.MaxBolts * 2];

    private readonly Vector2[] _flame = new Vector2[3];
    private readonly Vector2[] _chevron = new Vector2[3];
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
    public double Now;

    public float[]? HardpointFlashes;
    public Vector2[]? HardpointAims;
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
        var random = new Random(1986);
        for (int i = 0; i < 220; i++)
        {
            _stars.Add(new Vector2(
                random.Next(-2600, 2600),
                random.Next(-2000, 2000)));
        }

        if (Projectiles is not null)
            Projectiles.Explosion += AddExplosion;
    }

    public override void _ExitTree()
    {
        if (Projectiles is not null)
            Projectiles.Explosion -= AddExplosion;
    }

    /// <summary>
    /// Screen-edge warning: a faint CRT vignette all the time, brighter on a hit,
    /// and a slow pulse while the hull is under a third.
    /// </summary>
    private void DrawDamageVignette()
    {
        float hull = Ship is not null && Ship.Body.MaxHp > 0f
            ? Ship.Body.Hp / Ship.Body.MaxHp
            : 1f;
        float low = Mathf.Clamp((0.3f - hull) / 0.3f, 0f, 1f);
        float pulse = 0.65f + 0.35f * Mathf.Sin((float)Now * 6f);
        float strength = Mathf.Clamp(0.10f + DamageFlash * 0.6f + low * 0.6f * pulse,
            0f, 0.9f);
        if (strength <= 0.011f) return;

        Vector2 size = GetViewportRect().Size;
        Vector2 origin = ViewCenter - size * 0.5f;
        DrawTextureRect(VignetteTexture(), new Rect2(origin, size), false,
            new Color(1f, 1f, 1f, strength));
    }

    private ImageTexture VignetteTexture()
    {
        if (_vignette is not null) return _vignette;

        const int resolution = 128;
        var image = Image.CreateEmpty(resolution, resolution, false, Image.Format.Rgba8);
        for (int y = 0; y < resolution; y++)
        {
            float ny = (y + 0.5f) / resolution * 2f - 1f;
            for (int x = 0; x < resolution; x++)
            {
                float nx = (x + 0.5f) / resolution * 2f - 1f;
                float distance = Mathf.Sqrt(nx * nx + ny * ny);
                float t = Mathf.Clamp((distance - 0.55f) / 0.85f, 0f, 1f);
                image.SetPixel(x, y,
                    new Color(1f, 0.16f, 0.32f, Mathf.Pow(t, 1.7f)));
            }
        }

        _vignette = ImageTexture.CreateFromImage(image);
        return _vignette;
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

        DrawBackground();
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

        DrawDamageVignette();

        _drawUsec += (long)Time.GetTicksUsec() - start;
        _drawFrames++;
    }

    private void DrawBackground()
    {
        float left = ViewCenter.X - 900f;
        float top = ViewCenter.Y - 540f;
        const int bands = 24;
        float bandHeight = 1080f / bands;

        for (int i = 0; i < bands; i++)
        {
            Color color = DeepPurple.Lerp(SpaceVoid, i / (bands - 1f));
            DrawRect(new Rect2(left, top + i * bandHeight, 1800f, bandHeight + 1f), color);
        }

        float minX = ViewCenter.X - 780f;
        float maxX = ViewCenter.X + 780f;
        float minY = ViewCenter.Y - 520f;
        float maxY = ViewCenter.Y + 520f;
        foreach (Vector2 star in _stars)
        {
            if (star.X < minX || star.X > maxX || star.Y < minY || star.Y > maxY) continue;
            DrawCircle(star, 1.2f, new Color(0.85f, 0.95f, 1f, 0.7f));
        }

        const float spacing = 160f;
        int startX = (int)Math.Floor((ViewCenter.X - 760f) / spacing);
        int endX = (int)Math.Ceiling((ViewCenter.X + 760f) / spacing);
        for (int i = startX; i <= endX; i++)
        {
            float x = i * spacing;
            Color color = i % 4 == 0
                ? new Color(NeonMagenta, 0.24f)
                : new Color(NeonCyan, 0.13f);
            DrawLine(new Vector2(x, minY), new Vector2(x, maxY), color, 1f);
        }

        int startY = (int)Math.Floor((ViewCenter.Y - 500f) / spacing);
        int endY = (int)Math.Ceiling((ViewCenter.Y + 500f) / spacing);
        for (int i = startY; i <= endY; i++)
        {
            float y = i * spacing;
            Color color = i % 4 == 0
                ? new Color(NeonMagenta, 0.24f)
                : new Color(NeonCyan, 0.13f);
            DrawLine(new Vector2(minX, y), new Vector2(maxX, y), color, 1f);
        }

        DrawArc(ViewCenter, 620f, 0f, Mathf.Tau, 96,
            new Color(NeonCyan, 0.035f), 1f, false);
    }

    private void DrawArena()
    {
        // The barrier only matters near the edge; skip it for most of the run.
        float distance = ViewCenter.Length();
        if (distance + 900f >= Arena.SoftRadius)
        {
            DrawArc(Vector2.Zero, Arena.SoftRadius, 0f, Mathf.Tau, 96,
                new Color(NeonCyan, 0.10f), 2f, false);
        }

        if (distance + 900f >= Arena.HardRadius)
        {
            DrawArc(Vector2.Zero, Arena.HardRadius, 0f, Mathf.Tau, 96,
                new Color(NeonMagenta, 0.22f), 3f, false);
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
        DrawColoredPolygon(_flame, new Color(NeonMagenta, 0.82f));

        _flame[0] = new Vector2(-29.6f, -1.2f);
        _flame[1] = new Vector2(-29.6f - flameLength * 0.62f, 0f);
        _flame[2] = new Vector2(-29.6f, 1.2f);
        DrawColoredPolygon(_flame, new Color(NeonCyan, 0.78f));

        DrawColoredPolygon(ShipArt.EngineBlock, new Color("101a2b"));
        DrawClosed(ShipArt.EngineBlock, ShipArt.PodEdge, 1f);
        DrawColoredPolygon(ShipArt.NozzleBell, ShipArt.EngineMetal);
        DrawClosed(ShipArt.NozzleBell, new Color("d6f6ff"), 1.2f);
        DrawCircle(new Vector2(-29.6f, 0f), 4.6f, new Color("05020c"));
        DrawCircle(new Vector2(-29.6f, 0f), 2.2f, NeonMagenta);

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

            Vector2 worldAim = HardpointAims is not null && i < HardpointAims.Length &&
                               HardpointAims[i].LengthSquared() > 1e-6f
                ? HardpointAims[i]
                : Ship.AimDirection;
            Vector2 localAim = worldAim.Rotated(-body.Heading);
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

    /// <summary>
    /// Draws a hull from the approved roster mock. The art is authored nose +X, so
    /// the whole shape is rotated once toward the enemy's facing instead of
    /// rebuilding world-space points per frame.
    /// </summary>
    private void DrawEnemy(EnemyUnit enemy)
    {
        var body = enemy.Body;
        float flash = enemy.Flash;
        float facing = EnemyFacing(enemy);
        Color rim = KindColor(enemy.Kind).Lerp(Colors.White, flash);

        // The tell has to read before the dash, so the ring sits in world space.
        if (enemy is RammerEnemy { State: RammerState.Telegraph } tell)
        {
            float progress = tell.TelegraphProgress;
            float warn = body.Radius + 34f - 26f * progress;
            DrawArc(body.Position, warn, 0f, Mathf.Tau, 24,
                new Color(1f, 0.32f, 0.24f, 0.55f + 0.35f * progress), 1.8f, false);
            DrawArc(body.Position, warn + 6f, 0f, Mathf.Tau, 24,
                new Color(1f, 0.32f, 0.24f, 0.16f + 0.18f * progress), 1f, false);
        }

        DrawSetTransform(body.Position, facing, Vector2.One);

        switch (enemy.Kind)
        {
            case EnemyKind.Drone:
            {
                Color fill = EnemyArt.DroneFill.Lerp(Colors.White, flash * 0.85f);
                Color detail = EnemyArt.DroneDetail.Lerp(Colors.White, flash);

                DrawColoredPolygon(EnemyArt.DroneHull, fill);
                DrawClosed(EnemyArt.DroneHull, rim, 1.4f);
                DrawPolyline(EnemyArt.DroneSpine, detail, 0.7f, false);
                DrawPolyline(EnemyArt.DroneCanopy, detail, 0.7f, false);
                DrawColoredPolygon(EnemyArt.DroneThruster, new Color(rim, 0.55f));
                DrawCircle(new Vector2(1.6f, 0f), 1.5f,
                    EnemyArt.DroneCore.Lerp(Colors.White, flash));
                break;
            }

            case EnemyKind.Spitter:
            {
                float charge = (enemy as SpitterEnemy)?.Charge01(Now) ?? 0f;
                Color fill = EnemyArt.SpitterFill.Lerp(Colors.White, flash * 0.85f);
                Color detail = EnemyArt.SpitterDetail.Lerp(Colors.White, flash);
                Color core = EnemyArt.SpitterCore.Lerp(Colors.White, flash);

                DrawColoredPolygon(EnemyArt.SpitterBarrelPort, fill);
                DrawClosed(EnemyArt.SpitterBarrelPort, rim, 1.1f);
                DrawColoredPolygon(EnemyArt.SpitterBarrelStarboard, fill);
                DrawClosed(EnemyArt.SpitterBarrelStarboard, rim, 1.1f);
                DrawColoredPolygon(EnemyArt.SpitterHull, fill);
                DrawClosed(EnemyArt.SpitterHull, rim, 1.4f);
                DrawColoredPolygon(EnemyArt.SpitterBarrel, fill);
                DrawClosed(EnemyArt.SpitterBarrel, rim, 1.1f);

                // Three rotor ticks make the pod read as armed even at 1:1.
                float spin = (float)Now * 1.4f;
                for (int i = 0; i < 3; i++)
                {
                    float start = spin + i * Mathf.Tau / 3f;
                    DrawArc(Vector2.Zero, 6.4f, start, start + 0.7f, 4, detail, 0.9f, false);
                }

                if (charge > 0f)
                {
                    DrawCircle(Vector2.Zero, 7f + 3f * charge,
                        new Color(rim, 0.12f + 0.2f * charge));
                    DrawCircle(new Vector2(18.4f, 0f), 1.6f + 2.2f * charge,
                        new Color(core, 0.45f + 0.55f * charge));
                }

                DrawCircle(Vector2.Zero, 2.6f + 1.2f * charge, rim);
                DrawCircle(Vector2.Zero, 1.2f, core);
                break;
            }

            case EnemyKind.Rammer:
            {
                Color fill = EnemyArt.RammerFill.Lerp(Colors.White, flash * 0.85f);
                Color detail = EnemyArt.RammerDetail.Lerp(Colors.White, flash);
                Color hot = EnemyArt.RammerHot.Lerp(Colors.White, flash);

                DrawColoredPolygon(EnemyArt.RammerHull, fill);
                DrawClosed(EnemyArt.RammerHull, rim, 1.5f);
                DrawPolyline(EnemyArt.RammerSpine, hot, 0.8f, false);
                DrawPolyline(EnemyArt.RammerPlate, detail, 0.8f, false);
                DrawMultiline(EnemyArt.RammerNozzles, hot, 1.1f, false);
                DrawCircle(new Vector2(16.6f, 0f), 1.7f,
                    EnemyArt.RammerCore.Lerp(Colors.White, flash));

                if (enemy is RammerEnemy { State: RammerState.Telegraph } rammerTell)
                {
                    // Chevrons converge on the locked dash line as the tell runs out.
                    float progress = rammerTell.TelegraphProgress;
                    float reach = body.Radius + 40f - 14f * progress;
                    _chevron[0] = new Vector2(reach, -5f);
                    _chevron[1] = new Vector2(reach + 5f, 0f);
                    _chevron[2] = new Vector2(reach, 5f);
                    DrawPolyline(_chevron, new Color(1f, 0.35f, 0.28f, 0.5f + 0.45f * progress), 1.4f, true);

                    _chevron[0] = new Vector2(reach + 9f, -5f);
                    _chevron[1] = new Vector2(reach + 14f, 0f);
                    _chevron[2] = new Vector2(reach + 9f, 5f);
                    DrawPolyline(_chevron, new Color(1f, 0.35f, 0.28f, 0.35f + 0.35f * progress), 1.2f, true);
                }
                break;
            }

            case EnemyKind.Elite:
            {
                float charge = (enemy as EliteEnemy)?.Charge01(Now) ?? 0f;
                Color fill = EnemyArt.EliteFill.Lerp(Colors.White, flash * 0.85f);
                Color detail = EnemyArt.EliteDetail.Lerp(Colors.White, flash);
                Color core = EnemyArt.EliteCore.Lerp(Colors.White, flash);

                DrawColoredPolygon(EnemyArt.EliteBarrelPort, fill);
                DrawClosed(EnemyArt.EliteBarrelPort, rim, 1.1f);
                DrawColoredPolygon(EnemyArt.EliteBarrelStarboard, fill);
                DrawClosed(EnemyArt.EliteBarrelStarboard, rim, 1.1f);
                DrawColoredPolygon(EnemyArt.EliteHull, fill);
                DrawClosed(EnemyArt.EliteHull, rim, 1.6f);
                DrawColoredPolygon(EnemyArt.EliteBarrel, fill);
                DrawClosed(EnemyArt.EliteBarrel, rim, 1.1f);

                DrawPolyline(EnemyArt.EliteSpine, detail, 0.8f, false);
                DrawPolyline(EnemyArt.EliteBracePort, detail, 0.8f, false);
                DrawPolyline(EnemyArt.EliteBraceStarboard, detail, 0.8f, false);

                Color pod = charge > 0f ? fill.Lerp(core, 0.3f + 0.3f * charge) : fill;
                DrawCircle(EnemyArt.ElitePodPort, 3.4f, pod);
                DrawArc(EnemyArt.ElitePodPort, 3.4f, 0f, Mathf.Tau, 12, rim, 1f, false);
                DrawCircle(EnemyArt.ElitePodStarboard, 3.4f, pod);
                DrawArc(EnemyArt.ElitePodStarboard, 3.4f, 0f, Mathf.Tau, 12, rim, 1f, false);

                DrawArc(Vector2.Zero, 9f, 0f, Mathf.Tau, 24, new Color(rim, 0.22f), 0.8f, false);
                float spin = (float)Now * 0.7f;
                for (int i = 0; i < 3; i++)
                {
                    float start = spin + i * Mathf.Tau / 3f;
                    DrawArc(Vector2.Zero, 9f, start, start + 0.5f, 5, new Color(rim, 0.85f), 1f, false);
                }

                DrawColoredPolygon(EnemyArt.EliteCoreHex,
                    EnemyArt.ElitePlate.Lerp(Colors.White, flash * 0.5f));
                DrawClosed(EnemyArt.EliteCoreHex, core, 1f);
                DrawCircle(Vector2.Zero, 2f + 0.8f * charge, core);
                break;
            }
        }

        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        float health = body.MaxHp > 0f ? body.Hp / body.MaxHp : 0f;
        if (health < 0.999f)
        {
            DrawArc(body.Position, body.Radius + 5f, 0f, Mathf.Tau, 28,
                new Color(rim, 0.14f), 2f, false);
            DrawArc(body.Position, body.Radius + 5f, -Mathf.Pi * 0.5f,
                -Mathf.Pi * 0.5f + Mathf.Tau * health, 24, new Color(rim, 0.9f), 2f, false);
        }
    }

    /// <summary>
    /// Drone chases with its nose into its velocity; the shooters and orbiters aim
    /// their hulls at the ship so their barrels line up with their shots. A rammer
    /// holds the locked dash line through the tell.
    /// </summary>
    private float EnemyFacing(EnemyUnit enemy)
    {
        var body = enemy.Body;

        if (enemy is RammerEnemy rammer)
        {
            if (rammer.State == RammerState.Telegraph) return rammer.DashDirection.Angle();
            if (rammer.State == RammerState.Dash && body.TotalVelocity.LengthSquared() > 4f)
                return body.TotalVelocity.Angle();
        }

        if (enemy.Kind == EnemyKind.Drone)
        {
            return body.TotalVelocity.LengthSquared() > 4f
                ? body.TotalVelocity.Angle()
                : body.Heading;
        }

        Vector2 toShip = Ship.Body.Position - body.Position;
        return toShip.LengthSquared() > 0.01f ? toShip.Angle() : body.Heading;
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

        DrawColoredPolygon(_rockPoints, new Color(0.1f, 0.06f, 0.2f, 0.92f));

        // A few interior facets keep the rock from reading as a flat decal.
        for (int i = 0; i < count; i += 3)
        {
            DrawLine(body.Position, _rockPoints[i],
                new Color(0.55f, 0.28f, 0.8f, 0.28f), 1f);
        }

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
        DrawMultiline(_orbSegments, new Color(0.13f, 0.9f, 0.78f, 0.18f), 6f, false);
        DrawMultiline(_orbSegments, new Color("22e6c8"), 1.8f, false);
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
            else if (bolt.AoeRadius <= 0f)
            {
                // Cannon shells get their own bullet-shaped pass below.
                if (friendly >= _boltSegments.Length - 2) continue;
                _boltSegments[friendly++] = back;
                _boltSegments[friendly++] = bolt.Position;
            }
        }

        if (friendly > 0)
        {
            FillTail(_boltSegments, friendly);
            DrawMultiline(_boltSegments, new Color(BoltColor, 0.14f), 4.5f, false);
            DrawMultiline(_boltSegments, BoltColor, 1.3f, false);
        }

        if (hostile > 0)
        {
            FillTail(_hostileSegments, hostile);
            DrawMultiline(_hostileSegments, new Color(HostileBoltColor, 0.12f), 7f, false);
            DrawMultiline(_hostileSegments, HostileBoltColor, 2f, false);
        }

        // Cannon shells are drawn as a small artillery round: olive body, lighter
        // ogive, copper driving band, white band and a tapered base, with a short
        // tracer behind. The blast itself is the shared Explosion effect.
        foreach (var bolt in Projectiles.Bolts)
        {
            if (!bolt.Active || bolt.Hostile || bolt.AoeRadius <= 0f) continue;
            if (!_viewBounds.HasPoint(bolt.Position)) continue;

            // 1.5x smaller than the initial shell drawing.
            const float scale = 2f / 3f;
            Vector2 forward = bolt.Velocity.Normalized();
            Vector2 side = new(-forward.Y, forward.X);
            float halfWidth = Mathf.Max(2.6f, bolt.Radius * 0.7f) * scale;
            Vector2 shoulder = bolt.Position + forward * (4f * scale);
            Vector2 baseEnd = bolt.Position - forward * (8.5f * scale);
            Vector2 tail = bolt.Position - forward * (11f * scale);
            Vector2 tip = bolt.Position + forward * (11f * scale);

            DrawLine(tail - forward * (6f * scale), tail,
                new Color(1f, 0.55f, 0.18f, 0.2f), 3.4f * scale, true);

            _cannonBody[0] = tip;
            _cannonBody[1] = shoulder - side * (halfWidth * 0.9f);
            _cannonBody[2] = baseEnd - side * halfWidth;
            _cannonBody[3] = tail - side * (halfWidth * 0.66f);
            _cannonBody[4] = tail + side * (halfWidth * 0.66f);
            _cannonBody[5] = baseEnd + side * halfWidth;
            _cannonBody[6] = shoulder + side * (halfWidth * 0.9f);
            DrawColoredPolygon(_cannonBody, ShellBodyColor);

            _cannonNose[0] = shoulder - side * (halfWidth * 0.9f);
            _cannonNose[1] = bolt.Position + forward * (7.5f * scale) -
                             side * (halfWidth * 0.5f);
            _cannonNose[2] = tip;
            _cannonNose[3] = bolt.Position + forward * (7.5f * scale) +
                             side * (halfWidth * 0.5f);
            _cannonNose[4] = shoulder + side * (halfWidth * 0.9f);
            DrawColoredPolygon(_cannonNose, ShellNoseColor);

            DrawShellBand(bolt.Position, forward, side, halfWidth,
                5.4f * scale, 1.1f * scale, ShellBandColor);
            DrawShellBand(bolt.Position, forward, side, halfWidth,
                7.2f * scale, 1.1f * scale, ShellBandColor);
            DrawShellBand(bolt.Position, forward, side, halfWidth,
                9.2f * scale, 1.4f * scale, ShellBandCool);

            DrawClosed(_cannonBody, ShellRimColor, 0.8f * scale);
        }
    }

    private void DrawShellBand(Vector2 position, Vector2 forward, Vector2 side,
        float halfWidth, float offset, float halfThickness, Color color)
    {
        Vector2 center = position - forward * offset;
        _cannonBand[0] = center - forward * halfThickness - side * halfWidth;
        _cannonBand[1] = center + forward * halfThickness - side * halfWidth;
        _cannonBand[2] = center + forward * halfThickness + side * halfWidth;
        _cannonBand[3] = center - forward * halfThickness + side * halfWidth;
        DrawColoredPolygon(_cannonBand, color);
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
                new Color(NeonMagenta, 0.16f * fade));
            DrawCircle(fx.Position, radius * 0.28f,
                new Color(1f, 0.85f, 0.96f, 0.26f * fade));
            DrawArc(fx.Position, radius, 0f, Mathf.Tau, 28,
                new Color(NeonMagenta, 0.85f * fade), 2.2f, false);
            DrawArc(fx.Position, radius * 0.7f, 0f, Mathf.Tau, 22,
                new Color(1f, 0.94f, 1f, 0.5f * fade), 1.1f, false);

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
            DrawColoredPolygon(_missileBody, new Color("1a1230"));
            DrawClosed(_missileBody, new Color("00f0ff"), 0.9f);
            DrawLine(_missileBody[0], _missileBody[3], new Color("4a6182"), 0.8f);

            // Hot magenta warhead tip.
            _missileFin[0] = missile.Position + forward * 9.2f;
            _missileFin[1] = missile.Position + forward * 5.2f + side * 2.15f;
            _missileFin[2] = missile.Position + forward * 5.2f - side * 2.15f;
            DrawColoredPolygon(_missileFin, new Color("ff2e97"));
            DrawClosed(_missileFin, new Color("ff9edb"), 0.8f);
            DrawCircle(missile.Position + forward * 7.6f, 1.1f, new Color("fff0fa"));

            // Rear stabilizer fins.
            _missileFin[0] = tail + side * 1.8f;
            _missileFin[1] = tail + side * 5.8f - forward * 1.8f;
            _missileFin[2] = tail + side * 1.8f + forward * 2.0f;
            DrawColoredPolygon(_missileFin, new Color("3d5c7a"));
            _missileFin[0] = tail - side * 1.8f;
            _missileFin[1] = tail - side * 5.8f - forward * 1.8f;
            _missileFin[2] = tail - side * 1.8f + forward * 2.0f;
            DrawColoredPolygon(_missileFin, new Color("3d5c7a"));

            // Single rocket exhaust: bright nozzle plus a short fading plume.
            DrawLine(tail, tail - forward * 10f,
                new Color(NeonMagenta, 0.28f), 3.5f, false);
            DrawLine(tail - forward * 1f, tail - forward * 7f,
                new Color(new Color("ff6ad5"), 0.7f), 1.8f, false);
            DrawCircle(tail, 2.2f, new Color("ff6ad5"));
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

    private void DrawClosed(Vector2[] points, Color color, float width)
    {
        DrawPolyline(points, color, width, true);
        DrawLine(points[^1], points[0], color, width, true);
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
