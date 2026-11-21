using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Core.Physics;

/// <summary>
/// Arena edge (PLAN §7.4): bodies are nudged inward inside a soft band, and
/// reflected at the hard limit. Enemies that keep pushing outward are held by
/// velocity reflection rather than a teleport wall.
/// </summary>
public static class Arena
{
    public const float SoftRadius = 2600f;
    public const float HardRadius = 2900f;
    public const float InwardAcceleration = 900f;

    public static void Apply(CollisionWorld world, float dt)
    {
        foreach (var body in world.Bodies)
        {
            if (!body.Alive) continue;

            float distance = body.Position.Length();
            if (distance <= SoftRadius || distance <= 1e-4f) continue;

            Vector2 radial = body.Position / distance;
            float band = Mathf.Clamp((distance - SoftRadius) / (HardRadius - SoftRadius), 0f, 1f);

            // Force grows quadratically across the band; ExternalVelocity keeps it
            // composeable with controls and impulses.
            body.ExternalVelocity -= radial * (InwardAcceleration * band * band * dt);

            if (distance <= HardRadius) continue;

            body.Position = radial * HardRadius;

            float outward = body.Velocity.Dot(radial) + body.ExternalVelocity.Dot(radial);
            if (outward <= 0f) continue;

            // 0.3 restitution: bleed most of the outward speed, keep a small bounce.
            body.Velocity -= radial * (outward * 1.3f);
            body.ExternalVelocity -= radial * (outward * 1.3f);
        }
    }
}
