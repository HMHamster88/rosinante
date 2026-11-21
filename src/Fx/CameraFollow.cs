using Godot;

namespace Rosinante.Fx;

/// <summary>
/// Camera follow maths (PLAN §11): a short velocity lookahead, exponential
/// easing, and a snap when the ship teleports (respawn/restart) so the camera
/// does not pan across the arena.
/// </summary>
public static class CameraFollow
{
    public const float LookaheadSeconds = 0.12f;
    public const float MaxLookahead = 70f;
    public const float Stiffness = 8f;
    public const float SnapDistance = 1200f;

    public static Vector2 Target(Vector2 shipPosition, Vector2 shipVelocity)
    {
        Vector2 lookahead = shipVelocity * LookaheadSeconds;
        if (lookahead.Length() > MaxLookahead)
            lookahead = lookahead.Normalized() * MaxLookahead;

        return shipPosition + lookahead;
    }

    public static Vector2 Step(Vector2 current, Vector2 target, float dt)
    {
        if (current.DistanceSquaredTo(target) > SnapDistance * SnapDistance)
            return target;

        return current.Lerp(target, 1f - Mathf.Exp(-Stiffness * dt));
    }
}
