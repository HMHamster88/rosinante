using Godot;

namespace Rosinante.Enemies;

public enum RammerState
{
    Approach,
    Telegraph,
    Dash,
    Recover,
}

/// <summary>
/// Closes in, freezes for a readable 0.6 s telegraph, then dashes along a locked
/// heading. The telegraph is the counterplay: strafe out of the line.
/// </summary>
public sealed class RammerEnemy : EnemyUnit
{
    private const float DashSpeed = 520f;
    private const float TelegraphTime = 0.6f;
    private const float DashTime = 0.35f;
    private const float RecoverTime = 0.7f;

    private Vector2 _dashDirection = Vector2.Right;
    private float _timer;

    public RammerState State { get; private set; } = RammerState.Approach;
    public float TelegraphProgress => State == RammerState.Telegraph
        ? 1f - Mathf.Clamp(_timer / TelegraphTime, 0f, 1f)
        : 0f;

    /// <summary>The heading locked in at the end of the telegraph.</summary>
    public Vector2 DashDirection => _dashDirection;

    public override EnemyKind Kind => EnemyKind.Rammer;
    public override float ContactDamage => 18f;
    public override int Xp => 3;

    public RammerEnemy(Core.Physics.CollisionWorld world, Vector2 position)
        : base(world, position, radius: 16f, hp: 55f, mass: 1.4f, speed: 190f)
    {
    }

    public override void Update(double delta, in EnemyContext ctx)
    {
        float dt = (float)delta;
        Vector2 toShip = ToShip(ctx);

        switch (State)
        {
            case RammerState.Approach:
                Body.Velocity = toShip.LengthSquared() > 1f ? toShip.Normalized() * Speed : Vector2.Zero;
                if (toShip.Length() < 340f)
                {
                    State = RammerState.Telegraph;
                    _timer = TelegraphTime;
                    _dashDirection = toShip.LengthSquared() > 1f ? toShip.Normalized() : Vector2.Right;
                    Body.Velocity = Vector2.Zero;
                }
                break;

            case RammerState.Telegraph:
                Body.Velocity *= Mathf.Exp(-12f * dt);
                _timer -= dt;
                if (_timer <= 0f)
                {
                    State = RammerState.Dash;
                    _timer = DashTime;
                }
                break;

            case RammerState.Dash:
                Body.Velocity = _dashDirection * DashSpeed;
                _timer -= dt;
                if (_timer <= 0f)
                {
                    State = RammerState.Recover;
                    _timer = RecoverTime;
                }
                break;

            case RammerState.Recover:
                Body.Velocity = -_dashDirection * 30f;
                _timer -= dt;
                if (_timer <= 0f) State = RammerState.Approach;
                break;
        }
    }
}
