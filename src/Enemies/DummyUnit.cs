using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Enemies;

/// <summary>
/// M2 target: a solid, knockback-able enemy body orbiting the arena and
/// respawning after a short delay. M3 replaces it with the real enemy roster.
/// </summary>
public sealed class DummyUnit
{
    public ArcadeBody Body { get; }
    public int Kills { get; private set; }
    public int Hits { get; private set; }
    public float Flash { get; private set; }
    public float RespawnIn { get; private set; }

    private readonly System.Random _random;
    private float _anchorAngle;
    private float _orbitRadius;
    private float _orbitSpeed;

    public DummyUnit(CollisionWorld world, int seed, float angle, float radius, float speed)
    {
        _random = new System.Random(seed);
        _anchorAngle = angle;
        _orbitRadius = radius;
        _orbitSpeed = speed;

        Body = world.Add(new ArcadeBody
        {
            Position = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
            Radius = 16f,
            Mass = 0.8f,
            Restitution = 0.15f,
            ExternalDecay = 3f,
            Layer = CollisionLayer.Enemy,
            Hp = 40f,
            MaxHp = 40f,
            Owner = this,
        });
    }

    public void RegisterHit()
    {
        Hits++;
        Flash = 1f;
    }

    public void Update(double delta)
    {
        float dt = (float)delta;
        Flash = Mathf.Max(0f, Flash - dt * 6f);

        if (!Body.Alive)
        {
            if (RespawnIn <= 0f)
            {
                Kills++;
                RespawnIn = 1.2f;
            }

            RespawnIn -= dt;
            if (RespawnIn <= 0f) Respawn();
            return;
        }

        _anchorAngle += _orbitSpeed * dt;
        Vector2 anchor = new Vector2(Mathf.Cos(_anchorAngle), Mathf.Sin(_anchorAngle)) * _orbitRadius;

        // Spring toward a rotating anchor: knockback pushes them off, they drift
        // back instead of being pinned by a scripted position.
        Vector2 desired = (anchor - Body.Position) * 2.2f;
        desired += anchor.Orthogonal().Normalized() * 30f;
        if (desired.Length() > 220f) desired = desired.Normalized() * 220f;
        Body.Velocity = desired;
    }

    private void Respawn()
    {
        _orbitRadius = 160f + (float)_random.NextDouble() * 220f;
        _orbitSpeed = 0.25f + (float)_random.NextDouble() * 0.45f;
        _anchorAngle = (float)_random.NextDouble() * Mathf.Tau;

        Body.Position = new Vector2(Mathf.Cos(_anchorAngle), Mathf.Sin(_anchorAngle)) * _orbitRadius;
        Body.Velocity = Vector2.Zero;
        Body.ExternalVelocity = Vector2.Zero;
        Body.Hp = Body.MaxHp;
        Body.Alive = true;
        RespawnIn = 0f;
    }
}
