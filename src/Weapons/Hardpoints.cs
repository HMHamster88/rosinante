using Godot;

namespace Rosinante.Weapons;

/// <summary>
/// Fixed ship hardpoints. The five slots are ordered fore-port, fore-starboard,
/// aft-port, aft-starboard and spinal. Fore/aft arcs are 160° fans aimed to the
/// sides; the spinal mount tracks all around.
/// </summary>
public static class Hardpoints
{
    public const int Count = 5;
    public const float HalfAngleDegrees = 80f;
    public const float FullCircleDegrees = 180f;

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

    /// <summary>Arc center in ship-local degrees (0 = nose, -90 = port).</summary>
    public static readonly float[] ArcCenterDegrees = { -70f, 70f, -110f, 110f, 0f };

    /// <summary>Half-angle in degrees; the spinal mount is a full circle.</summary>
    public static readonly float[] HalfAngle =
    {
        HalfAngleDegrees, HalfAngleDegrees, HalfAngleDegrees, HalfAngleDegrees,
        FullCircleDegrees,
    };

    public static readonly Color[] Accents =
    {
        new("62fff0"), new("ffb86b"), new("9dff8a"), new("c79bff"), new("ff7ab6"),
    };

    public static Vector2 ArcCenterLocal(int index) =>
        Vector2.FromAngle(Mathf.DegToRad(ArcCenterDegrees[Clamp(index)]));

    public static float HalfAngleRadians(int index) =>
        Mathf.DegToRad(HalfAngle[Clamp(index)]);

    public static int Clamp(int index) => Mathf.Clamp(index, 0, Count - 1);
}
