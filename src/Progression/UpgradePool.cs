using System.Collections.Generic;
using Godot;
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
        WeaponKind.MachineGun => "Machine gun",
        WeaponKind.Laser => "Laser",
        WeaponKind.Torpedo => "Torpedo",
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
            Title = "Reinforced hull",
            Description = "+25 max hull, repairs 25",
            Apply = () =>
            {
                ship.Body.MaxHp += 25f;
                ship.Body.Hp = Mathf.Min(ship.Body.MaxHp, ship.Body.Hp + 25f);
            },
        });

        options.Add(new UpgradeOption
        {
            Id = "thrusters",
            Title = "Tuned thrusters",
            Description = "+8% top speed and acceleration",
            Apply = () =>
            {
                ship.MaxSpeed *= 1.08f;
                ship.Acceleration *= 1.08f;
            },
        });

        options.Add(new UpgradeOption
        {
            Id = "magnet",
            Title = "Tractor field",
            Description = "+35 px pickup magnet",
            Apply = () => progress.MagnetRadius += 35f,
        });

        options.Add(new UpgradeOption
        {
            Id = "plate",
            Title = "Ablative plating",
            Description = "+0.2 s invulnerability after hits",
            Apply = () => ship.HitInvulnerability += 0.2f,
        });

        if (ship.RecoilScale > 0.45f)
        {
            options.Add(new UpgradeOption
            {
                Id = "recoil",
                Title = "Recoil dampers",
                Description = "-15% weapon recoil",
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
            WeaponKind.MachineGun => ("+20% damage, faster cooldown", (System.Action)(() =>
            {
                def.Damage *= 1.2f;
                def.MinInterval = System.Math.Max(0.035, def.MinInterval * 0.94);
            })),
            WeaponKind.Laser => ("+20% beam damage, wider beam", (System.Action)(() =>
            {
                def.DamagePerSecond *= 1.2f;
                def.BeamWidth += 1f;
            })),
            WeaponKind.Torpedo => ("+20% damage, bigger blast", (System.Action)(() =>
            {
                def.Damage *= 1.2f;
                def.AoeDamage *= 1.15f;
                def.AoeRadius += 6f;
            })),
            _ => ("upgrade", (System.Action)(() => { })),
        };

        return new UpgradeOption
        {
            Id = $"{def.Id}_tier_{nextTier}",
            Title = $"{name} Mk {nextTier}",
            Description = description,
            Apply = () =>
            {
                mutate();
                slot.Weapon.Tier = System.Math.Min(MaxTier, slot.Weapon.Tier + 1);
            },
        };
    }
}
