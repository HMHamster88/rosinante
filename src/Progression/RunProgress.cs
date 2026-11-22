using System;

namespace Rosinante.Progression;

/// <summary>
/// Run-local progression: level, XP, magnet radius and unlocked hardpoints.
/// Curve from PLAN §10: xpToNext = 8 + 4*level + 0.6*level².
/// </summary>
public sealed class RunProgress
{
    public int Level { get; private set; } = 1;
    public int Xp { get; private set; }
    public int XpToNext { get; private set; } = NextCost(1);

    public float MagnetRadius { get; set; } = 150f;

    /// <summary>Hardpoints available this run (2 at start, then 3/4/5 at levels 5/8/12).</summary>
    public int SlotsUnlocked { get; private set; } = 2;

    public static int NextCost(int level) => (int)Math.Round(8.0 + 4.0 * level + 0.6 * level * level);

    /// <summary>Returns how many levels were gained.</summary>
    public int AddXp(int amount)
    {
        if (amount <= 0) return 0;

        Xp += amount;
        int levels = 0;

        while (Xp >= XpToNext)
        {
            Xp -= XpToNext;
            Level++;
            levels++;
            XpToNext = NextCost(Level);
        }

        return levels;
    }

    public bool TryUnlockSlot()
    {
        if (SlotsUnlocked >= 5) return false;

        SlotsUnlocked++;
        return true;
    }

    /// <summary>Keeps the hardpoint count in sync with the starting loadout.</summary>
    public void SyncSlots(int count) => SlotsUnlocked = Math.Clamp(count, 2, 5);

    /// <summary>Headless test hook: jump to a level so unlock paths can be exercised.</summary>
    public void DebugSetLevel(int level)
    {
        Level = Math.Max(1, level);
        Xp = 0;
        XpToNext = NextCost(Level);
    }
}
