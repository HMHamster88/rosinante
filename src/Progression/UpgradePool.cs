using System.Collections.Generic;
using Godot;
using Rosinante.Core;
using Rosinante.Weapons;

namespace Rosinante.Progression;

public sealed class UpgradeOption
{
    public required string Id;
    public required string Title;
    public required string Description;
    public required System.Action Apply;
}

/// <summary>
/// Level-up card source (PLAN §10): weapon tiers for owned slots plus ship
/// upgrades, drawn without duplicates. Slot unlocks are built by the run itself
/// because they need the instrument bindings.
/// </summary>
public sealed class UpgradePool
{
    public const int MaxTier = 5;

    public List<UpgradeOption> Draw(int count, IReadOnlyList<WeaponSlot> slots,
        RunProgress progress, Rosinante.Player.ShipController ship, System.Random random)
    {
        var pool = Build(slots, progress, ship);

        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        if (pool.Count > count) pool.RemoveRange(count, pool.Count - count);
        return pool;
    }

    public static string WeaponName(WeaponKind kind) => kind switch
    {
        WeaponKind.MachineGun => Loc.T("weapon.mg"),
        WeaponKind.Laser => Loc.T("weapon.laser"),
        WeaponKind.Torpedo => Loc.T("weapon.torpedo"),
        WeaponKind.Cannon => Loc.T("weapon.cannon"),
        _ => kind.ToString(),
    };

    private static List<UpgradeOption> Build(IReadOnlyList<WeaponSlot> slots,
        RunProgress progress, Rosinante.Player.ShipController ship)
    {
        var options = new List<UpgradeOption>();

        foreach (var slot in slots)
        {
            if (slot.Weapon.Tier >= MaxTier) continue;
            options.Add(WeaponUpgrade(slot));
        }

        options.Add(new UpgradeOption
        {
            Id = "hull",
            Title = Loc.T("upgrade.hull.title"),
            Description = Loc.T("upgrade.hull.desc"),
            Apply = () =>
            {
                ship.Body.MaxHp += 25f;
                ship.Body.Hp = Mathf.Min(ship.Body.MaxHp, ship.Body.Hp + 25f);
            },
        });

        options.Add(new UpgradeOption
        {
            Id = "thrusters",
            Title = Loc.T("upgrade.thrusters.title"),
            Description = Loc.T("upgrade.thrusters.desc"),
            Apply = () =>
            {
                ship.MaxSpeed *= 1.08f;
                ship.Acceleration *= 1.08f;
            },
        });

        options.Add(new UpgradeOption
        {
            Id = "magnet",
            Title = Loc.T("upgrade.magnet.title"),
            Description = Loc.T("upgrade.magnet.desc"),
            Apply = () => progress.MagnetRadius += 35f,
        });

        options.Add(new UpgradeOption
        {
            Id = "plate",
            Title = Loc.T("upgrade.plating.title"),
            Description = Loc.T("upgrade.plating.desc"),
            Apply = () => ship.HitInvulnerability += 0.2f,
        });

        if (ship.RecoilScale > 0.45f)
        {
            options.Add(new UpgradeOption
            {
                Id = "recoil",
                Title = Loc.T("upgrade.recoil.title"),
                Description = Loc.T("upgrade.recoil.desc"),
                Apply = () => ship.RecoilScale = Mathf.Max(0.4f, ship.RecoilScale * 0.85f),
            });
        }

        return options;
    }

    private static UpgradeOption WeaponUpgrade(WeaponSlot slot)
    {
        var def = slot.Weapon.Def;
        int nextTier = slot.Weapon.Tier + 1;
        string name = WeaponName(def.Kind);

        (string description, System.Action mutate) = def.Kind switch
        {
            WeaponKind.MachineGun => (Loc.T("upgrade.mg.desc"), (System.Action)(() =>
            {
                def.Damage *= 1.2f;
                def.MinInterval = System.Math.Max(0.035, def.MinInterval * 0.94);
            })),
            WeaponKind.Laser => (Loc.T("upgrade.laser.desc"), (System.Action)(() =>
            {
                def.DamagePerSecond *= 1.2f;
                def.BeamWidth += 1f;
            })),
            WeaponKind.Torpedo => (Loc.T("upgrade.torpedo.desc"), (System.Action)(() =>
            {
                def.Damage *= 1.2f;
                def.AoeDamage *= 1.15f;
                def.AoeRadius += 6f;
            })),
            WeaponKind.Cannon => (Loc.T("upgrade.cannon.desc"), (System.Action)(() =>
            {
                def.Damage *= 1.2f;
                def.AoeDamage *= 1.15f;
                def.AoeRadius += 4f;
            })),
            _ => ("upgrade", (System.Action)(() => { })),
        };

        return new UpgradeOption
        {
            Id = $"{def.Id}_tier_{nextTier}",
            Title = Loc.T("upgrade.mg.tier", name, nextTier),
            Description = description,
            Apply = () =>
            {
                mutate();
                slot.Weapon.Tier = System.Math.Min(MaxTier, slot.Weapon.Tier + 1);
            },
        };
    }
}
