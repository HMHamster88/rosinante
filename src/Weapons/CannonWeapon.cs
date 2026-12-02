using System;
using Godot;
using Rosinante.Core.Notes;

namespace Rosinante.Weapons;

/// <summary>
/// Cannon: one slow, heavy shell with a small blast on impact. Longer cooldown
/// than the machine gun, more punch, average recoil and a shell that travels
/// slower than a machine-gun bolt.
/// </summary>
public sealed class CannonWeapon : WeaponRuntime
{
    private double _nextFire = double.NegativeInfinity;

    public CannonWeapon(WeaponDef def) : base(def)
    {
    }

    public override void Trigger(NoteEvent note, WeaponContext ctx)
    {
        if (ctx.Now >= _nextFire)
        {
            Fire(ctx);
            _nextFire = ctx.Now + Def.MinInterval;
            return;
        }

        if (_charge < Def.Bank)
        {
            _charge++;
            return;
        }

        Dropped++;
    }

    public override void Tick(double delta, WeaponContext ctx)
    {
        int guard = 0;
        while (_charge > 0 && ctx.Now >= _nextFire && guard++ < 4)
        {
            _charge--;
            Fire(ctx);
            _nextFire += Def.MinInterval;
        }
    }

    public override double ReadyIn(double now) => Math.Max(0.0, _nextFire - now);

    public override void Reset()
    {
        base.Reset();
        _nextFire = double.NegativeInfinity;
    }

    private void Fire(WeaponContext ctx)
    {
        Vector2 direction = ctx.Aim;
        Vector2 origin = ctx.Muzzle + direction * 6f;

        ctx.Projectiles.FireBolt(origin, direction, Def.Speed, Def.Damage,
            Def.Life, Def.ProjectileRadius, Def.Pierce,
            aoeDamage: Def.AoeDamage, aoeRadius: Def.AoeRadius);

        Fired++;
        ctx.Recoil?.Invoke(Def.RecoilImpulse);
        ctx.OnShot?.Invoke(ctx.Hardpoint);
    }
}
