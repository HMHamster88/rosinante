using System.Collections.Generic;
using Godot;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;

namespace Rosinante.Weapons;

/// <summary>
/// Laser: no projectile. While the instrument is audible (plus a short release
/// bridge), a ray damages every body on the line each tick. Note density changes
/// uptime, not tick rate.
///
/// Each laser carries its own charge: it recovers while idle and drains while
/// beaming. Damage scales 35 % → 100 % with charge, and the beam colour walks the
/// hue wheel from blue (empty) to red (full). Two lasers charge independently.
/// </summary>
public sealed class LaserWeapon : WeaponRuntime
{
    private readonly List<ArcadeBody> _candidates = new(32);

    // A looping tracker sample can stay "audible" indefinitely because it has
    // no note-off. Cap how long that can hold the beam after the last note.
    private const double MaxSustainSeconds = 1.0;

    private double _activeUntil;
    private double _lastTrigger = double.NegativeInfinity;
    private int _instrument;

    /// <summary>0 = empty, 1 = full.</summary>
    public float Charge01 { get; private set; } = 0.25f;

    /// <summary>Charge gained per second while not beaming.</summary>
    public float ChargeRate = 0.25f;

    /// <summary>Charge lost per second while beaming.</summary>
    public float DischargeRate = 0.45f;

    /// <summary>Damage multiplier at zero charge.</summary>
    public float MinDamageFactor = 0.35f;

    /// <summary>Beam width at zero charge, as a fraction of the full width.</summary>
    public float MinWidthFactor = 0.4f;

    public float DamageFactor => Mathf.Lerp(MinDamageFactor, 1f, Charge01);

    /// <summary>Rendered and hit-tested width; thins out as the battery drains.</summary>
    public float CurrentBeamWidth => Def.BeamWidth * Mathf.Lerp(MinWidthFactor, 1f, Charge01);

    public bool Beaming { get; private set; }
    public int LastHitCount { get; private set; }
    public float DamageDealt { get; private set; }

    public LaserWeapon(WeaponDef def) : base(def)
    {
    }

    /// <summary>Blue at empty, cyan/green/yellow in between, red at full.</summary>
    public static Color ChargeColor(float charge)
    {
        float hue = Mathf.Lerp(0.6f, 0f, Mathf.Clamp(charge, 0f, 1f));
        return Color.FromHsv(hue, 0.9f, 1f);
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
        ctx.OnShot?.Invoke(ctx.Hardpoint);
    }

    public override void Tick(double delta, WeaponContext ctx)
    {
        bool sustained = ctx.Now - _lastTrigger <= MaxSustainSeconds;
        bool audible = _instrument > 0 && sustained &&
                       (ctx.IsInstrumentAudible?.Invoke(_instrument) ?? false);
        bool active = ctx.Now < _activeUntil || audible;

        Beaming = active;
        LastHitCount = 0;

        if (!active)
        {
            Charge01 = Mathf.Min(1f, Charge01 + ChargeRate * (float)delta);
            return;
        }

        Charge01 = Mathf.Max(0f, Charge01 - DischargeRate * (float)delta);

        Vector2 from = ctx.Muzzle;
        Vector2 to = from + ctx.Aim * Def.Range;
        float width = CurrentBeamWidth;

        ctx.Projectiles.ShowBeam(from, to, width, 1f, ChargeColor(Charge01));

        _candidates.Clear();
        ctx.World.QuerySegmentBodies(from, to, _candidates);

        float damage = Def.DamagePerSecond * (float)delta * DamageFactor;

        foreach (var body in _candidates)
        {
            if (!body.Alive) continue;
            if (body.Layer is not (CollisionLayer.Enemy or CollisionLayer.Asteroid)) continue;

            float reach = body.Radius + width * 0.5f;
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
        Charge01 = 0.25f;
    }
}
