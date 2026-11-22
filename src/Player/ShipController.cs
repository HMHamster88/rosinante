using Godot;
using Rosinante.Core.Physics;
using Rosinante.Weapons;

namespace Rosinante.Player;

/// <summary>
/// The Rosinante's kinematic controller (PLAN §6/§7.5): a stretched capsule,
/// strafe movement, hull that turns toward the aim direction, and a recoil
/// accumulator that composes with input instead of stealing it.
/// </summary>
public sealed class ShipController
{
    public ArcadeBody Body { get; }

    public Vector2 AimDirection = Vector2.Right;

    public float MaxSpeed = 300f;
    public float MaxReverseSpeed = 140f;
    public float Acceleration = 900f;
    public float Drag = 1.8f;
    public float LateralGrip = 4f;
    public float TurnRate = 3.4f;
    public float RecoilDecay = 5f;
    public float RecoilCap = 120f;

    /// <summary>Seconds of invulnerability granted after taking a hit (upgradeable).</summary>
    public float HitInvulnerability = 0.6f;

    /// <summary>Global multiplier on weapon recoil (reduced by upgrades).</summary>
    public float RecoilScale = 1f;

    public double InvulnerableUntil;
    public int Deaths { get; private set; }

    private Vector2 _inputVelocity;
    private Vector2 _recoil;

    public ShipController()
    {
        // 36 x 18 hitbox under the 48 x 24 sprite (1:2 silhouette, forgiving).
        Body = new ArcadeBody
        {
            Shape = BodyShape.Capsule,
            Radius = 9f,
            HalfSegment = 9f,
            Mass = 1f,
            Restitution = 0.1f,
            ExternalDecay = 6f,
            Layer = CollisionLayer.Ship,
            Hp = 100f,
            MaxHp = 100f,
        };
    }

    public Vector2 Muzzle => Body.Position + AimDirection * 12f;

    /// <summary>World muzzle position for a fixed hardpoint.</summary>
    public Vector2 HardpointMuzzle(int hardpoint) =>
        Body.Position + Hardpoints.Muzzle[Hardpoints.Clamp(hardpoint)].Rotated(Body.Heading);

    /// <summary>World direction at the center of a hardpoint arc.</summary>
    public Vector2 HardpointArcCenter(int hardpoint) =>
        Body.Position + Hardpoints.ArcCenterLocal(hardpoint).Rotated(Body.Heading);

    public Vector2 HardpointArcDirection(int hardpoint) =>
        Hardpoints.ArcCenterLocal(hardpoint).Rotated(Body.Heading).Normalized();

    /// <summary>Clamps a world-space aim direction to the slot's firing fan.</summary>
    public Vector2 ClampAimToHardpoint(int hardpoint, Vector2 aim)
    {
        int index = Hardpoints.Clamp(hardpoint);
        float half = Hardpoints.HalfAngleRadians(index);
        Vector2 center = HardpointArcDirection(index);
        if (half >= Mathf.Pi || aim.LengthSquared() < 1e-6f)
            return half >= Mathf.Pi ? aim.Normalized() : center;

        float delta = center.AngleTo(aim.Normalized());
        if (Mathf.Abs(delta) <= half) return aim.Normalized();

        float edge = center.Angle() + (delta >= 0f ? half : -half);
        return Vector2.FromAngle(edge);
    }

    public bool AimInsideHardpoint(int hardpoint, Vector2 direction) =>
        Mathf.Abs(HardpointArcDirection(hardpoint).AngleTo(direction)) <=
        Hardpoints.HalfAngleRadians(hardpoint);

    public Vector2 RecoilVelocity => _recoil;

    public void Update(double delta, float thrust, float turn, Vector2 aimDirection)
    {
        float dt = (float)delta;

        // Weapons aim independently of the hull: the ship is a gun platform,
        // not a turret. Only the guns track the target/cursor.
        if (aimDirection.LengthSquared() > 1e-6f)
            AimDirection = aimDirection.Normalized();

        // Asteroids-style steering: A/D rotate the hull, W/S thrust along it.
        Body.Heading = Mathf.Wrap(Body.Heading + turn * TurnRate * dt, -Mathf.Pi, Mathf.Pi);
        Vector2 forward = Body.Direction;

        if (Mathf.Abs(thrust) > 0.001f)
        {
            float scale = thrust > 0f ? 1f : 0.55f;
            _inputVelocity += forward * (thrust * Acceleration * scale * dt);
        }

        // No strafing: bleed off the sideways component so the ship's velocity
        // follows its nose instead of sliding like a puck.
        float forwardSpeed = _inputVelocity.Dot(forward);
        Vector2 lateral = _inputVelocity - forward * forwardSpeed;
        lateral *= Mathf.Exp(-LateralGrip * dt);
        _inputVelocity = forward * forwardSpeed + lateral;

        _inputVelocity *= Mathf.Exp(-Drag * dt);

        float speedLimit = forwardSpeed >= 0f ? MaxSpeed : MaxReverseSpeed;
        if (_inputVelocity.Length() > speedLimit)
            _inputVelocity = _inputVelocity.Normalized() * speedLimit;

        _recoil *= Mathf.Exp(-RecoilDecay * dt);
        if (_recoil.Length() > RecoilCap)
            _recoil = _recoil.Normalized() * RecoilCap;

        Body.Velocity = _inputVelocity + _recoil;
    }

    public void Recoil(float impulse)
    {
        _recoil -= AimDirection * (impulse * RecoilScale);
        if (_recoil.Length() > RecoilCap)
            _recoil = _recoil.Normalized() * RecoilCap;
    }

    public bool IsInvulnerable(double now) => now < InvulnerableUntil;

    public void Respawn(Vector2 position)
    {
        Body.Position = position;
        Body.Hp = Body.MaxHp;
        Body.Alive = true;
        Body.ExternalVelocity = Vector2.Zero;
        _inputVelocity = Vector2.Zero;
        _recoil = Vector2.Zero;
        Deaths++;
    }
}
