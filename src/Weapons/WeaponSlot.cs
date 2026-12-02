namespace Rosinante.Weapons;

/// <summary>
/// A hardpoint in the current run: a weapon runtime plus up to two instrument
/// bindings. The weapon fires from one binding at a time; the run switches to the
/// alternate when the active one has no notes in the lookahead window.
/// </summary>
public sealed class WeaponSlot
{
    public required WeaponRuntime Weapon;

    /// <summary>Primary binding.</summary>
    public int Instrument;
    public string InstrumentName = "";

    /// <summary>Alternate binding; 0 when the slot has only one instrument.</summary>
    public int Instrument2;
    public string Instrument2Name = "";

    /// <summary>Explicit alternate selection. 0 means "use the primary".</summary>
    public int ActiveInstrument;

    public int Active => ActiveInstrument > 0 ? ActiveInstrument : Instrument;

    public bool HasAlternate => Instrument2 > 0 && Instrument2 != Instrument;

    public bool Uses(int instrument) =>
        instrument > 0 && (instrument == Instrument || instrument == Instrument2);
}
