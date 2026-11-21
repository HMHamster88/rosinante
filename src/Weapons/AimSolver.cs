using System.Collections.Generic;
using Godot;
using Rosinante.Enemies;

namespace Rosinante.Weapons;

/// <summary>
/// Single place that decides what the guns point at (PLAN §4.5). M1 only needs
/// "nearest alive target in range"; M2 adds cones, prediction and stickiness.
/// </summary>
public static class AimSolver
{
    public static DummyTarget? Nearest(Vector2 from, IReadOnlyList<DummyTarget> targets, float maxRange)
    {
        DummyTarget? best = null;
        float bestDistanceSquared = maxRange * maxRange;

        foreach (var target in targets)
        {
            if (!target.Alive) continue;

            float distanceSquared = from.DistanceSquaredTo(target.Position);
            if (distanceSquared > bestDistanceSquared) continue;

            bestDistanceSquared = distanceSquared;
            best = target;
        }

        return best;
    }
}
