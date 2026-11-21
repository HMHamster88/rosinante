using System.Collections.Generic;
using Godot;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Laser: no projectile. While the instrument is audible (plus a short release
/// bridge), a ray damages every body on the line each tick. Note density changes
/// uptime, not tick rate (PLAN §4.4).
/// </summary>
public sealed class LaserWeapon : WeaponRuntime
{
    private readonly List<ArcadeBody> _candidates = new(32);

    private double _activeUntil;
    private double _lastTrigger = double.NegativeInfinity;
    private int _instrument;

    public bool Beaming { get; private set; }
    public int LastHitCount { get; private set; }
    public float DamageDealt { get; private set; }

    public LaserWeapon(WeaponDef def) : base(def)
    {
    }

    public override void Trigger(NoteEvent note, WeaponContext ctx)
    {
        if (ctx.Now - _lastTrigger < Def.MinInterval)
        {
            Dropped++;
            return;
        }

        _lastTrigger = ctx.Now;
        _instrument = note.InstrumentIndex;
        _activeUntil = System.Math.Max(_activeUntil, ctx.Now + Def.BeamDuration);

        Fired++;
        ctx.OnShot?.Invoke();
    }

    public override void Tick(double delta, WeaponContext ctx)
    {
        bool audible = _instrument > 0 && (ctx.IsInstrumentAudible?.Invoke(_instrument) ?? false);
        bool active = ctx.Now < _activeUntil || audible;

        Beaming = active;
        LastHitCount = 0;
        if (!active) return;

        Vector2 from = ctx.Muzzle;
        Vector2 to = from + ctx.Aim * Def.Range;

        ctx.Projectiles.ShowBeam(from, to, Def.BeamWidth, 1f);

        _candidates.Clear();
        ctx.World.QuerySegmentBodies(from, to, _candidates);

        float damage = Def.DamagePerSecond * (float)delta;

        foreach (var body in _candidates)
        {
            if (!body.Alive) continue;
            if (body.Layer is not (CollisionLayer.Enemy or CollisionLayer.Asteroid)) continue;

            float reach = body.Radius + Def.BeamWidth * 0.5f;
            if (CapsuleHit.DistanceSquaredSegmentToBody(from, to, body) > reach * reach) continue;

            body.Damage(damage);
            DamageDealt += damage;
            LastHitCount++;
        }

        // Continuous recoil, sized per second.
        ctx.Recoil?.Invoke(Def.RecoilImpulse * (float)delta);
    }

    public override void Reset()
    {
        base.Reset();
        _activeUntil = 0;
        _lastTrigger = double.NegativeInfinity;
        _instrument = 0;
        Beaming = false;
        DamageDealt = 0;
    }
}
