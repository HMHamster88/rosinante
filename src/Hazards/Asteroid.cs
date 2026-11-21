using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Hazards;

/// <summary>
/// Asteroids-style rock (PLAN §8): three sizes, splits into two smaller ones,
/// drifts, bounces off the arena and damages anything it hits.
/// </summary>
public sealed class Asteroid
{
    public ArcadeBody Body { get; }

    /// <summary>2 = large, 1 = medium, 0 = small.</summary>
    public int Size { get; }

    public float Spin;
    public float SpinSpeed;
    public float Flash;
    public readonly float[] Shape;

    public Asteroid(CollisionWorld world, Vector2 position, Vector2 velocity, int size, System.Random random)
    {
        Size = size;

        Body = world.Add(new ArcadeBody
        {
            Position = position,
            Velocity = velocity,
            Radius = RadiusFor(size),
            Mass = MassFor(size),
            Hp = HpFor(size),
            MaxHp = HpFor(size),
            Restitution = 0.35f,
            ExternalDecay = 1.5f,
            Layer = CollisionLayer.Asteroid,
            Owner = this,
        });

        SpinSpeed = ((float)random.NextDouble() - 0.5f) * 2.2f;
        Shape = new float[9];
        for (int i = 0; i < Shape.Length; i++)
            Shape[i] = 0.78f + (float)random.NextDouble() * 0.34f;
    }

    public static float RadiusFor(int size) => size switch { 2 => 48f, 1 => 26f, _ => 14f };

    public static float HpFor(int size) => size switch { 2 => 90f, 1 => 45f, _ => 18f };

    public static float MassFor(int size) => size switch { 2 => 3f, 1 => 1.2f, _ => 0.4f };

    public void Decay(double delta)
    {
        Spin += SpinSpeed * (float)delta;
        Flash = Mathf.Max(0f, Flash - (float)delta * 4f);
    }
}
