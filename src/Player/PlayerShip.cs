using Godot;

namespace Rosinante.Player;

/// <summary>
/// M1 flight model: strafe movement with a hull that turns toward the aim
/// direction, plus the recoil accumulator from PLAN §7.5.
///
/// Visual only for now — M2 replaces the placeholder drawing with the capsule
/// collider and the real hardpoint layout.
/// </summary>
public partial class PlayerShip : Node2D
{
    private static readonly Color HullColor = new("7fe7ff");
    private static readonly Color TrimColor = new("2aa8c4");
    private static readonly Color FlameColor = new("ffb347");

    public Vector2 Velocity;
    public Vector2 RecoilVelocity;
    public Vector2 AimDirection = Vector2.Right;

    public float Mass = 1f;
    public float MaxSpeed = 300f;
    public float Acceleration = 2200f;
    public float Drag = 6f;
    public float RecoilCap = 90f;
    public float RecoilDecay = 5f;
    public float TurnRate = 10f;

    /// <summary>World-space nose mount, matching the 1:2 hull drawn below.</summary>
    public Vector2 MuzzlePosition => Position + AimDirection * 18f;

    private float _bank;
    private float _muzzleFlash;
    private float _time;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        Vector2 input = ReadMoveInput();
        Velocity += input * Acceleration * dt;
        Velocity *= Mathf.Exp(-Drag * dt);
        if (Velocity.Length() > MaxSpeed)
            Velocity = Velocity.Normalized() * MaxSpeed;

        RecoilVelocity *= Mathf.Exp(-RecoilDecay * dt);
        if (RecoilVelocity.Length() > RecoilCap)
            RecoilVelocity = RecoilVelocity.Normalized() * RecoilCap;

        Vector2 total = Velocity + RecoilVelocity;
        float hardCap = MaxSpeed + 120f;
        if (total.Length() > hardCap) total = total.Normalized() * hardCap;

        Position += total * dt;

        if (AimDirection.LengthSquared() > 1e-4f)
        {
            Rotation = Mathf.RotateToward(Rotation, AimDirection.Angle(), TurnRate * dt);
        }

        // 2D has no roll — bank as a small horizontal squash on the visual only.
        Vector2 lateralDir = AimDirection.Orthogonal();
        float lateral = Velocity.Dot(lateralDir) / MaxSpeed;
        _bank = Mathf.Lerp(_bank, lateral, Mathf.Clamp(dt * 6f, 0f, 1f));
        Scale = new Vector2(1f - 0.06f * Mathf.Abs(_bank), 1f);

        _muzzleFlash = Mathf.Max(0f, _muzzleFlash - dt * 8f);
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public void ApplyRecoil(Vector2 direction, float impulse)
    {
        RecoilVelocity -= direction * impulse / Mass;
        _muzzleFlash = 1f;
    }

    private static Vector2 ReadMoveInput()
    {
        Vector2 input = Vector2.Zero;

        if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) input.Y -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) input.Y += 1f;
        if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) input.X -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) input.X += 1f;

        return input.LengthSquared() > 1f ? input.Normalized() : input;
    }

    public override void _Draw()
    {
        // 48 x 20 hull, 1:2-ish silhouette with a pointed nose.
        Vector2[] hull =
        {
            new(24, 0), new(12, 7), new(-10, 9), new(-20, 6),
            new(-20, -6), new(-10, -9), new(12, -7),
        };
        DrawColoredPolygon(hull, HullColor);

        Vector2[] outline = new Vector2[hull.Length + 1];
        hull.CopyTo(outline, 0);
        outline[^1] = hull[0];
        DrawPolyline(outline, TrimColor, 1.5f, true);

        // Cockpit accent.
        DrawColoredPolygon(new[]
        {
            new Vector2(14, 0), new Vector2(4, 3.5f), new Vector2(-2, 0), new Vector2(4, -3.5f),
        }, TrimColor);

        // Engine flare, length jitters so the ship reads as alive even when idle.
        float thrust = Mathf.Clamp(Velocity.Length() / MaxSpeed, 0.25f, 1f);
        float flicker = 0.75f + 0.25f * Mathf.Sin(_time * 40f);
        float length = (6f + 12f * thrust) * flicker;
        DrawColoredPolygon(new[]
        {
            new Vector2(-20, 4), new Vector2(-20 - length, 0), new Vector2(-20, -4),
        }, new Color(FlameColor, 0.85f));

        // Muzzle flash at the hardpoint.
        if (_muzzleFlash > 0f)
        {
            DrawCircle(new Vector2(24, 0), 3f + 5f * _muzzleFlash,
                new Color(1f, 0.95f, 0.7f, _muzzleFlash));
        }
    }
}
