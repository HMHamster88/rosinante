using System;
using Godot;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Torpedo launcher: slow homing missile, long cooldown, bank 1, cap of three in
/// flight. Dense passages do not get free missiles (PLAN §4.4).
/// </summary>
public sealed class TorpedoWeapon : WeaponRuntime
{
    private double _nextFire = double.NegativeInfinity;

    /// <summary>0 = just fired, 1 = ready. Drives the HUD ring.</summary>
    public float Cooldown01 { get; private set; } = 1f;

    public TorpedoWeapon(WeaponDef def) : base(def)
    {
    }

    public override void Trigger(NoteEvent note, WeaponContext ctx)
    {
        if (ctx.Now >= _nextFire && ctx.Projectiles.CountActiveMissiles(this) < Def.MaxInFlight)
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
        float remaining = (float)(_nextFire - ctx.Now);
        Cooldown01 = Mathf.Clamp(1f - remaining / Mathf.Max(0.01f, (float)Def.MinInterval), 0f, 1f);

        if (_charge <= 0 || ctx.Now < _nextFire) return;
        if (ctx.Projectiles.CountActiveMissiles(this) >= Def.MaxInFlight) return;

        _charge--;
        Fire(ctx);
        _nextFire = ctx.Now + Def.MinInterval;
    }

    public override double ReadyIn(double now) => Math.Max(0.0, _nextFire - now);

    public override void Reset()
    {
        base.Reset();
        _nextFire = double.NegativeInfinity;
        Cooldown01 = 1f;
    }

    private void Fire(WeaponContext ctx)
    {
        // Enemies are the primary torpedo target; asteroids are only a fallback.
        ArcadeBody? target = FindTarget(ctx, CollisionLayer.Enemy)
            ?? FindTarget(ctx, CollisionLayer.Asteroid);
        Vector2 direction = target is not null
            ? (target.Position - ctx.Muzzle).Normalized()
            : ctx.Aim;

        ctx.Projectiles.FireMissile(
            ctx.Muzzle + direction * 6f,
            direction,
            target,
            Def.Speed,
            Mathf.DegToRad(Def.TurnRateDegrees),
            Def.Damage,
            Def.AoeDamage,
            Def.AoeRadius,
            Def.Life,
            Def.ProjectileRadius,
            Def.Range,
            this);

        Fired++;
        ctx.Recoil?.Invoke(Def.RecoilImpulse);
        ctx.OnShot?.Invoke(ctx.Hardpoint);
    }

    private ArcadeBody? FindTarget(WeaponContext ctx, CollisionLayer layer) =>
        ctx.World.FindNearest(ctx.Muzzle, Def.Range, layer);
}
