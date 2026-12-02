using Godot;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

public enum WeaponKind
{
    MachineGun,
    Laser,
    Torpedo,
    Cannon,
}

/// <summary>
/// Weapon data (PLAN §5). Plain CLR object for M2 so tests and the playground can
/// build loadouts without touching the scene tree; M4 turns this into a
/// <c>Resource</c> plus <c>.tres</c> files for the loadout screen.
/// </summary>
public sealed class WeaponDef
{
    public required string Id;
    public required WeaponKind Kind;

    // Trigger model (PLAN §4.4)
    public double MinInterval = 0.05;
    public int Bank = 2;

    // Projectile / beam
    public float Damage;
    public int RoundsPerShot = 1;
    public float SpreadDegrees;
    public float Speed = 1400f;
    public float Life = 0.8f;
    public float ProjectileRadius = 3f;
    public int Pierce;
    public int MaxInFlight;
    public float Range = 900f;

    // Laser
    public float DamagePerSecond;
    public float BeamWidth = 6f;
    public float BeamDuration = 0.12f;

    // Torpedo
    public float AoeDamage;
    public float AoeRadius = 70f;
    public float TurnRateDegrees = 200f;

    // Feel
    public float RecoilImpulse;
    public float RecoilCap = 120f;
}

/// <summary>Per-tick firing context handed to weapon runtimes.</summary>
public sealed class WeaponContext
{
    public Vector2 Muzzle;
    public Vector2 Aim;
    public int Hardpoint;
    public double Now;

    public CollisionWorld World = null!;
    public ProjectileSystem Projectiles = null!;

    /// <summary>True while the instrument feeding this weapon is audible.</summary>
    public System.Func<int, bool>? IsInstrumentAudible;

    public System.Action<float>? Recoil;

    /// <summary>Raised for discrete shots (bolts/missiles), with the firing hardpoint.</summary>
    public System.Action<int>? OnShot;
}

public abstract class WeaponRuntime
{
    public WeaponDef Def { get; }
    public int Tier { get; set; } = 1;

    public long Fired { get; protected set; }
    public long Dropped { get; protected set; }
    public int Banked => _charge;

    protected int _charge;

    protected WeaponRuntime(WeaponDef def)
    {
        Def = def;
    }

    /// <summary>Called when a note assigned to this weapon is due.</summary>
    public abstract void Trigger(NoteEvent note, WeaponContext ctx);

    /// <summary>Per-tick upkeep: releases banked shots, sustains beams.</summary>
    public virtual void Tick(double delta, WeaponContext ctx)
    {
    }

    /// <summary>
    /// Seconds until the internal cooldown allows the next shot. Banked notes
    /// fire when this reaches zero; a weapon with no cooldown returns zero.
    /// </summary>
    public virtual double ReadyIn(double now) => 0.0;

    public virtual void Reset()
    {
        _charge = 0;
        Fired = 0;
        Dropped = 0;
    }
}

public static class WeaponLibrary
{
    public static WeaponDef MachineGun() => new()
    {
        Id = "machine_gun",
        Kind = WeaponKind.MachineGun,
        MinInterval = 0.05,
        Bank = 2,
        Damage = 4f,
        RoundsPerShot = 2,
        SpreadDegrees = 2.5f,
        Speed = 1400f,
        Life = 0.8f,
        ProjectileRadius = 3f,
        Range = 900f,
        RecoilImpulse = 22f,
        RecoilCap = 90f,
    };

    public static WeaponDef Laser() => new()
    {
        Id = "laser",
        Kind = WeaponKind.Laser,
        MinInterval = 0.2,
        Bank = 0,
        DamagePerSecond = 45f,
        BeamWidth = 6f,
        BeamDuration = 0.12f,
        Range = 850f,
        RecoilImpulse = 320f, // per second while beaming
        RecoilCap = 40f,
    };

    public static WeaponDef Torpedo() => new()
    {
        Id = "torpedo_launcher",
        Kind = WeaponKind.Torpedo,
        MinInterval = 1.4,
        Bank = 1,
        Damage = 70f,
        AoeDamage = 40f,
        AoeRadius = 70f,
        Speed = 260f,
        TurnRateDegrees = 200f,
        Life = 4f,
        ProjectileRadius = 6f,
        MaxInFlight = 3,
        Range = 1100f,
        RecoilImpulse = 90f,
        RecoilCap = 120f,
    };

    public static WeaponDef Cannon() => new()
    {
        Id = "cannon",
        Kind = WeaponKind.Cannon,
        MinInterval = 0.45,
        Bank = 1,
        Damage = 18f,
        AoeDamage = 9f,
        AoeRadius = 28f,
        Speed = 760f,
        Life = 1.1f,
        ProjectileRadius = 5f,
        Range = 820f,
        RecoilImpulse = 55f,
        RecoilCap = 100f,
    };

    public static WeaponRuntime Create(WeaponKind kind, WeaponDef? def = null) => kind switch
    {
        WeaponKind.MachineGun => new MachineGunWeapon(def ?? MachineGun()),
        WeaponKind.Laser => new LaserWeapon(def ?? Laser()),
        WeaponKind.Torpedo => new TorpedoWeapon(def ?? Torpedo()),
        WeaponKind.Cannon => new CannonWeapon(def ?? Cannon()),
        _ => throw new System.ArgumentOutOfRangeException(nameof(kind)),
    };
}
