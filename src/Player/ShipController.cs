using Godot;
using Rosinante.Core.Physics;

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

        // Provisional soft edge; M3 replaces it with the ion-barrier force field.
        float distance = Body.Position.Length();
        if (distance > 2600f)
        {
            Body.Position = Body.Position.Normalized() * 2600f;
            _inputVelocity *= 0.5f;
            Body.ExternalVelocity *= 0.5f;
        }
    }

    public void Recoil(float impulse)
    {
        _recoil -= AimDirection * impulse;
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
