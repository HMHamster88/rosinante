using Godot;

namespace Rosinante.Weapons;

/// <summary>
/// Fixed ship hardpoints. The five slots are ordered fore-port, fore-starboard,
/// aft-port, aft-starboard and spinal. Every mount has a full field of fire.
/// </summary>
public static class Hardpoints
{
    public const int Count = 5;

    /// <summary>Mount position in ship-local coordinates (nose is +X).</summary>
    public static readonly Vector2[] Local =
    {
        new(12f, -6.5f),
        new(12f, 6.5f),
        new(-13f, -6.5f),
        new(-13f, 6.5f),
        new(2f, 0f),
    };

    /// <summary>Muzzle position in ship-local coordinates, outside the armor.</summary>
    public static readonly Vector2[] Muzzle =
    {
        new(12.5f, -7.5f),
        new(12.5f, 7.5f),
        new(-13.5f, -7.5f),
        new(-13.5f, 7.5f),
        new(2f, 0f),
    };

    public static readonly Color[] Accents =
    {
        new("62fff0"), new("ffb86b"), new("9dff8a"), new("c79bff"), new("ff7ab6"),
    };

    public static int Clamp(int index) => Mathf.Clamp(index, 0, Count - 1);
}
