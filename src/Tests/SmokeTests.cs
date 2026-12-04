using System;
using System.Collections.Generic;
using Godot;
using Rosinante.Core;
using Rosinante.Core.Music;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;
using Rosinante.Enemies;
using Rosinante.Fx;
using Rosinante.Hazards;
using Rosinante.Player;
using Rosinante.Progression;
using Rosinante.Weapons;
using Rosinante.TrackerGodot;
using Rosinante.UI;

namespace Rosinante.Tests;

/// <summary>
/// Headless regression suite for the parts that must never break: note
/// scheduling, chord dedupe, measured row timing, capsule narrowphase, impulse
/// response, and the three weapon models.
///
/// godot --headless --path . res://scenes/tests/SmokeTests.tscn
/// </summary>
public partial class SmokeTests : Node
{
    private int _passed;
    private int _failed;

    public override void _Ready()
    {
        TestSchedulerOrdering();
        TestSchedulerQueueCap();
        TestChordDedupe();
        TestMeasuredRowTiming();
        TestMetronome();
        TestCapsuleContacts();
        TestImpulseResponse();
        TestBroadphase();
        TestMachineGun();
        TestCannon();
        TestLaser();
        TestLaserCharge();
        TestTorpedoHoming();
        TestTorpedoRetarget();
        TestTorpedoAoe();
        TestTorpedoInFlightCap();
        TestShipSteering();
        TestHardpoints();
        TestHardpointAutoAim();
        TestRibbonScrollbarDrag();
        TestEnemyBehaviours();
        TestHostileBolts();
        TestAsteroidSplitting();
        TestSpawnDirector();
        TestArenaBoundary();
        TestContactRules();
        TestTrackLibraryAndConfig();
        TestCameraFollow();
        TestRunProgress();
        TestPickups();
        TestUpgradePool();
        TestLocalization();
        TestControlBindings();
        TestTrackTimelineCoverage();
        TestInstrumentSwitch();
        TestNoteSchedule();
        TestInstrumentNaming();
        TestManagedTrackerEngine();

        GD.Print($"Smoke: {_passed} passed, {_failed} failed");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- pipeline

    private void TestSchedulerOrdering()
    {
        var scheduler = new FiringScheduler { LatencySeconds = 0.15 };
        long t0 = 1_000_000;
        int fires = 0;

        scheduler.Enqueue(Note("hat", 1, arrival: t0), t0);
        scheduler.Drain(t0 + 149_000, _ => fires++);
        Check("scheduler does not fire early", fires == 0);

        scheduler.Drain(t0 + 151_000, _ => fires++);
        Check("scheduler fires after latency", fires == 1);
        Check("scheduler empties the queue", scheduler.Count == 0);

        var ordered = new FiringScheduler();
        var order = new List<string>();
        long now = 5_000_000;

        ordered.LatencySeconds = 0.20;
        ordered.Enqueue(Note("late", 2, arrival: now), now);
        ordered.LatencySeconds = 0.05;
        ordered.Enqueue(Note("early", 3, arrival: now), now);
        ordered.LatencySeconds = 0.10;
        ordered.Enqueue(Note("middle", 4, arrival: now), now);

        ordered.Drain(now + 1_000_000, n => order.Add(n.InstrumentName));
        Check("scheduler drains in due-time order",
            string.Join(",", order) == "early,middle,late");
    }

    private void TestSchedulerQueueCap()
    {
        var scheduler = new FiringScheduler { MaxQueue = 2 };
        long t0 = 2_000_000;
        for (int i = 0; i < 3; i++) scheduler.Enqueue(Note("hat", i, arrival: t0), t0);

        Check("scheduler queue cap", scheduler.Count == 2 && scheduler.Dropped == 1);
    }

    private void TestChordDedupe()
    {
        var filter = new NoteFilter();
        Check("first note accepted", filter.Accept(Note("hat", 10, instrument: 2)));
        Check("chord collapses to one trigger", !filter.Accept(Note("hat", 10, instrument: 2)));
        Check("next row accepted", filter.Accept(Note("hat", 11, instrument: 2)));

        filter.SetEnabled(2, false);
        Check("disabled instrument rejected", !filter.Accept(Note("hat", 12, instrument: 2)));
        filter.SetEnabled(2, true);

        filter.Reset();
        Check("reset re-enables dedupe", filter.Accept(Note("hat", 10, instrument: 2)));
    }

    private void TestMeasuredRowTiming()
    {
        var clock = new MusicClock();
        long t = 0;
        for (int row = 0; row < 30; row++)
        {
            clock.OnRow(new RowInfo(row, 0, 0, 1, row + 1, t));
            t += 180_000;
        }

        Check($"row time measured (got {clock.RowSeconds * 1000.0:F1} ms)",
            Math.Abs(clock.RowSeconds - 0.180) < 0.005);
        Check("intensity rises with note density", clock.Intensity01 > 0.2);

        double before = clock.RowSeconds;
        clock.OnRow(new RowInfo(0, 1, 0, 1, 31, t));
        Check("wrap is ignored for timing",
            Math.Abs(clock.RowSeconds - before) < 1e-9 && clock.RowSeconds is > 0.01 and < 1.0);
    }

    private void TestMetronome()
    {
        var metronome = new MetronomeNoteSource(120.0);
        int notes = 0;
        int rows = 0;
        metronome.NoteOn += _ => notes++;
        metronome.RowArrived += _ => rows++;

        metronome.Tick(1.0, 0);
        Check("metronome emits two beats per second", notes == 2 && rows == 2);

        metronome.Tick(0.25, 1_000_000);
        Check("metronome accumulates fractional time", notes == 2);
        metronome.Tick(0.25, 1_250_000);
        Check("metronome fires on the full interval", notes == 3);
    }

    // ----------------------------------------------------------------- physics

    private void TestCapsuleContacts()
    {
        var ship = new ArcadeBody
        {
            Shape = BodyShape.Capsule,
            Radius = 9f,
            HalfSegment = 9f,
            Position = Vector2.Zero,
            Heading = 0f,
        };

        var nose = new ArcadeBody { Position = new Vector2(19f, 0f), Radius = 2f };
        Check("nose contact registers", CapsuleHit.Overlap(ship, nose, out Vector2 noseNormal, out float noseDepth));
        Check("nose contact normal points backward", noseNormal.X < -0.9f);
        Check("nose penetration is sane", Math.Abs(noseDepth - 1f) < 0.01f);

        var flank = new ArcadeBody { Position = new Vector2(0f, 10f), Radius = 2f };
        Check("flank contact registers", CapsuleHit.Overlap(ship, flank, out Vector2 flankNormal, out _));
        Check("flank contact normal points inward", flankNormal.Y < -0.9f);

        // The AABB of a rotated capsule covers this corner, but the capsule does not.
        var corner = new ArcadeBody { Position = new Vector2(12f, 12f), Radius = 2f };
        Check("AABB corner gap is not a hit", !CapsuleHit.Overlap(ship, corner, out _, out _));

        var rotated = new ArcadeBody
        {
            Shape = BodyShape.Capsule,
            Radius = 9f,
            HalfSegment = 9f,
            Position = Vector2.Zero,
            Heading = Mathf.Pi * 0.5f,
        };
        var sideways = new ArcadeBody { Position = new Vector2(19f, 0f), Radius = 2f };
        Check("rotated capsule narrow side is not a hit",
            !CapsuleHit.Overlap(rotated, sideways, out _, out _));
    }

    private void TestImpulseResponse()
    {
        var world = new CollisionWorld();
        var a = world.Add(new ArcadeBody
        {
            Position = new Vector2(-4.5f, 0f), Radius = 5f, Mass = 1f, Restitution = 0f,
            Velocity = new Vector2(60f, 0f), Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        var b = world.Add(new ArcadeBody
        {
            Position = new Vector2(4.5f, 0f), Radius = 5f, Mass = 3f, Restitution = 0f,
            Velocity = new Vector2(-60f, 0f), Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });

        int impacts = 0;
        world.OnImpact += _ => impacts++;
        world.Step(1f / 60f);

        Check("one impact per pair", impacts == 1);
        Check("impulse pushes bodies apart", a.ExternalVelocity.X < 0f && b.ExternalVelocity.X > 0f);
        Check("lighter body takes more impulse",
            Math.Abs(a.ExternalVelocity.X) > Math.Abs(b.ExternalVelocity.X));
        Check("no penetration left", a.Position.DistanceTo(b.Position) >= 9.99f);
    }

    private void TestBroadphase()
    {
        var world = new CollisionWorld();
        world.Add(new ArcadeBody { Position = Vector2.Zero, Radius = 10f, Layer = CollisionLayer.Enemy });
        world.Add(new ArcadeBody { Position = new Vector2(1000f, 0f), Radius = 10f, Layer = CollisionLayer.Enemy });
        world.RebuildGrid();

        var results = new List<ArcadeBody>();
        world.QueryCircle(Vector2.Zero, 40f, results);
        Check("grid query finds only the near body", results.Count == 1);

        results.Clear();
        world.QuerySegmentBodies(new Vector2(-500f, 0f), new Vector2(1500f, 0f), results);
        Check("segment query spans both bodies", results.Count == 2);
    }

    // ----------------------------------------------------------------- weapons

    private void TestMachineGun()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var gun = (MachineGunWeapon)WeaponLibrary.Create(WeaponKind.MachineGun);

        gun.Trigger(Note("hat", 1), ctx);
        Check("gun fires immediately", gun.Fired == 1);
        Check("gun spawns its round count", CountActiveBolts(projectiles) == 2);

        gun.Trigger(Note("hat", 2), ctx);
        gun.Trigger(Note("hat", 3), ctx);
        gun.Trigger(Note("hat", 4), ctx);
        Check("gun banks up to limit", gun.Banked == 2);
        Check("gun drops overflow", gun.Dropped == 1);

        ctx.Now = 0.06;
        gun.Tick(0.01, ctx);
        Check("gun releases one banked shot", gun.Fired == 2 && gun.Banked == 1);

        ctx.Now = 0.12;
        gun.Tick(0.01, ctx);
        Check("gun releases the second banked shot", gun.Fired == 3 && gun.Banked == 0);
    }

    private void TestCannon()
    {
        WeaponDef mg = WeaponLibrary.MachineGun();
        WeaponDef torpedo = WeaponLibrary.Torpedo();
        WeaponDef cannon = WeaponLibrary.Cannon();

        Check("cannon hits harder than a machine-gun burst",
            cannon.Damage > mg.Damage * mg.RoundsPerShot);
        Check("cannon cooldown is longer than the machine gun",
            cannon.MinInterval > mg.MinInterval);
        Check("cannon shell travels slower than a machine-gun bolt",
            cannon.Speed < mg.Speed);
        Check("cannon recoil is between the machine gun and torpedo",
            cannon.RecoilImpulse > mg.RecoilImpulse &&
            cannon.RecoilImpulse < torpedo.RecoilImpulse);
        Check("cannon blast is smaller than a torpedo blast",
            cannon.AoeRadius > 0f && cannon.AoeRadius < torpedo.AoeRadius);

        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var target = world.Add(new ArcadeBody
        {
            Position = new Vector2(220f, 0f), Radius = 12f,
            Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        var splash = world.Add(new ArcadeBody
        {
            Position = new Vector2(238f, 18f), Radius = 10f,
            Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        world.RebuildGrid();

        var weapon = (CannonWeapon)WeaponLibrary.Create(WeaponKind.Cannon);
        weapon.Trigger(Note("kick", 1), ctx);
        Check("cannon fires immediately", weapon.Fired == 1);

        long fired = weapon.Fired;
        weapon.Trigger(Note("kick", 2), ctx);
        Check("cannon banks a shot during its cooldown", weapon.Fired == fired);

        for (int i = 0; i < 40 && target.Hp >= 100f; i++)
        {
            ctx.Now += 1.0 / 60.0;
            weapon.Tick(1.0 / 60.0, ctx);
            projectiles.Step(1.0 / 60.0, world);
        }

        Check("cannon shell damages the target", target.Hp < 100f);
        Check("cannon explosion splashes nearby", splash.Hp < 100f);
    }

    private void TestLaser()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles, audible: _ => false);

        var target = world.Add(new ArcadeBody
        {
            Position = new Vector2(200f, 0f), Radius = 10f,
            Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        var offLine = world.Add(new ArcadeBody
        {
            Position = new Vector2(200f, 120f), Radius = 10f,
            Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        world.RebuildGrid();

        var laser = (LaserWeapon)WeaponLibrary.Create(WeaponKind.Laser);
        laser.Trigger(Note("lead", 1, instrument: 3), ctx);

        ctx.Now = 0.05;
        laser.Tick(0.1, ctx);

        Check("laser is beaming", laser.Beaming);
        Check("laser damages the body on the line", target.Hp < 100f);
        Check("laser ignores bodies off the line", offLine.Hp == 100f);
        Check("laser counts one hit", laser.LastHitCount == 1);
        Check("laser emits a beam for rendering", projectiles.Beams.Count == 1);

        ctx.Now = 1.0;
        laser.Tick(0.1, ctx);
        Check("laser releases when the instrument stops", !laser.Beaming);

        // A looping sample reports itself audible forever because it has no
        // note-off. The beam must still release after the sustain cap.
        ctx.IsInstrumentAudible = _ => true;
        ctx.Now = 1.1;
        laser.Trigger(Note("lead", 2, instrument: 3), ctx);
        laser.Tick(0.1, ctx);
        Check("laser beams while a looping instrument is audible", laser.Beaming);

        for (int i = 0; i < 100; i++)
        {
            ctx.Now += 0.02;
            laser.Tick(0.02, ctx);
        }
        Check("laser releases when a looping sample never stops", !laser.Beaming);
    }

    private void TestLaserCharge()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles, audible: _ => false);

        var laser = (LaserWeapon)WeaponLibrary.Create(WeaponKind.Laser);
        float start = laser.Charge01;
        float thinWidth = laser.CurrentBeamWidth;

        for (int i = 0; i < 60; i++)
        {
            ctx.Now += 1.0 / 60.0;
            laser.Tick(1.0 / 60.0, ctx);
        }
        Check("laser charges while idle", laser.Charge01 > start);

        for (int i = 0; i < 300; i++)
        {
            ctx.Now += 1.0 / 60.0;
            laser.Tick(1.0 / 60.0, ctx);
        }
        Check("laser charge caps at full", Math.Abs(laser.Charge01 - 1f) < 0.001f);
        Check("full charge gives full damage", laser.DamageFactor > 0.999f);
        Check("beam widens with charge", laser.CurrentBeamWidth > thinWidth * 1.5f);

        Color cold = LaserWeapon.ChargeColor(0f);
        Color hot = LaserWeapon.ChargeColor(1f);
        Check("empty charge is blue", cold.B > cold.R);
        Check("full charge is red", hot.R > hot.B);

        var second = (LaserWeapon)WeaponLibrary.Create(WeaponKind.Laser);
        second.Tick(1.0 / 60.0, ctx);
        Check("lasers charge independently", Math.Abs(second.Charge01 - laser.Charge01) > 0.5f);

        var target = world.Add(new ArcadeBody
        {
            Position = new Vector2(200f, 0f),
            Radius = 10f,
            Layer = CollisionLayer.Enemy,
            Hp = 1000f,
            MaxHp = 1000f,
        });
        world.RebuildGrid();

        var beam = (LaserWeapon)WeaponLibrary.Create(WeaponKind.Laser);
        for (int i = 0; i < 240; i++) beam.Tick(1.0 / 60.0, ctx);

        beam.Trigger(Note("lead", 1, instrument: 3), ctx);
        float before = beam.Charge01;
        ctx.Now += 0.05;
        beam.Tick(0.05, ctx);

        Check("laser drains while beaming", beam.Charge01 < before);
        Check("beamed body takes damage", target.Hp < 1000f);
    }

    private void TestTorpedoHoming()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var target = world.Add(new ArcadeBody
        {
            Position = new Vector2(0f, 320f), Radius = 16f, Mass = 1f,
            Layer = CollisionLayer.Enemy, Hp = 200f, MaxHp = 200f,
        });
        world.RebuildGrid();

        var launcher = (TorpedoWeapon)WeaponLibrary.Create(WeaponKind.Torpedo);
        launcher.Trigger(Note("bass", 1, instrument: 1), ctx);

        Check("torpedo launches a missile", projectiles.ActiveMissiles + CountMissiles(projectiles) >= 1);

        for (int i = 0; i < 240; i++)
        {
            ctx.Now += 1.0 / 60.0;
            world.Step(1f / 60f);
            projectiles.Step(1.0 / 60.0, world);
            if (target.Hp < 200f) break;
        }

        Check($"torpedo homes to the target (hp {target.Hp:F0})", target.Hp < 200f);
    }

    private void TestTorpedoRetarget()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var primary = world.Add(new ArcadeBody
        {
            Position = new Vector2(0f, 220f), Radius = 16f, Mass = 1f,
            Layer = CollisionLayer.Enemy, Hp = 200f, MaxHp = 200f,
        });
        var secondary = world.Add(new ArcadeBody
        {
            Position = new Vector2(0f, 420f), Radius = 16f, Mass = 1f,
            Layer = CollisionLayer.Enemy, Hp = 200f, MaxHp = 200f,
        });
        world.Add(new ArcadeBody
        {
            Position = new Vector2(60f, 80f), Radius = 12f, Mass = 1f,
            Layer = CollisionLayer.Asteroid, Hp = 100f, MaxHp = 100f,
        });
        world.RebuildGrid();

        var launcher = (TorpedoWeapon)WeaponLibrary.Create(WeaponKind.Torpedo);
        launcher.Trigger(Note("bass", 1, instrument: 1), ctx);

        ProjectileSystem.Missile initial = default;
        bool found = false;
        foreach (var missile in projectiles.Missiles)
        {
            if (!missile.Active) continue;
            initial = missile;
            found = true;
            break;
        }

        Check("torpedo prefers an enemy over a closer asteroid",
            found && ReferenceEquals(initial.Target, primary));

        primary.Damage(1000f);
        ctx.Now += 1.0 / 60.0;
        projectiles.Step(1.0 / 60.0, world);

        ArcadeBody? retargeted = null;
        foreach (var missile in projectiles.Missiles)
        {
            if (!missile.Active) continue;
            retargeted = missile.Target;
            break;
        }

        Check("destroyed torpedo target is replaced by the next enemy",
            ReferenceEquals(retargeted, secondary));
    }

    private void TestTorpedoAoe()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var primary = world.Add(new ArcadeBody
        {
            Position = new Vector2(220f, 0f), Radius = 16f, Mass = 1f,
            Layer = CollisionLayer.Enemy, Hp = 500f, MaxHp = 500f,
        });
        var splash = world.Add(new ArcadeBody
        {
            Position = new Vector2(255f, 0f), Radius = 16f, Mass = 1f,
            Layer = CollisionLayer.Enemy, Hp = 500f, MaxHp = 500f,
        });
        world.RebuildGrid();

        var launcher = (TorpedoWeapon)WeaponLibrary.Create(WeaponKind.Torpedo);
        int explosions = 0;
        projectiles.Explosion += (_, _) => explosions++;
        launcher.Trigger(Note("bass", 1, instrument: 1), ctx);

        for (int i = 0; i < 180; i++)
        {
            ctx.Now += 1.0 / 60.0;
            world.Step(1f / 60f);
            projectiles.Step(1.0 / 60.0, world);
            if (projectiles.ActiveMissiles == 0) break;
        }

        Check("torpedo direct hit lands", primary.Hp < 500f);
        Check("torpedo explosion fires a visual event", explosions == 1);
        Check("torpedo blast splashes nearby bodies", splash.Hp < 500f);
        Check("torpedo blast pushes nearby bodies",
            splash.ExternalVelocity.LengthSquared() > 0.01f || splash.Position.X != 255f);
    }

    private void TestTorpedoInFlightCap()
    {
        var world = new CollisionWorld();
        var projectiles = new ProjectileSystem();
        var ctx = MakeContext(world, projectiles);

        var launcher = (TorpedoWeapon)WeaponLibrary.Create(WeaponKind.Torpedo);

        // No targets and no Step() calls: missiles stay alive, so the cap is visible.
        for (int i = 0; i < 4; i++)
        {
            ctx.Now = i * 1.5;
            launcher.Trigger(Note("bass", i + 1, instrument: 1), ctx);
        }

        Check("torpedo caps missiles in flight", CountMissiles(projectiles) == 3);
        Check("torpedo banks the blocked shot", launcher.Banked == 1);

        var cdWorld = new CollisionWorld();
        var cdShots = new ProjectileSystem();
        var cdCtx = MakeContext(cdWorld, cdShots);
        var cd = (TorpedoWeapon)WeaponLibrary.Create(WeaponKind.Torpedo);

        cd.Trigger(Note("bass", 1, instrument: 1), cdCtx);
        cdCtx.Now = 0.7;
        cd.Tick(0.1, cdCtx);
        Check("torpedo cooldown progresses", cd.Cooldown01 is > 0.3f and < 0.7f);

        cdCtx.Now = 2.0;
        cd.Tick(0.1, cdCtx);
        Check("torpedo cooldown reaches ready", cd.Cooldown01 > 0.999f);
    }

    private void TestShipSteering()
    {
        var ship = new ShipController();

        // Thrust along the hull while the turret aims elsewhere.
        for (int i = 0; i < 60; i++)
            ship.Update(1.0 / 60.0, 1f, 0f, Vector2.Right);

        Check("thrust accelerates along the hull", ship.Body.Velocity.X > 100f);
        Check("hull holds heading without turn input", Mathf.Abs(ship.Body.Heading) < 0.01f);
        Check("aim is independent of hull", ship.AimDirection.Dot(Vector2.Right) > 0.99f);

        // A/D rotate the hull; aim keeps tracking its own target.
        for (int i = 0; i < 30; i++)
            ship.Update(1.0 / 60.0, 0f, 1f, Vector2.Left);

        Check("turn input rotates the hull", ship.Body.Heading > 0.5f);
        Check("aim still tracks while the hull rotates", ship.AimDirection.Dot(Vector2.Left) > 0.99f);

        // S thrusts backwards along the nose.
        var reverse = new ShipController();
        for (int i = 0; i < 60; i++)
            reverse.Update(1.0 / 60.0, -1f, 0f, Vector2.Up);

        Check("reverse thrust moves backward", reverse.Body.Velocity.X < -50f);
        Check("reverse is capped below forward speed",
            reverse.Body.Velocity.Length() <= reverse.MaxReverseSpeed + 1f &&
            reverse.MaxReverseSpeed < reverse.MaxSpeed);
    }

    private void TestHardpoints()
    {
        Check("ship has five hardpoints", Hardpoints.Count == 5);

        var ship = new ShipController();
        Vector2 forePort = ship.HardpointMuzzle(0);
        Check("fore-port muzzle sits on the port wing",
            Mathf.Abs(forePort.X - 12.5f) < 0.01f && Mathf.Abs(forePort.Y + 7.5f) < 0.01f);

        ship.Body.Heading = Mathf.Pi * 0.5f;
        Vector2 rotated = ship.HardpointMuzzle(0);
        Check("hardpoint muzzle follows hull rotation",
            Mathf.Abs(rotated.X - 7.5f) < 0.01f && Mathf.Abs(rotated.Y - 12.5f) < 0.01f);

        ship.Body.Heading = 0f;

        var projectiles = new ProjectileSystem();
        var ctx = new WeaponContext
        {
            Muzzle = ship.HardpointMuzzle(0),
            Aim = Vector2.Right,
            Now = 1.0,
            Hardpoint = 0,
            World = new CollisionWorld(),
            Projectiles = projectiles,
        };
        new MachineGunWeapon(WeaponLibrary.MachineGun()).Trigger(Note("hat", 1), ctx);

        bool muzzleShot = false;
        foreach (ProjectileSystem.Bolt bolt in projectiles.Bolts)
        {
            if (!bolt.Active) continue;
            if (bolt.Position.DistanceTo(ctx.Muzzle) < 8f) muzzleShot = true;
        }
        Check("machine-gun bolts spawn at the hardpoint muzzle", muzzleShot);
    }

    private void TestHardpointAutoAim()
    {
        Vector2 muzzle = new(12.5f, -7.5f);
        Vector2 fallback = Vector2.Up;

        var world = new CollisionWorld();
        var enemy = world.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.FromAngle(Mathf.DegToRad(-60f)) * 300f,
            Radius = 12f, Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        world.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.FromAngle(Mathf.DegToRad(-75f)) * 80f,
            Radius = 10f, Layer = CollisionLayer.Asteroid, Hp = 50f, MaxHp = 50f,
        });
        world.RebuildGrid();

        Check("mount auto-aim prefers an enemy over a closer asteroid",
            ReferenceEquals(HardpointAim.FindTarget(world, muzzle, 900f), enemy));

        var behind = new CollisionWorld();
        var behindEnemy = behind.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.FromAngle(Mathf.DegToRad(120f)) * 120f,
            Radius = 12f, Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        behind.RebuildGrid();

        Check("mount auto-aim can target behind the hull",
            ReferenceEquals(HardpointAim.FindTarget(behind, muzzle, 900f), behindEnemy));

        var rockOnly = new CollisionWorld();
        var rock = rockOnly.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.FromAngle(Mathf.DegToRad(-80f)) * 90f,
            Radius = 10f, Layer = CollisionLayer.Asteroid, Hp = 50f, MaxHp = 50f,
        });
        rockOnly.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.FromAngle(Mathf.DegToRad(130f)) * 1200f,
            Radius = 12f, Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
        });
        rockOnly.RebuildGrid();

        Check("mount auto-aim falls back to an asteroid",
            ReferenceEquals(HardpointAim.FindTarget(rockOnly, muzzle, 900f), rock));

        var aimed = HardpointAim.Resolve(world, muzzle, 900f, fallback);
        Check("mount auto-aim points at the chosen target",
            aimed.Dot((enemy.Position - muzzle).Normalized()) > 0.999f);

        var empty = new CollisionWorld();
        empty.RebuildGrid();
        Vector2 idle = HardpointAim.Resolve(empty, muzzle, 900f, fallback);
        Check("idle mount points along the ship aim", idle.Dot(fallback) > 0.999f);

        var crowd = new CollisionWorld();
        var crowdEnemies = new List<ArcadeBody>();
        for (int i = 0; i < 7; i++)
        {
            Vector2 direction = Vector2.FromAngle(i * Mathf.Pi * 2f / 7f);
            crowdEnemies.Add(crowd.Add(new ArcadeBody
            {
                Position = muzzle + direction * (100f + i * 100f),
                Radius = 8f, Layer = CollisionLayer.Enemy, Hp = 100f, MaxHp = 100f,
            }));
        }
        crowd.Add(new ArcadeBody
        {
            Position = muzzle + Vector2.Right * 40f,
            Radius = 8f, Layer = CollisionLayer.Asteroid, Hp = 50f, MaxHp = 50f,
        });
        crowd.RebuildGrid();

        var targets = new List<ArcadeBody>();
        HardpointAim.FindTargets(crowd, muzzle, 900f, 5, targets);
        Check("auto-aim collects the five closest enemies", targets.Count == 5);
        Check("auto-aim keeps the closest five in order",
            ReferenceEquals(targets[0], crowdEnemies[0]) &&
            ReferenceEquals(targets[4], crowdEnemies[4]));
        Check("auto-aim does not mix asteroids into an enemy crowd",
            targets.TrueForAll(target => target.Layer == CollisionLayer.Enemy));

        ArcadeBody? picked = HardpointAim.PickTarget(crowd, muzzle, 900f,
            5, targets, new Random(7));
        Check("auto-aim picks one of the five closest",
            picked is not null && targets.Contains(picked));
    }

    private void TestRibbonScrollbarDrag()
    {
        var song = new TrackerSong
        {
            LengthSeconds = 300,
            TimelineBuckets = 1024,
            InstrumentBuckets = new int[2 * 1024],
        };
        var ribbon = new InstrumentRibbonList();
        AddChild(ribbon);
        ribbon.Size = new Vector2(1000, 220);
        var rows = new List<RibbonInstrument>
        {
            new() { Index = 1, Name = "one", Plays = 1 },
        };
        ribbon.Configure(song, rows, 1, canSeek: false);
        ribbon.SetZoom(0.5f);

        float before = ribbon.ScrollSeconds;
        int selections = 0;
        ribbon.InstrumentSelected += _ => selections++;
        float barY = ribbon.Size.Y - 3f;

        ribbon._GuiInput(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            Pressed = true,
            Position = new Vector2(700, barY),
        });
        ribbon._GuiInput(new InputEventMouseMotion
        {
            Position = new Vector2(760, barY),
        });
        ribbon._GuiInput(new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            Pressed = false,
            Position = new Vector2(760, barY),
        });

        Check("ribbon scrollbar drag pans the ribbon", ribbon.ScrollSeconds > before);
        Check("ribbon scrollbar drag does not select a row", selections == 0);

        ribbon.Free();
    }

    private void TestEnemyBehaviours()
    {        var world = new CollisionWorld();
        var shots = new ProjectileSystem();
        var ship = world.Add(new ArcadeBody
        {
            Position = Vector2.Zero, Radius = 10f, Layer = CollisionLayer.Ship, Hp = 100f, MaxHp = 100f,
        });
        var ctx = new EnemyContext(Vector2.Zero, world, shots, 5.0);

        var drone = new DroneEnemy(world, new Vector2(300f, 0f));
        float before = drone.Body.Position.DistanceTo(ship.Position);
        for (int i = 0; i < 30; i++)
        {
            drone.Update(1.0 / 60.0, ctx);
            world.Step(1f / 60f);
        }
        Check("drone closes on the ship", drone.Body.Position.DistanceTo(ship.Position) < before - 20f);

        var spitter = new SpitterEnemy(world, new Vector2(100f, 0f), 0f);
        spitter.Update(1.0 / 60.0, new EnemyContext(Vector2.Zero, world, shots, 1.0));
        Check("spitter backs off inside its ring", spitter.Body.Velocity.X > 10f);
        Check("spitter fires hostile plasma", CountHostileBolts(shots) > 0);
        Check("spitter core charges before a shot", spitter.Charge01(2.7) > 0.4f);
        Check("spitter core is dark after firing", spitter.Charge01(1.0) <= 0f);

        var rammer = new RammerEnemy(world, new Vector2(300f, 0f));
        rammer.Update(1.0 / 60.0, ctx);
        Check("rammer telegraphs before dashing", rammer.State == RammerState.Telegraph);
        Check("rammer locks its dash line during the tell",
            Mathf.Abs(rammer.DashDirection.X + 1f) < 0.01f && Mathf.Abs(rammer.DashDirection.Y) < 0.01f);

        for (int i = 0; i < 45; i++) rammer.Update(1.0 / 60.0, ctx);
        Check("rammer dashes after the telegraph",
            rammer.State == RammerState.Dash && rammer.Body.Velocity.Length() > 400f);

        shots.Reset();
        var elite = new EliteEnemy(world, new Vector2(300f, 0f), 0f);
        elite.Update(1.0 / 60.0, new EnemyContext(Vector2.Zero, world, shots, 5.0));
        Check("elite fires a three-shot spread", CountHostileBolts(shots) == 3);
        Check("elite pods charge before a volley", elite.Charge01(7.2) > 0.5f);
        Check("elite pods are dark after firing", elite.Charge01(5.0) <= 0f);
    }

    private void TestHostileBolts()
    {
        var world = new CollisionWorld();
        var shots = new ProjectileSystem();
        var ship = world.Add(new ArcadeBody
        {
            Position = Vector2.Zero, Radius = 12f, Mass = 1f,
            Layer = CollisionLayer.Ship, Hp = 100f, MaxHp = 100f,
        });
        world.RebuildGrid();

        float damage = 0f;
        shots.BodyHit += (body, amount) =>
        {
            if (body.Layer == CollisionLayer.Ship) damage += amount;
        };

        // Friendly fire must not touch the ship.
        shots.FireBolt(new Vector2(-60f, 0f), Vector2.Right, 400f, 9f, 1f, 4f, 0);
        for (int i = 0; i < 20; i++)
        {
            world.Step(1f / 60f);
            shots.Step(1.0 / 60.0, world);
        }
        Check("friendly bolts pass through the ship", Math.Abs(damage) < 0.001f);

        shots.FireBolt(new Vector2(-60f, 0f), Vector2.Right, 400f, 7f, 1f, 4f, 0, hostile: true);
        for (int i = 0; i < 20; i++)
        {
            world.Step(1f / 60f);
            shots.Step(1.0 / 60.0, world);
        }
        Check("hostile bolts hit the ship", Math.Abs(damage - 7f) < 0.001f);
    }

    private void TestAsteroidSplitting()
    {
        var world = new CollisionWorld();
        var field = new AsteroidField();
        world.Add(new ArcadeBody { Position = Vector2.Zero, Radius = 10f, Layer = CollisionLayer.Ship });

        for (int i = 0; i < 6; i++) field.Update(0.9, 0.0, 0f, Vector2.Zero, world);
        Check("field seeds asteroids", field.Asteroids.Count > 0);

        Asteroid? target = null;
        foreach (var asteroid in field.Asteroids)
        {
            if (asteroid.Size <= 0) continue;
            target = asteroid;
            break;
        }

        Check("field includes a splittable rock", target is not null);
        if (target is null) return;

        int size = target.Size;
        target.Body.Damage(999f);
        field.Update(1.0 / 60.0, 1.0, 0f, Vector2.Zero, world);

        bool foundChild = false;
        foreach (var asteroid in field.Asteroids)
            if (asteroid.Size == size - 1) foundChild = true;

        Check("destroyed rock splits into smaller ones", foundChild);
        Check("split adds bodies to the field", field.Asteroids.Count >= 2);
    }

    private void TestSpawnDirector()
    {
        var world = new CollisionWorld();
        var shots = new ProjectileSystem();
        world.Add(new ArcadeBody { Position = Vector2.Zero, Radius = 10f, Layer = CollisionLayer.Ship, Hp = 100f, MaxHp = 100f });

        var quiet = new SpawnDirector();
        quiet.Update(0.016, 30.0, 0f, Vector2.Zero, world, shots);
        var loud = new SpawnDirector();
        loud.Update(0.016, 30.0, 1f, Vector2.Zero, world, shots);
        Check("intensity raises the spawn rate", loud.SpawnRate > quiet.SpawnRate);

        var director = new SpawnDirector();
        for (int i = 0; i < 120; i++)
            director.Update(1.0 / 60.0, i / 60.0, 1f, Vector2.Zero, world, shots);

        Check("director spawns enemies", director.Enemies.Count > 0);

        bool outside = true;
        foreach (var enemy in director.Enemies)
            if (enemy.Body.Position.Length() < 400f) outside = false;
        Check("enemies spawn outside the safety radius", outside);
    }

    private void TestArenaBoundary()
    {
        var world = new CollisionWorld();
        var body = world.Add(new ArcadeBody
        {
            Position = new Vector2(Arena.HardRadius + 30f, 0f),
            Velocity = new Vector2(120f, 0f),
            Radius = 10f,
            Layer = CollisionLayer.Asteroid,
        });

        Arena.Apply(world, 1f / 60f);
        Check("arena clamps the hard limit", body.Position.Length() <= Arena.HardRadius + 0.01f);
        Check("arena reflects outward velocity", body.Velocity.X < 0f);
    }

    private void TestContactRules()
    {
        Check("asteroid damage scales with closing speed",
            ContactRules.ShipDamageFromAsteroid(400f) > ContactRules.ShipDamageFromAsteroid(100f));

        var enemy = new ArcadeBody { Layer = CollisionLayer.Enemy };
        Check("enemy contact damage is constant",
            Math.Abs(ContactRules.ShipContactDamage(enemy, 500f) - ContactRules.ShipEnemyDamage) < 0.001f);
    }

    private void TestTrackLibraryAndConfig()
    {
        var tracks = TrackLibrary.Discover();
        Check("track library discovers modules", tracks.Count >= 1);

        bool hasCronolog = false;
        bool hasForegone = false;
        foreach (var track in tracks)
        {
            if (track.Path.EndsWith("CRONOLOG.S3M", StringComparison.OrdinalIgnoreCase)) hasCronolog = true;
            if (track.Path.EndsWith("Foregone.it", StringComparison.OrdinalIgnoreCase)) hasForegone = true;
        }
        Check("library lists CRONOLOG.S3M", hasCronolog);
        Check("library lists Foregone.it", hasForegone);
        Check("library has the ten curated tracks", tracks.Count >= 10);

        int withInstruments = 0;
        foreach (var track in tracks)
        {
            GD.Print($"  track '{track.Title}' [{track.Song.Format}] {track.Song.Channels}ch, " +
                     $"{track.Song.InstrumentNames.Length} instruments, {track.Song.LengthSeconds:F0}s");
            if (track.Song.InstrumentNames.Length > 0) withInstruments++;
        }
        Check("every discovered track has instruments", withInstruments == tracks.Count);

        // Load each module through the player and enumerate its samples: catches
        // an importer that produced a resource the runtime cannot use.
        var player = new TrackerPlayer { Name = "TrackProbe", BufferLength = 0.05f };
        AddChild(player);

        foreach (var track in tracks)
        {
            bool loaded = player.Load(track.Song);
            int instruments = player.GetInstruments().Count;
            int counts = player.GetInstrumentPlayCounts().Count;
            Check($"track '{track.Title}' loads with instruments",
                loaded && instruments > 0 && counts == instruments);

            Check($"track '{track.Title}' has a timeline",
                track.Song.TimelineBuckets > 0 &&
                track.Song.TimelineTotalRows > 0 &&
                track.Song.TimelineRowSeconds > 0f &&
                track.Song.FirstPlaySeconds.Length > 1 &&
                track.Song.InstrumentBuckets.Length ==
                track.Song.FirstPlaySeconds.Length * track.Song.TimelineBuckets);

            float earliest = float.MaxValue;
            int earliestIndex = -1;
            for (int i = 1; i < track.Song.FirstPlaySeconds.Length; i++)
            {
                float first = track.Song.FirstPlaySeconds[i];
                if (first < 0f || first >= earliest) continue;
                earliest = first;
                earliestIndex = i;
            }

            Check($"track '{track.Title}' has an audible first note", earliestIndex > 0);
            Check($"track '{track.Title}' first note is inside the song",
                earliest <= (float)track.Song.LengthSeconds + 0.01f);
            GD.Print($"    timeline: {track.Song.TimelineTotalRows} rows, " +
                     $"{track.Song.TimelineRowSeconds:F3}s/row, first {earliest:F1}s");

            if (track.Path.EndsWith("2nd_pm.s3m", StringComparison.OrdinalIgnoreCase))
            {
                Check("2nd_pm plays past S3M skip markers", track.Song.LengthSeconds > 60.0);
                Check("2nd_pm timeline spans the full order list", track.Song.TimelineTotalRows > 1000);
            }

            var ranked = new List<(string Name, int Plays)>();
            foreach (var entry in player.GetInstrumentPlayCounts())
                ranked.Add((entry["name"].AsString(), entry["count"].AsInt32()));
            ranked.Sort(static (a, b) => b.Plays.CompareTo(a.Plays));

            var top = new List<string>();
            for (int i = 0; i < ranked.Count && i < 6; i++)
            {
                string name = string.IsNullOrWhiteSpace(ranked[i].Name) ? "?" : ranked[i].Name.Trim();
                top.Add($"{name}({ranked[i].Plays})");
            }
            GD.Print($"    top plays: {string.Join(", ", top)}");
        }

        player.QueueFree();

        if (tracks.Count == 0) return;

        RunConfig.SetLoadout(tracks[0].Path, new[]
        {
            new LoadoutSlotConfig { Weapon = WeaponKind.Laser, InstrumentIndex = 3, InstrumentName = "lead" },
        });

        Check("run config stores a loadout",
            RunConfig.HasCustomLoadout && RunConfig.Loadout.Count == 1);
        Check("run config stores the track path", RunConfig.TrackPath == tracks[0].Path);

        RunConfig.ClearLoadout();
        Check("run config clears the loadout", !RunConfig.HasCustomLoadout);
    }

    private void TestInstrumentNaming()
    {
        Check("credit text is rejected", InstrumentNaming.IsCreditName("(dreyfuss records, france)"));
        Check("credit byline is rejected", InstrumentNaming.IsCreditName("by godbrain/northstar"));
        Check("zip-city text is rejected", InstrumentNaming.IsCreditName("17491 Greifswald"));
        Check("two-word text is rejected", InstrumentNaming.IsCreditName("mahoney and kaktus"));
        Check("musical two-word name is kept", !InstrumentNaming.IsCreditName("bass drum"));
        Check("blank names are usable", !InstrumentNaming.IsCreditName(""));
        Check("sample.xxx names are usable", !InstrumentNaming.IsCreditName("bdrum.015"));
    }

    private void TestTrackTimelineCoverage()
    {
        var song = new TrackerSong { TimelineBuckets = 4 };
        song.InstrumentBuckets = new int[3 * 4];
        song.InstrumentBuckets[1 * 4 + 0] = 2;
        song.InstrumentBuckets[2 * 4 + 1] = 1;

        Check("coverage combines instruments",
            Math.Abs(TrackTimeline.Coverage(song, new[] { 1, 2 }) - 0.5f) < 0.001f);
        Check("coverage of a single instrument",
            Math.Abs(TrackTimeline.Coverage(song, new[] { 1 }) - 0.25f) < 0.001f);
        Check("coverage with nothing bound",
            Math.Abs(TrackTimeline.Coverage(song, Array.Empty<int>())) < 0.001f);
        Check("timeline clock formats minutes", TrackTimeline.Clock(65f) == "1:05");
        Check("timeline clock handles never-played", TrackTimeline.Clock(-1f) == "—");
    }

    private void TestNoteSchedule()
    {
        var schedule = new TrackerNoteSchedule(new[]
        {
            Array.Empty<float>(),
            new[] { 1f, 3f, 7f },
        }, 8.0);

        Check("next note after the start",
            Math.Abs(schedule.NextIn(1, 0.0) - 1.0) < 0.001);
        Check("next note skips the current hit",
            Math.Abs(schedule.NextIn(1, 1.0) - 2.0) < 0.001);
        Check("next note wraps at the end",
            Math.Abs(schedule.NextIn(1, 7.5) - 1.5) < 0.001);
        Check("instrument with no notes returns minus one", schedule.NextIn(2, 0.0) < 0.0);

        TrackerSong? song = TrackerSong.FromFile("res://assets/music/CRONOLOG.S3M");
        TrackerNoteSchedule? built = song is null ? null : TrackerNoteSchedule.Build(song);
        Check("note schedule builds from a module", built is not null);

        if (built is not null)
        {
            bool any = false;
            for (int instrument = 1; instrument <= song!.SampleCount; instrument++)
            {
                if (built.NextIn(instrument, 0.0) >= 0.0)
                {
                    any = true;
                    break;
                }
            }
            Check("built schedule has notes", any);
        }
    }

    private void TestInstrumentSwitch()
    {
        // 8 s, four 2 s buckets: A plays in 0–2 s, B in 4–6 s.
        var song = new TrackerSong
        {
            TimelineBuckets = 4,
            LengthSeconds = 8.0,
        };
        song.InstrumentBuckets = new int[3 * 4];
        song.InstrumentBuckets[1 * 4 + 0] = 3;
        song.InstrumentBuckets[2 * 4 + 2] = 2;

        Check("window sees a note on the active instrument",
            TrackTimeline.HasNotesInWindow(song, 1, 0.5, 2.0));
        Check("window is empty after the active instrument stops",
            !TrackTimeline.HasNotesInWindow(song, 1, 2.5, 2.0));
        Check("window wraps around the loop point",
            TrackTimeline.HasNotesInWindow(song, 1, 6.5, 2.0));

        Check("switch waits while the active instrument plays",
            !InstrumentSwitch.ShouldSwitch(song, 1, 2, 0.5));
        Check("switch happens before the active instrument goes quiet",
            InstrumentSwitch.ShouldSwitch(song, 1, 2, 2.5));
        Check("switch stays on the alternate while it plays",
            !InstrumentSwitch.ShouldSwitch(song, 2, 1, 4.5));
        Check("switch returns to the primary after wrapping",
            InstrumentSwitch.ShouldSwitch(song, 2, 1, 6.5));
        Check("no switch without an alternate",
            !InstrumentSwitch.ShouldSwitch(song, 1, 0, 2.5));
        Check("no switch when both instruments are silent",
            !InstrumentSwitch.ShouldSwitch(song, 1, 3, 2.5));
    }

    private void TestControlBindings()
    {
        ControlBindings.ResetDefaults();
        Check("controls default to WASD",
            ControlBindings.Get(ControlAction.Thrust) == Key.W &&
            ControlBindings.Get(ControlAction.TurnRight) == Key.D);

        ControlBindings.Assign(ControlAction.Loadout, Key.B);
        Check("rebinding a used key swaps the other action",
            ControlBindings.Get(ControlAction.Loadout) == Key.B &&
            ControlBindings.Get(ControlAction.Bot) == Key.R);
        Check("control labels stay compact", ControlBindings.Display(Key.Escape) == "Esc");

        var config = new ConfigFile();
        ControlBindings.Save(config);
        ControlBindings.ResetDefaults();
        ControlBindings.Load(config);
        Check("control bindings survive a settings round-trip",
            ControlBindings.Get(ControlAction.Loadout) == Key.B);

        ControlBindings.ResetDefaults();
        Check("reset restores the default bindings",
            ControlBindings.Get(ControlAction.Loadout) == Key.R &&
            ControlBindings.Get(ControlAction.Bot) == Key.B);
    }

    private void TestLocalization()
    {
        Loc.Load();

        var english = Loc.Keys("en");
        var russian = Loc.Keys("ru");
        Check("en table is populated", english.Count > 40);
        Check("ru table is populated", russian.Count > 40);

        var enSet = new HashSet<string>(english);
        var ruSet = new HashSet<string>(russian);
        bool missingRu = false;
        bool missingEn = false;
        foreach (string key in enSet)
            if (!ruSet.Contains(key)) missingRu = true;
        foreach (string key in ruSet)
            if (!enSet.Contains(key)) missingEn = true;

        Check("ru covers every en key", !missingRu);
        Check("en covers every ru key", !missingEn);

        bool empty = false;
        foreach (string language in new[] { "en", "ru" })
        {
            foreach (string key in Loc.Keys(language))
            {
                if (Loc.TryGet(language, key, out string value) && string.IsNullOrWhiteSpace(value))
                    empty = true;
            }
        }
        Check("no empty translations", !empty);

        Loc.SetLanguage("en");
        string enPlay = Loc.T("menu.play");
        Loc.SetLanguage("ru");
        string ruPlay = Loc.T("menu.play");
        Check("language switches at runtime", enPlay == "Play" && ruPlay == "Играть");

        Loc.SetLanguage("en");
    }

    private void TestCameraFollow()
    {
        Vector2 lookahead = CameraFollow.Target(Vector2.Zero, new Vector2(2000f, 0f));
        Check("camera lookahead is capped", lookahead.Length() <= CameraFollow.MaxLookahead + 0.01f);

        Vector2 step = CameraFollow.Step(Vector2.Zero, new Vector2(100f, 0f), 1f / 60f);
        Check("camera eases toward the ship", step.X > 0f && step.X < 100f);

        Vector2 snap = CameraFollow.Step(Vector2.Zero, new Vector2(2000f, 0f), 1f / 60f);
        Check("camera snaps after a teleport", snap.X == 2000f && snap.Y == 0f);
    }

    private void TestRunProgress()
    {
        var progress = new RunProgress();
        Check("xp cost starts at 13", progress.XpToNext == 13);
        Check("no level below threshold", progress.AddXp(12) == 0 && progress.Level == 1);
        Check("level up at threshold", progress.AddXp(1) == 1 && progress.Level == 2 && progress.Xp == 0);
        Check("xp cost grows with level", progress.XpToNext > 13);
        Check("large orb can grant multiple levels", progress.AddXp(1000) > 1);

        var slots = new RunProgress();
        Check("first hardpoint unlock", slots.TryUnlockSlot() && slots.SlotsUnlocked == 3);
        Check("second hardpoint unlock", slots.TryUnlockSlot() && slots.SlotsUnlocked == 4);
        Check("third hardpoint unlock", slots.TryUnlockSlot() && slots.SlotsUnlocked == 5);
        Check("hardpoints cap at five", !slots.TryUnlockSlot());
    }

    private void TestPickups()
    {
        var pickups = new PickupSystem();
        var random = new Random(7);

        pickups.Spawn(new Vector2(80f, 0f), 3, random);
        int collected = 0;
        for (int i = 0; i < 120; i++)
            pickups.Step(1.0 / 60.0, Vector2.Zero, 200f, value => collected += value);
        Check("orb inside the magnet is collected", collected == 3);

        pickups.Reset();
        collected = 0;
        pickups.Spawn(new Vector2(400f, 0f), 5, random);
        for (int i = 0; i < 60; i++)
            pickups.Step(1.0 / 60.0, Vector2.Zero, 100f, value => collected += value);
        Check("orb outside the magnet stays", collected == 0 && pickups.ActiveCount == 1);
    }

    private void TestUpgradePool()
    {
        var slot = new WeaponSlot
        {
            Weapon = WeaponLibrary.Create(WeaponKind.MachineGun),
            Instrument = 2,
            InstrumentName = "hat",
        };
        var slots = new List<WeaponSlot> { slot };
        var ship = new ShipController();
        var progress = new RunProgress();
        var pool = new UpgradePool();

        var options = pool.Draw(6, slots, progress, ship, new Random(1));
        Check("upgrade pool offers cards", options.Count >= 3);

        var ids = new HashSet<string>();
        bool distinct = true;
        foreach (var option in options)
            if (!ids.Add(option.Id)) distinct = false;
        Check("upgrade cards are distinct", distinct);

        UpgradeOption? gun = null;
        foreach (var option in options)
            if (option.Id.StartsWith("machine_gun", StringComparison.Ordinal)) gun = option;

        Check("weapon upgrade is offered", gun is not null);

        float damage = slot.Weapon.Def.Damage;
        gun?.Apply();
        Check("weapon upgrade raises damage and tier",
            slot.Weapon.Def.Damage > damage && slot.Weapon.Tier == 2);

        for (int i = 0; i < 4; i++) gun?.Apply();
        Check("weapon tier caps", slot.Weapon.Tier == UpgradePool.MaxTier);

        var capped = pool.Draw(8, slots, progress, ship, new Random(2));
        bool offersGun = false;
        foreach (var option in capped)
            if (option.Id.StartsWith("machine_gun", StringComparison.Ordinal)) offersGun = true;
        Check("max-tier weapon is not offered", !offersGun);
    }

    private static int CountHostileBolts(ProjectileSystem projectiles)
    {
        int count = 0;
        foreach (var bolt in projectiles.Bolts)
            if (bolt.Active && bolt.Hostile) count++;
        return count;
    }

    // ----------------------------------------------------------------- helpers

    private static WeaponContext MakeContext(CollisionWorld world, ProjectileSystem projectiles,
        Func<int, bool>? audible = null)
    {
        return new WeaponContext
        {
            World = world,
            Projectiles = projectiles,
            Muzzle = Vector2.Zero,
            Aim = Vector2.Right,
            Now = 0.0,
            IsInstrumentAudible = audible,
        };
    }

    private static int CountActiveBolts(ProjectileSystem projectiles)
    {
        int count = 0;
        foreach (var bolt in projectiles.Bolts)
            if (bolt.Active) count++;
        return count;
    }

    private static int CountMissiles(ProjectileSystem projectiles)
    {
        int count = 0;
        foreach (var missile in projectiles.Missiles)
            if (missile.Active) count++;
        return count;
    }

    private static NoteEvent Note(string name, int rowSeq, int instrument = 2, long arrival = 0)
    {
        return new NoteEvent(
            InstrumentIndex: instrument,
            InstrumentName: name,
            Channel: 0,
            NoteNumber: 60,
            NoteName: "C-5",
            Volume: 64,
            Looping: false,
            Duration: 0.1f,
            Row: rowSeq % 64,
            Order: 0,
            Pattern: 0,
            RowSeq: rowSeq,
            ArrivalUsec: arrival);
    }

    private void TestManagedTrackerEngine()
    {
        var tracks = TrackLibrary.Discover();
        if (tracks.Count == 0)
        {
            Check("managed engine has a track to render", false);
            return;
        }

        var module = Rosinante.Tracker.Loaders.TrackerLoader.Load(tracks[0].Song.Data);
        using var engine = new Rosinante.Tracker.LibOpenMPTEngine(module, tracks[0].Song.Data, 22050);
        engine.SetRepeat(false);

        int rows = 0;
        engine.RowStarted += (_, _, _) => rows++;

        var buffer = new float[22050 * 2];
        int read = engine.Read(buffer);
        float peak = 0f;
        for (int i = 0; i < read * 2; i++)
            peak = Math.Max(peak, Math.Abs(buffer[i]));

        Check("managed engine renders non-silent audio", read > 0 && peak > 0.001f);
        Check("managed engine reports row events", rows > 0);
        Check("managed engine reports metadata",
            module.ChannelCount > 0 && module.Samples.Count > 0 && engine.DurationSeconds > 0);

        int active = 0;
        for (int channel = 0; channel < module.ChannelCount; channel++)
        {
            if (engine.TryGetChannelState(channel, out var state) &&
                state.Active && state.SampleNumber > 0)
                active++;
        }
        Check("managed engine exposes channel state", active > 0);
    }

    private void Check(string label, bool condition)
    {
        if (condition)
        {
            _passed++;
            GD.Print($"  PASS  {label}");
        }
        else
        {
            _failed++;
            GD.PrintErr($"  FAIL  {label}");
        }
    }
}
