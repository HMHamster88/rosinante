using Godot;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Auto-aim for a single fixed mount. Each hardpoint picks the nearest enemy in
/// its own fan, then falls back to asteroids, so the weapon never has to spray
/// along an arc edge when the target sits behind the mount.
/// </summary>
public static class HardpointAim
{
    /// <summary>
    /// Aim for one mount: the nearest in-fan target when there is one, otherwise
    /// the centre of the fan. Returning the centre keeps a blocked mount stable
    /// while the hull rotates instead of flipping to the opposite arc edge.
    /// </summary>
    public static Vector2 Resolve(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle)
    {
        ArcadeBody? target = FindTarget(world, muzzle, range, arcCenter, arcHalfAngle);
        return target is null ? arcCenter : (target.Position - muzzle).Normalized();
    }

    public static ArcadeBody? FindTarget(CollisionWorld world, Vector2 muzzle, float range,
        Vector2 arcCenter, float arcHalfAngle)
    {
        bool InArc(ArcadeBody body)
        {
            if (arcHalfAngle >= Mathf.Pi) return true;

            Vector2 direction = body.Position - muzzle;
            if (direction.LengthSquared() < 1e-6f) return false;
            return Mathf.Abs(arcCenter.AngleTo(direction.Normalized())) <= arcHalfAngle;
        }

        return world.FindNearest(muzzle, range, CollisionLayer.Enemy, InArc)
            ?? world.FindNearest(muzzle, range, CollisionLayer.Asteroid, InArc);
    }
}
