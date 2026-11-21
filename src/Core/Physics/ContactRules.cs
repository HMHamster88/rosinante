using Godot;

namespace Rosinante.Core.Physics;

/// <summary>
/// Damage rules for solid contacts (PLAN §7.4). Kept separate from the
/// collision solver so they can be tested without a scene.
/// </summary>
public static class ContactRules
{
    /// <summary>Below this closing speed, contact is a nudge, not a hit.</summary>
    public const float ImpactThreshold = 60f;

    public const float AsteroidMinDamageSpeed = 90f;
    public const float AsteroidVsEnemyDamage = 20f;
    public const float AsteroidSelfDamage = 5f;
    public const float ShipEnemyDamage = 8f;

    public static float ShipDamageFromAsteroid(float closingSpeed)
        => 10f + 0.05f * Mathf.Max(0f, closingSpeed - ImpactThreshold);

    public static float ShipContactDamage(ArcadeBody other, float closingSpeed)
    {
        return other.Layer == CollisionLayer.Asteroid
            ? ShipDamageFromAsteroid(closingSpeed)
            : ShipEnemyDamage;
    }
}
