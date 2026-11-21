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
    public float Acceleration = 2200f;
    public float Drag = 6f;
    public float TurnRate = 10f;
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

    public void Update(double delta, Vector2 moveInput, Vector2 aimDirection)
    {
        float dt = (float)delta;

        // Weapons aim independently of the hull: the ship is a gun platform,
        // not a turret. Only the guns track the target/cursor.
        if (aimDirection.LengthSquared() > 1e-6f)
            AimDirection = aimDirection.Normalized();

        _inputVelocity += moveInput * Acceleration * dt;
        _inputVelocity *= Mathf.Exp(-Drag * dt);
        if (_inputVelocity.Length() > MaxSpeed)
            _inputVelocity = _inputVelocity.Normalized() * MaxSpeed;

        _recoil *= Mathf.Exp(-RecoilDecay * dt);
        if (_recoil.Length() > RecoilCap)
            _recoil = _recoil.Normalized() * RecoilCap;

        Body.Velocity = _inputVelocity + _recoil;

        // Hull heading is player-driven: face the steering direction, keep
        // drifting heading when the stick is released, hold still otherwise.
        float desiredHeading = Body.Heading;
        if (moveInput.LengthSquared() > 1e-4f)
            desiredHeading = moveInput.Angle();
        else if (_inputVelocity.LengthSquared() > 900f)
            desiredHeading = _inputVelocity.Angle();

        Body.Heading = Mathf.RotateToward(Body.Heading, desiredHeading, TurnRate * dt);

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
