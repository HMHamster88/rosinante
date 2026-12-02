using System;
using Godot;
using Rosinante.Core.Notes;

namespace Rosinante.Weapons;

/// <summary>
/// Machine gun: burst of fast bolts, 50 ms floor, bank 2. Dense hi-hat patterns
/// turn into a stream, sparse notes still fire instantly, and overflow is
/// dropped rather than queued forever.
/// </summary>
public sealed class MachineGunWeapon : WeaponRuntime
{
    private double _nextFire = double.NegativeInfinity;
    private readonly Random _spreadRandom = new();

    public MachineGunWeapon(WeaponDef def) : base(def)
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
        while (_charge > 0 && ctx.Now >= _nextFire && guard++ < 8)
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
        float spread = Mathf.DegToRad(Def.SpreadDegrees);

        for (int round = 0; round < Def.RoundsPerShot; round++)
        {
            // Randomize each round inside the cone instead of alternating
            // between two fixed left/right angles.
            float angle = ((float)_spreadRandom.NextDouble() * 2f - 1f) * spread;
            Vector2 direction = ctx.Aim.Rotated(angle);
            Vector2 origin = ctx.Muzzle + direction * 4f;
            ctx.Projectiles.FireBolt(origin, direction, Def.Speed, Def.Damage,
                Def.Life, Def.ProjectileRadius, Def.Pierce);
        }

        Fired++;
        ctx.Recoil?.Invoke(Def.RecoilImpulse);
        ctx.OnShot?.Invoke(ctx.Hardpoint);
    }
}
