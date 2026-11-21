using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core.Music;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;
using Rosinante.Enemies;
using Rosinante.Fx;
using Rosinante.Hazards;
using Rosinante.Player;
using Rosinante.UI;
using Rosinante.Weapons;
using SharpModGodot;

namespace Rosinante.Core;

/// <summary>
/// M3 playground: the run loop. Music drives the weapons, the spawn director
/// reads music intensity, asteroids split, and every solid contact has a rule.
/// </summary>
public partial class Playground : Node2D
{
    private sealed class Slot
    {
        public required WeaponRuntime Weapon;
        public int Instrument;
        public string InstrumentName = "";
    }

    private static readonly (string Name, (WeaponKind Kind, string Instrument)[] Slots)[] Presets =
    {
        ("Gunboat", new[] { (WeaponKind.MachineGun, "hat"), (WeaponKind.Torpedo, "bass") }),
        ("Beam", new[] { (WeaponKind.Laser, "lead"), (WeaponKind.MachineGun, "hat") }),
        ("All three", new[] { (WeaponKind.MachineGun, "hat"), (WeaponKind.Laser, "pad"), (WeaponKind.Torpedo, "bass") }),
    };

    private readonly List<(int Index, string Name)> _instruments = new();
    private readonly List<Slot> _slots = new();
    private readonly NoteFilter _filter = new();
    private readonly FiringScheduler _scheduler = new();
    private readonly MusicClock _clock = new();
    private readonly WeaponContext _ctx = new();

    private SharpModPlayer _player = null!;
    private SharpModNoteSource _source = null!;
    private LatencyProbe _probe = null!;
    private CollisionWorld _world = null!;
    private ProjectileSystem _projectiles = null!;
    private ShipController _ship = null!;
    private SpawnDirector _director = null!;
    private AsteroidField _field = null!;
    private Starfield _starfield = null!;
    private Camera2D _camera = null!;
    private BattleView _view = null!;
    private DebugOverlay _overlay = null!;
    private CalibrationOverlay _calibration = null!;
    private Action<NoteEvent> _drainAction = null!;
    private int[] _audible = Array.Empty<int>();

    private bool _ready;
    private int _preset;
    private bool _calibrationMode;
    private ArcadeBody? _aimTarget;
    private double _now;
    private double _overlayTimer;
    private double _rateTimer;
    private double _runtime;
    private double _statTimer;
    private double _autoQuitSeconds = -1.0;
    private int _notesThisSecond;
    private int _firesThisSecond;
    private int _noteRate;
    private int _fireRate;
    private long _notesSeen;
    private float _muzzleFlash;

    private string LoadoutName => _preset >= 0 ? Presets[_preset].Name : "custom";

    public override void _Ready()
    {
        GameSettings.Load();

        _starfield = new Starfield { Name = "Starfield" };
        AddChild(_starfield);

        _camera = new Camera2D
        {
            Name = "Camera",
            Position = Vector2.Zero,
            ProcessCallback = Camera2D.Camera2DProcessCallback.Physics,
        };
        AddChild(_camera);

        var song = GD.Load<SharpModSong>(RunConfig.TrackPath) ?? SharpModSong.FromFile(RunConfig.TrackPath);
        if (song is null)
        {
            GD.PushError($"M4: could not load '{RunConfig.TrackPath}'. Run tools/make_test_mod.ps1.");
            GetTree().Quit(1);
            return;
        }

        _player = new SharpModPlayer
        {
            Name = "MusicPlayer",
            Song = song,
            Loop = true,
            BufferLength = 0.08f,
        };
        AddChild(_player);
        _player.VolumeDb = Mathf.LinearToDb(Mathf.Clamp(GameSettings.MusicVolume, 0.001f, 1f));

        _world = new CollisionWorld();
        _projectiles = new ProjectileSystem();
        _ship = new ShipController();
        _world.Add(_ship.Body);

        _director = new SpawnDirector();
        _field = new AsteroidField();
        for (int i = 0; i < 5; i++) _field.Update(0.9, 0.0, 0f, Vector2.Zero, _world);

        _view = new BattleView
        {
            Name = "BattleView",
            World = _world,
            Projectiles = _projectiles,
            Ship = _ship,
            Enemies = _director.Enemies,
            Asteroids = _field.Asteroids,
        };
        AddChild(_view);

        _overlay = new DebugOverlay { Name = "DebugOverlay" };
        AddChild(_overlay);

        _calibration = new CalibrationOverlay { Name = "Calibration" };
        AddChild(_calibration);

        _ctx.World = _world;
        _ctx.Projectiles = _projectiles;
        _ctx.IsInstrumentAudible = IsInstrumentAudible;
        _ctx.Recoil = ApplyRecoil;
        _ctx.OnShot = OnDiscreteShot;
        _drainAction = OnFire;

        _world.OnImpact += OnImpact;
        _projectiles.BodyHit += OnBodyHit;

        _source = new SharpModNoteSource(_player);
        _source.NoteOn += OnNote;
        _source.RowArrived += OnRow;

        _probe = new LatencyProbe(_player)
        {
            CalibrationSeconds = GameSettings.SyncOffsetMs / 1000.0,
        };

        RefreshInstruments();
        if (!ApplyCustomLoadout()) ApplyPreset(0);

        _player.PlaySong();
        _probe.Reset();
        _scheduler.LatencySeconds = _probe.SmoothedSeconds;

        _ready = true;
        ParseArgs();
        GD.Print($"M4: '{song.ModuleTitle}' [{song.Format}] {song.Channels}ch " +
                 $"{song.LengthSeconds:F1}s, {_instruments.Count} instruments, " +
                 $"loadout '{LoadoutName}', latency {_probe.SmoothedSeconds * 1000.0:F0} ms");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_ready) return;

