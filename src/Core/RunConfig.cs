using System.Collections.Generic;
using Rosinante.Weapons;

namespace Rosinante.Core;

public sealed class LoadoutSlotConfig
{
    public WeaponKind Weapon;
    public int InstrumentIndex;
    public string InstrumentName = "";
}

/// <summary>
/// Hand-off between the loadout screen and the run. Static because the run is a
/// separate scene instance; no autoload node needed for a single local hand-off.
/// </summary>
public static class RunConfig
{
    public const string DefaultTrack = "res://assets/music/rosinante_test.mod";

    private static readonly List<LoadoutSlotConfig> Slots = new();

    public static string TrackPath { get; private set; } = DefaultTrack;
    public static IReadOnlyList<LoadoutSlotConfig> Loadout => Slots;
    public static bool HasCustomLoadout { get; private set; }

    public static void SetLoadout(string trackPath, IEnumerable<LoadoutSlotConfig> slots)
    {
        TrackPath = string.IsNullOrEmpty(trackPath) ? DefaultTrack : trackPath;
        Slots.Clear();
        Slots.AddRange(slots);
        HasCustomLoadout = Slots.Count > 0;
    }

    public static void ClearLoadout()
    {
        Slots.Clear();
        TrackPath = DefaultTrack;
        HasCustomLoadout = false;
    }
}
