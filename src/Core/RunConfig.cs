using System.Collections.Generic;
using Rosinante.Weapons;

namespace Rosinante.Core;

public sealed class LoadoutSlotConfig
{
    public WeaponKind Weapon;
    public int InstrumentIndex;
    public string InstrumentName = "";

    /// <summary>Optional alternate instrument used when the primary is silent.</summary>
    public int Instrument2Index;
    public string Instrument2Name = "";
}

/// <summary>
/// Hand-off between the loadout screen and the run. Static because the run is a
/// separate scene instance; no autoload node needed for a single local hand-off.
/// </summary>
public static class RunConfig
{
    public const string DefaultTrack = "res://assets/music/CRONOLOG.S3M";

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

    /// <summary>Use a track without a custom loadout (debug/export smoke runs).</summary>
    public static void UseTrack(string trackPath)
    {
        TrackPath = string.IsNullOrEmpty(trackPath) ? DefaultTrack : trackPath;
        Slots.Clear();
        HasCustomLoadout = false;
    }

    public static void ClearLoadout()
    {
        Slots.Clear();
        TrackPath = DefaultTrack;
        HasCustomLoadout = false;
    }
}