        float dt = (float)delta;
        _now += delta;
        _runtime += delta;

        UpdateAim();
        var (thrust, turn) = ReadControls();
        _ship.Update(delta, thrust, turn, _ship.AimDirection);
        UpdateCamera(dt);

        _scheduler.LatencySeconds = _probe.Update(delta);
        _scheduler.Drain((long)Time.GetTicksUsec(), _drainAction);

        _audible = _player.GetPlayingInstruments();
        UpdateContext();

        float intensity = (float)_clock.Intensity01;

        Arena.Apply(_world, dt);
        _director.Update(delta, _runtime, intensity, _ship.Body.Position, _world, _projectiles);
        _field.Update(delta, _runtime, intensity, _ship.Body.Position, _world);

        _projectiles.ClearBeams();
        _world.Step(dt);

        for (int i = 0; i < _slots.Count; i++) _slots[i].Weapon.Tick(delta, _ctx);

        _projectiles.Step(delta, _world);

        if (!_ship.Body.Alive || _ship.Body.Hp <= 0f) RespawnShip();

        _rateTimer += delta;
        if (_rateTimer >= 1.0)
        {
            _rateTimer -= 1.0;
            _noteRate = _notesThisSecond;
            _fireRate = _firesThisSecond;
            _notesThisSecond = 0;
            _firesThisSecond = 0;
        }

        if (_autoQuitSeconds > 0.0 && _runtime >= _autoQuitSeconds)
        {
            PrintStats();
            GetTree().Quit();
        }
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;

        _muzzleFlash = Mathf.Max(0f, _muzzleFlash - (float)delta * 8f);
        _view.MuzzleFlash = _muzzleFlash;
        _view.ShipInvulnerable = _ship.IsInvulnerable(_now);

        _overlayTimer += delta;
        if (_overlayTimer >= 0.1)
        {
            _overlayTimer = 0.0;
            RebuildOverlay();
        }

        _statTimer += delta;
        if (_statTimer >= 5.0)
        {
            _statTimer = 0.0;
            PrintStats();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_ready) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        switch (key.Keycode)
        {
            case Key.F3:
                GameSettings.ShowDebugOverlay = !GameSettings.ShowDebugOverlay;
                GameSettings.Save();
                break;
            case Key.C:
                ToggleCalibration();
                break;
            case Key.V:
                _view.DebugShapes = !_view.DebugShapes;
                break;
            case Key.R:
                Restart();
                break;
            case Key.Escape:
                GetTree().ChangeSceneToFile("res://scenes/Loadout.tscn");
                break;
            case Key.Key1:
                ApplyPreset(0);
                break;
            case Key.Key2:
                ApplyPreset(1);
                break;
            case Key.Key3:
                ApplyPreset(2);
                break;
            case Key.Left when _calibrationMode:
                AdjustOffset(-5.0);
                break;
            case Key.Right when _calibrationMode:
                AdjustOffset(5.0);
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        _source?.Detach();
    }

