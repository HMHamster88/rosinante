using Godot;

namespace Rosinante.Fx;

/// <summary>
/// Enemy-local artwork in gameplay units, derived from the approved roster mock
/// (design/enemy-roster-mockup.svg). Nose points +X; the battle view rotates each
/// hull toward its facing before drawing these points, so all of them stay local.
/// </summary>
public static class EnemyArt
{
    public static readonly Color DroneFill = new("2b0d19");
    public static readonly Color DroneRim = new("ff6b9d");
    public static readonly Color DroneDetail = new("b73f6b");
    public static readonly Color DroneCore = new("ffd9e8");

    public static readonly Color SpitterFill = new("2b1c0b");
    public static readonly Color SpitterRim = new("ffb86b");
    public static readonly Color SpitterDetail = new("ffd7a3");
    public static readonly Color SpitterCore = new("fff2d8");

    public static readonly Color RammerFill = new("2b0f11");
    public static readonly Color RammerRim = new("ff5252");
    public static readonly Color RammerDetail = new("b33a3a");
    public static readonly Color RammerHot = new("ff9f5a");
    public static readonly Color RammerCore = new("ffd0c4");

    public static readonly Color EliteFill = new("1d1030");
    public static readonly Color EliteRim = new("c084fc");
    public static readonly Color EliteDetail = new("7c4fb0");
    public static readonly Color EliteCore = new("e9d5ff");
    public static readonly Color ElitePlate = new("251340");

    // ---- Drone: wasp dart ------------------------------------------------
    public static readonly Vector2[] DroneHull =
    {
        new(12f, 0f), new(4f, -4.4f), new(-4f, -8.6f), new(-1.6f, -2.6f),
        new(-9f, 0f), new(-1.6f, 2.6f), new(-4f, 8.6f), new(4f, 4.4f),
    };

    public static readonly Vector2[] DroneSpine = { new(-6f, 0f), new(9.4f, 0f) };

    public static readonly Vector2[] DroneCanopy =
    {
        new(4f, -4.4f), new(1.2f, 0f), new(4f, 4.4f),
    };

    public static readonly Vector2[] DroneThruster =
    {
        new(-11.2f, -2.6f), new(-8.8f, -2.6f), new(-8.8f, 2.6f), new(-11.2f, 2.6f),
    };

    // ---- Spitter: trident pod -------------------------------------------
    public static readonly Vector2[] SpitterHull =
    {
        new(13f, 0f), new(6f, -9.2f), new(-6.6f, -9.2f),
        new(-12f, 0f), new(-6.6f, 9.2f), new(6f, 9.2f),
    };

    public static readonly Vector2[] SpitterBarrel =
    {
        new(9f, -2.1f), new(18.4f, -1.4f), new(18.4f, 1.4f), new(9f, 2.1f),
    };

    public static readonly Vector2[] SpitterBarrelPort;
    public static readonly Vector2[] SpitterBarrelStarboard;

    // ---- Rammer: ram-prow wedge -----------------------------------------
    public static readonly Vector2[] RammerHull =
    {
        new(18f, 0f), new(7f, -6f), new(0f, -10.5f), new(-2f, -4.6f),
        new(-11f, -7.2f), new(-8f, -2.4f), new(-10f, 0f), new(-8f, 2.4f),
        new(-11f, 7.2f), new(-2f, 4.6f), new(0f, 10.5f), new(7f, 6f),
    };

    public static readonly Vector2[] RammerSpine = { new(16f, 0f), new(-6f, 0f) };

    public static readonly Vector2[] RammerPlate =
    {
        new(8f, -3.8f), new(2.6f, -2.2f), new(2.6f, 2.2f), new(8f, 3.8f),
    };

    public static readonly Vector2[] RammerNozzles =
    {
        new(-9f, -2.6f), new(-13f, -3.4f), new(-9f, 2.6f), new(-13f, 3.4f),
    };

    // ---- Elite: dreadnought ---------------------------------------------
    public static readonly Vector2[] EliteHull =
    {
        new(26f, 0f), new(21f, -6f), new(19f, -11f), new(8f, -12f),
        new(-4f, -12f), new(-14f, -9f), new(-20f, 0f), new(-14f, 9f),
        new(-4f, 12f), new(8f, 12f), new(19f, 11f), new(21f, 6f),
    };

    public static readonly Vector2[] EliteBarrel =
    {
        new(12f, -1.8f), new(29f, -1.3f), new(29f, 1.3f), new(12f, 1.8f),
    };

    public static readonly Vector2[] EliteBarrelPort;
    public static readonly Vector2[] EliteBarrelStarboard;

    public static readonly Vector2[] EliteCoreHex =
    {
        new(6f, 0f), new(3f, 5.2f), new(-3f, 5.2f),
        new(-6f, 0f), new(-3f, -5.2f), new(3f, -5.2f),
    };

    public static readonly Vector2 ElitePodPort = new(-7f, -10f);
    public static readonly Vector2 ElitePodStarboard = new(-7f, 10f);

    public static readonly Vector2[] EliteSpine = { new(-6f, -10.4f), new(-6f, 10.4f) };

    public static readonly Vector2[] EliteBracePort = { new(18f, -6.4f), new(10f, -9.6f) };
    public static readonly Vector2[] EliteBraceStarboard = { new(18f, 6.4f), new(10f, 9.6f) };

    static EnemyArt()
    {
        SpitterBarrelPort = Rotate(SpitterBarrel, Mathf.Tau / 3f);
        SpitterBarrelStarboard = Rotate(SpitterBarrel, -Mathf.Tau / 3f);
        EliteBarrelPort = Rotate(EliteBarrel, -Mathf.DegToRad(9f));
        EliteBarrelStarboard = Rotate(EliteBarrel, Mathf.DegToRad(9f));
    }

    private static Vector2[] Rotate(Vector2[] source, float radians)
    {
        var rotated = new Vector2[source.Length];
        for (int i = 0; i < source.Length; i++)
            rotated[i] = source[i].Rotated(radians);
        return rotated;
    }
}
