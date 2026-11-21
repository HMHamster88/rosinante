using System;
using Godot;

namespace Rosinante.Weapons;

/// <summary>
/// Cooldown + bank model from PLAN §4.4, reduced to what M1 needs: one trigger
/// per accepted note, a hard minimum interval, and a small stored bank so
/// machine-gun patterns stay steady instead of stuttering.
/// </summary>
public sealed class PlaceholderCannon
{
    public double MinInterval = 0.05;
    public int Bank = 2;

    /// <summary>Safety valve for huge frame hitches; leftover charge is kept.</summary>
    public int MaxFiresPerTick = 8;

    public long Fired { get; private set; }
    public long Dropped { get; private set; }

    public int Charge => _charge;

    private readonly Action _fire;
    private double _cooldown;
    private int _charge;

    public PlaceholderCannon(Action fire)
    {
        _fire = fire;
    }

    /// <summary>Called from the scheduler when a note is due.</summary>
    public void Trigger()
    {
        if (_cooldown <= 0.0 && _charge == 0)
        {
            Fire();
            _cooldown = MinInterval;
            return;
        }

        if (_charge < Bank)
        {
            _charge++;
            return;
        }

        Dropped++;
    }

    public void Tick(double delta)
    {
        if (_cooldown > 0.0) _cooldown -= delta;

        int firedThisTick = 0;
        while (_charge > 0 && _cooldown <= 0.0 && firedThisTick < MaxFiresPerTick)
        {
            Fire();
            _charge--;
            _cooldown += MinInterval;
            firedThisTick++;
        }
    }

    public void Reset()
    {
        _cooldown = 0.0;
        _charge = 0;
        Fired = 0;
        Dropped = 0;
    }

    private void Fire()
    {
        Fired++;
        _fire();
    }
}