    private void OnRow(RowInfo info) => _clock.OnRow(info);

    private void OnNote(NoteEvent note)
    {
        _notesSeen++;
        _notesThisSecond++;

        if (!_filter.Accept(note)) return;

        bool routed = false;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].Instrument != note.InstrumentIndex) continue;
            routed = true;
            break;
        }

        if (!routed) return;
        _scheduler.Enqueue(note, (long)Time.GetTicksUsec());
    }

    private void OnFire(NoteEvent note)
    {
        _firesThisSecond++;

        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].Instrument != note.InstrumentIndex) continue;
            _slots[i].Weapon.Trigger(note, _ctx);
        }
    }

    private void ApplyRecoil(float impulse) => _ship.Recoil(impulse);

    private void OnDiscreteShot()
    {
        _muzzleFlash = 1f;
        if (_calibrationMode) _calibration.Flash();
    }

    private bool IsInstrumentAudible(int instrumentIndex) => Array.IndexOf(_audible, instrumentIndex) >= 0;

    private void UpdateContext()
    {
        _ctx.Muzzle = _ship.Muzzle;
        _ctx.Aim = _ship.AimDirection;
        _ctx.Now = _now;
        _ctx.World = _world;
        _ctx.Projectiles = _projectiles;
    }

    private void UpdateCamera(float dt)
    {
        Vector2 target = CameraFollow.Target(_ship.Body.Position, _ship.Body.TotalVelocity);
        _camera.Position = CameraFollow.Step(_camera.Position, target, dt);
        _starfield.Focus = _camera.Position;
    }

    private void SnapCamera()
    {
        _camera.Position = _ship.Body.Position;
        _starfield.Focus = _camera.Position;
    }

    private void UpdateAim()
    {
        if (Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _aimTarget = null;
            Vector2 manual = GetGlobalMousePosition() - _ship.Body.Position;
            if (manual.LengthSquared() > 1f) _ship.AimDirection = manual.Normalized();
            return;
        }

        _aimTarget = _world.FindNearest(_ship.Body.Position, 900f,
            CollisionLayer.Enemy | CollisionLayer.Asteroid);
        if (_aimTarget is null) return;

        Vector2 toTarget = _aimTarget.Position - _ship.Body.Position;
        if (toTarget.LengthSquared() > 1f) _ship.AimDirection = toTarget.Normalized();
    }

    private void OnImpact(Impact impact)
    {
        bool shipIsA = impact.A.Layer == CollisionLayer.Ship;
        bool shipIsB = impact.B.Layer == CollisionLayer.Ship;

        if (shipIsA || shipIsB)
        {
            ArcadeBody other = shipIsA ? impact.B : impact.A;
            if (other.Layer is not (CollisionLayer.Enemy or CollisionLayer.Asteroid)) return;
            if (_ship.IsInvulnerable(_now)) return;

            DamageShip(ContactRules.ShipContactDamage(other, impact.Speed));
            return;
        }

        bool aRock = impact.A.Layer == CollisionLayer.Asteroid;
        bool bRock = impact.B.Layer == CollisionLayer.Asteroid;

        if (aRock && bRock)
        {
            if (impact.Speed < 120f) return;
            impact.A.Damage(4f);
            impact.B.Damage(4f);
            return;
        }

        ArcadeBody? asteroid = null;
        ArcadeBody? enemy = null;

        if (aRock && impact.B.Layer == CollisionLayer.Enemy) { asteroid = impact.A; enemy = impact.B; }
        else if (bRock && impact.A.Layer == CollisionLayer.Enemy) { asteroid = impact.B; enemy = impact.A; }

        if (asteroid is null || enemy is null) return;
        if (impact.Speed < ContactRules.AsteroidMinDamageSpeed) return;

        // Rocks are a weapon: kite them into drones.
        enemy.Damage(ContactRules.AsteroidVsEnemyDamage);
        asteroid.Damage(ContactRules.AsteroidSelfDamage);

        if (enemy.Owner is EnemyUnit unit) unit.RegisterHit();
        if (asteroid.Owner is Asteroid rock) rock.Flash = 1f;
    }

    private void OnBodyHit(ArcadeBody body, float damage)
    {
        switch (body.Owner)
        {
            case EnemyUnit unit:
                unit.RegisterHit();
                break;
            case Asteroid rock:
                rock.Flash = 1f;
                break;
        }

        if (body.Layer == CollisionLayer.Ship) DamageShip(damage);
    }

    private void DamageShip(float amount)
    {
        if (_ship.IsInvulnerable(_now)) return;

        _ship.Body.Damage(amount);
        _ship.InvulnerableUntil = _now + 0.6;
        _view.DamageFlash = 1f;
    }

    private void RespawnShip()
    {
        _ship.Respawn(Vector2.Zero);
        _ship.InvulnerableUntil = _now + 1.5;
        _view.DamageFlash = 1f;
        SnapCamera();
    }

    private void RefreshInstruments()
    {
        _instruments.Clear();
        foreach (var entry in _player.GetInstruments())
            _instruments.Add((entry["index"].AsInt32(), entry["name"].AsString()));
    }

    private int FindInstrument(string name)
    {
        for (int i = 0; i < _instruments.Count; i++)
            if (_instruments[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return _instruments[i].Index;
        return 0;
    }

    private void ApplyPreset(int index)
    {
        if (_instruments.Count == 0) return;

        int presetIndex = Math.Clamp(index, 0, Presets.Length - 1);
        var preset = Presets[presetIndex];
        var built = new List<Slot>();

        foreach (var (kind, instrumentName) in preset.Slots)
        {
            int instrument = FindInstrument(instrumentName);
            if (instrument <= 0) continue;

            built.Add(new Slot
            {
                Weapon = WeaponLibrary.Create(kind),
                Instrument = instrument,
                InstrumentName = instrumentName,
            });
        }

        if (built.Count == 0)
        {
            GD.PushWarning($"M4: preset '{preset.Name}' cannot bind on this track; keeping the current loadout.");
            return;
        }

        _slots.Clear();
        _slots.AddRange(built);
        _preset = presetIndex;
        _filter.Reset();
        GD.Print($"M4: preset {_preset + 1} '{preset.Name}' — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
    }

    private bool ApplyCustomLoadout()
    {
        if (!RunConfig.HasCustomLoadout) return false;

        _slots.Clear();
        foreach (var entry in RunConfig.Loadout)
        {
            int instrument = ResolveInstrument(entry.InstrumentIndex, entry.InstrumentName);
            if (instrument <= 0)
            {
                GD.PushWarning($"M4: instrument '{entry.InstrumentName}' is not in this track; slot skipped.");
                continue;
            }

            _slots.Add(new Slot
            {
                Weapon = WeaponLibrary.Create(entry.Weapon),
                Instrument = instrument,
                InstrumentName = entry.InstrumentName,
            });
        }

        if (_slots.Count == 0) return false;

        _preset = -1;
        _filter.Reset();
        GD.Print("M4: custom loadout — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        return true;
    }

    private int ResolveInstrument(int preferred, string name)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == preferred) return preferred;

        foreach (var instrument in _instruments)
            if (instrument.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return instrument.Index;

        return 0;
    }

    private void ToggleCalibration()
    {
        _calibrationMode = !_calibrationMode;
        _calibration.SetActive(_calibrationMode);
        if (_calibrationMode) GameSettings.ShowDebugOverlay = true;
        RebuildOverlay();
    }

    private void AdjustOffset(double deltaMs)
    {
        GameSettings.SyncOffsetMs = Math.Clamp(GameSettings.SyncOffsetMs + deltaMs, -250.0, 250.0);
        _probe.CalibrationSeconds = GameSettings.SyncOffsetMs / 1000.0;
        GameSettings.Save();
        RebuildOverlay();
    }

    private void Restart()
    {
        _filter.Reset();
        _scheduler.Flush();
        _clock.Reset();
        _projectiles.Reset();
        _director.Reset(_world);
        _field.Reset(_world);
        for (int i = 0; i < 5; i++) _field.Update(0.9, 0.0, 0f, Vector2.Zero, _world);
        foreach (var slot in _slots) slot.Weapon.Reset();
        _ship.Respawn(Vector2.Zero);
        _ship.InvulnerableUntil = _now + 1.0;
        SnapCamera();
        _player.StopSong();
        _player.PlaySong();
        _probe.Reset();
        _scheduler.LatencySeconds = _probe.SmoothedSeconds;
    }

    private void ParseArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--autoquit=";
            if (!arg.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (double.TryParse(arg.AsSpan(prefix.Length), out double seconds))
                _autoQuitSeconds = seconds;
        }
    }

    private void PrintStats()
    {
        if (!OS.IsDebugBuild()) return;

        GD.Print($"[M3 {_runtime,5:F1}s] enemies {_director.Enemies.Count}  rocks {_field.Asteroids.Count}  " +
                 $"kills {_director.Kills}  spawn {_director.SpawnRate:F1}/s  intensity {_clock.Intensity01:F2}  " +
                 $"hp {_ship.Body.Hp:F0}  deaths {_ship.Deaths}  bolts {_projectiles.ActiveBolts}  " +
                 $"queue {_scheduler.Count}  lead {_scheduler.LastLeadMs:F0}ms  late {_scheduler.LastLateMs:F1}ms  " +
                 $"underruns {_player.UnderrunCount}  fps {Engine.GetFramesPerSecond()}");
    }

    private void RebuildOverlay()
    {
        _overlay.SetTextVisible(GameSettings.ShowDebugOverlay);
        if (!GameSettings.ShowDebugOverlay) return;

        var text = new StringBuilder(1100);
        text.AppendLine("M3 · F3 overlay · C calibrate · V hitboxes · 1-3 loadout · RMB manual aim · R restart · Esc quit");
        text.AppendLine($"Track: {_player.Song?.ModuleTitle} [{_player.Song?.Format}]  " +
                        $"row {_player.CurrentRow}/63  row ≈ {_clock.RowSeconds * 1000.0:F0} ms  " +
                        $"intensity {_clock.Intensity01:F2}");
        text.AppendLine($"Run {FormatTime(_runtime)}  enemies {_director.Enemies.Count}  rocks {_field.Asteroids.Count}  " +
                        $"kills {_director.Kills}  spawn {_director.SpawnRate:F1}/s  notes {_noteRate}/s  triggers {_fireRate}/s");
        text.AppendLine($"Loadout {(_preset >= 0 ? (_preset + 1).ToString() : "custom")}: {LoadoutName}");

        for (int i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            string extra = slot.Weapon is LaserWeapon laser
                ? $"  {(laser.Beaming ? "ON" : "off")} hits {laser.LastHitCount}"
                : $"  bank {slot.Weapon.Banked}";
            text.AppendLine($"  [{i + 1}] {slot.Weapon.Def.Id,-16} ← " +
                            $"{slot.InstrumentName} (#{slot.Instrument})  " +
                            $"fired {slot.Weapon.Fired}  dropped {slot.Weapon.Dropped}{extra}");
        }

        text.AppendLine($"Ship: hp {_ship.Body.Hp:F0}/{_ship.Body.MaxHp:F0}  deaths {_ship.Deaths}  " +
                        $"recoil {_ship.RecoilVelocity.Length():F0}  speed {_ship.Body.TotalVelocity.Length():F0}  " +
                        $"hull {Mathf.RadToDeg(_ship.Body.Heading):F0}°  aim {Mathf.RadToDeg(_ship.AimDirection.Angle()):F0}°");
        text.AppendLine($"World: bodies {_world.Bodies.Count}  impacts {_world.ImpactCount}  " +
                        $"bolts {_projectiles.ActiveBolts}  missiles {_projectiles.ActiveMissiles}");
        text.AppendLine($"Scheduler: queue {_scheduler.Count}  lead {_scheduler.LastLeadMs:F0} ms  " +
                        $"late {_scheduler.LastLateMs:F1} ms  latency {_probe.SmoothedSeconds * 1000.0:F0} ms");
        text.AppendLine($"Audio: offset {GameSettings.SyncOffsetMs:+0;-0;0} ms  underruns {_player.UnderrunCount}  " +
                        $"fps {Engine.GetFramesPerSecond()}");

        if (_calibrationMode)
        {
            text.AppendLine();
            text.AppendLine("CALIBRATION: flash = discrete shot. ←/→ offset ±5 ms until flash and sound align.");
        }

        _overlay.SetText(text.ToString());
    }

    private static string FormatTime(double seconds)
    {
        int total = (int)seconds;
        return $"{total / 60:00}:{total % 60:00}";
    }

    private static (float Thrust, float Turn) ReadControls()
    {
        float thrust = 0f;
        float turn = 0f;

        if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) thrust += 1f;
        if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) thrust -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) turn -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) turn += 1f;

        return (thrust, turn);
    }
}
