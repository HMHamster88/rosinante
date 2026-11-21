namespace Rosinante.Weapons;

/// <summary>A hardpoint in the current run: a weapon runtime plus its instrument binding.</summary>
public sealed class WeaponSlot
{
    public required WeaponRuntime Weapon;
    public int Instrument;
    public string InstrumentName = "";
}
