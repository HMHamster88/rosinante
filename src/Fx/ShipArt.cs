using Godot;

namespace Rosinante.Fx;

/// <summary>
/// Ship-local artwork for the Rosinante. Coordinates are in gameplay units,
/// derived from the approved hardpoint mock (nose +X, port -Y). BattleView draws
/// these through a single DrawSetTransform so the ship stays crisp while rotating.
/// </summary>
public static class ShipArt
{
    public static readonly Color HullFill = new("0c1826");
    public static readonly Color HullEdge = new("7fe7ff");
    public static readonly Color HullTrim = new("2aa8c4");
    public static readonly Color DeckLight = new("c3cad1");
    public static readonly Color DeckDark = new("74838f");
    public static readonly Color Red = new("a81f2a");
    public static readonly Color RedBright = new("ff5a64");
    public static readonly Color EngineMetal = new("9aa6b1");
    public static readonly Color EngineDark = new("4a5662");
    public static readonly Color PodFill = new("1a2837");
    public static readonly Color PodEdge = new("455c72");
    public static readonly Color Panel = new("223446");

    public static readonly Vector2[] Hull =
    {
        new(22.9f, -1.3f), new(20.7f, -2.0f), new(17.3f, -3.1f), new(15.6f, -4.0f),
        new(11.3f, -4.7f), new(4.7f, -4.9f), new(-2.0f, -4.9f), new(-9.1f, -4.4f),
        new(-14.0f, -3.7f), new(-16.7f, -2.9f), new(-17.1f, -1.9f),
        new(-17.1f, 1.9f), new(-16.7f, 2.9f), new(-14.0f, 3.7f), new(-9.1f, 4.4f),
        new(-2.0f, 4.9f), new(4.7f, 4.9f), new(11.3f, 4.7f), new(15.6f, 4.0f),
        new(17.3f, 3.1f), new(20.7f, 2.0f), new(22.9f, 1.3f),
    };

    public static readonly Vector2[] PodForePort =
    {
        new(6.7f, -7.8f), new(8.0f, -9.1f), new(12.2f, -9.1f), new(12.9f, -7.8f),
        new(12.9f, -4.9f), new(12.2f, -4.4f), new(8.0f, -4.4f), new(6.7f, -4.9f),
    };

    public static readonly Vector2[] PodForeStarboard = MirrorY(PodForePort);

    public static readonly Vector2[] PodAftPort =
    {
        new(-18.4f, -7.8f), new(-17.1f, -9.1f), new(-13.0f, -9.1f), new(-12.2f, -7.8f),
        new(-12.2f, -4.9f), new(-13.0f, -4.4f), new(-17.1f, -4.4f), new(-18.4f, -4.9f),
    };

    public static readonly Vector2[] PodAftStarboard = MirrorY(PodAftPort);

    public static readonly Vector2[] DeckUpper =
    {
        new(-9.8f, -3.8f), new(11.1f, -3.8f), new(12.0f, -3.1f), new(12.0f, -1.0f),
        new(11.1f, -0.4f), new(-9.8f, -0.4f), new(-10.8f, -1.0f), new(-10.8f, -3.1f),
    };

    public static readonly Vector2[] DeckLower =
    {
        new(-9.8f, 0.4f), new(11.1f, 0.4f), new(12.0f, 1.0f), new(12.0f, 3.1f),
        new(11.1f, 3.8f), new(-9.8f, 3.8f), new(-10.8f, 3.1f), new(-10.8f, 1.0f),
    };

    public static readonly Vector2[] NoseRed =
    {
        new(22.9f, -1.3f), new(20.2f, -1.8f), new(17.3f, -0.9f), new(14.7f, 0f),
        new(17.3f, 0.9f), new(20.2f, 1.8f), new(22.9f, 1.3f),
    };

    public static readonly Vector2[] EngineBlock =
    {
        new(-15.3f, -7.1f), new(-14.4f, -8.0f), new(-22.9f, -8.0f), new(-24.2f, -7.1f),
        new(-24.2f, 7.1f), new(-22.9f, 8.0f), new(-14.4f, 8.0f), new(-15.3f, 7.1f),
    };

    public static readonly Vector2[] NozzleBell =
    {
        new(-22.9f, -2.7f), new(-29.6f, -5.1f), new(-29.6f, 5.1f), new(-22.9f, 2.7f),
    };

    public static readonly Vector2[] CenterTurret =
    {
        new(0.6f, 0f), new(1.4f, -1.6f), new(3.3f, -1.6f), new(4.1f, 0f),
        new(3.3f, 1.6f), new(1.4f, 1.6f),
    };

    public static readonly Vector2[] RailTop =
    {
        new(-9.0f, -4.7f), new(10.6f, -4.7f), new(10.6f, -3.9f), new(-9.0f, -3.9f),
    };

    public static readonly Vector2[] RailBottom =
    {
        new(-9.0f, 3.9f), new(10.6f, 3.9f), new(10.6f, 4.7f), new(-9.0f, 4.7f),
    };

    private static Vector2[] MirrorY(Vector2[] source)
    {
        var result = new Vector2[source.Length];
        for (int i = 0; i < source.Length; i++)
            result[i] = new Vector2(source[i].X, -source[i].Y);
        return result;
    }
}
