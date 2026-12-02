using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Rosinante.Core.Music;
using Rosinante.Core.Notes;
using Rosinante.Core.Physics;
using Rosinante.Enemies;
using Rosinante.Fx;
using Rosinante.Hazards;
using Rosinante.Player;
using Rosinante.Progression;
using Rosinante.UI;
using Rosinante.Weapons;
using Rosinante.TrackerGodot;

namespace Rosinante.Core;

/// <summary>
/// M6 run loop: music drives the weapons, kills drop XP, level-ups pause the sim
/// for a card pick, slots 3–4 unlock mid-run, and death ends the run.
/// </summary>
public partial class Playground : Node2D
{
    private enum RunState
    {
        Running,
        LevelUp,
        Paused,
        Dead,
    }

    private sealed class InstrumentInfo
    {
        public int Index;
        public string Name = "";
        public int Plays;
        public float FirstSeconds = -1f;

        public string Display => string.IsNullOrWhiteSpace(Name) ? $"sample {Index}" : Name.Trim();
    }

    private static readonly (string Name, (WeaponKind Kind, string Instrument)[] Slots)[] Presets =
    {
        ("Gunboat", new[] { (WeaponKind.MachineGun, "hat"), (WeaponKind.Torpedo, "bass") }),
        ("Beam", new[] { (WeaponKind.Laser, "lead"), (WeaponKind.MachineGun, "hat") }),
        ("Cannon", new[] { (WeaponKind.Cannon, "kick"), (WeaponKind.MachineGun, "hat") }),
        ("All three", new[] { (WeaponKind.MachineGun, "hat"), (WeaponKind.Laser, "pad"), (WeaponKind.Torpedo, "bass") }),
    };

    private readonly List<InstrumentInfo> _instruments = new();
    private readonly List<WeaponSlot> _slots = new();
    private readonly NoteFilter _filter = new();
    private readonly FiringScheduler _scheduler = new();
    private readonly MusicClock _clock = new();
    private readonly PickupSystem _pickups = new();
    private readonly UpgradePool _upgradePool = new();
    private readonly WeaponContext _ctx = new();

    private TrackerPlayer _player = null!;
    private TrackerSong _song = null!;
    private TrackerNoteSchedule? _noteSchedule;
    private TrackerNoteSource _source = null!;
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
    private Hud _hud = null!;
    private ModalOverlay _modal = null!;
    private SettingsOverlay _settings = null!;
    private CanvasLayer _loadoutLayer = null!;
    private LoadoutScreen? _loadoutOverlay;
    private bool _loadoutFromPause;
    private Action<NoteEvent> _drainAction = null!;

    private RunProgress _progress = new();
    private RunState _state = RunState.Running;
    private IReadOnlyList<UpgradeOption> _currentOptions = Array.Empty<UpgradeOption>();
    private int _pendingLevelUps;
    private Random _random = new(20261121);
    private int[] _audible = Array.Empty<int>();

    private bool _ready;
    private int _preset;
    private bool _calibrationMode;
    private ArcadeBody? _aimTarget;
    private bool _manualAim;
    private readonly Vector2[] _slotAim = new Vector2[Hardpoints.Count];
    private readonly ArcadeBody?[] _slotTarget = new ArcadeBody?[Hardpoints.Count];
    private readonly double[] _slotTargetUntil = new double[Hardpoints.Count];
    private readonly List<ArcadeBody> _aimBuffer = new(8);
    private readonly Random _aimRandom = new(20261122);
    private const double TargetHoldSeconds = 1.2;
    private double _now;
    private double _runTime;
    private double _overlayTimer;
    private double _rateTimer;
    private double _runtime;
    private double _statTimer;
    private double _autoQuitSeconds = -1.0;
    private bool _autoPick;
    private double _autoPickTimer;
    private bool _smokeLoadout;
    private bool _pauseDemo;
    private bool _settingsDemo;
    private bool _controlsDemo;
    private bool _levelUpDemo;
    private bool _lowHullDemo;
    private bool _smokeLoadoutOpened;
    private double _smokeLoadoutTimer;
    private int _smokeLevel;
    private double _smokeRunTime;
    private double _smokePosition;
    private int _smokeEnemies;
    private WeaponKind _smokeWeapon;
    private int _smokeInstrument;
    private int _startLevel = 1;
    private int _startPreset = -1;
    private WeaponKind[]? _demoWeapons;
    private int _xpMultiplier = 1;
    private int _stress;
    private double _stressBoltTimer;
    private bool _autopilot;
    private long _simUsec;
    private long _simFrames;
    private int _notesThisSecond;
    private int _firesThisSecond;
    private int _noteRate;
    private int _fireRate;
    private long _notesSeen;
    private readonly float[] _hardpointFlash = new float[Hardpoints.Count];
    private readonly double[] _slotSwitchAt = new double[Hardpoints.Count];
    private double _switchTimer;

    private string LoadoutName => _preset >= 0 ? Presets[_preset].Name : "custom";

    public override void _Ready()
    {
        EngineChoice.ConfigureFromCommandLine();
        GameSettings.Load();
        Loc.Load();
        Loc.SetLanguage(GameSettings.Language);

        _starfield = new Starfield { Name = "Starfield" };
        AddChild(_starfield);

        _camera = new Camera2D
        {
            Name = "Camera",
            Position = Vector2.Zero,
            ProcessCallback = Camera2D.Camera2DProcessCallback.Physics,
        };
        AddChild(_camera);

        var song = RunConfig.TrackPath.StartsWith("res://", StringComparison.Ordinal)
            ? GD.Load<TrackerSong>(RunConfig.TrackPath)
            : null;
        song ??= TrackerSong.FromFile(RunConfig.TrackPath);
        if (song is null)
        {
            GD.PushError($"M6: could not load '{RunConfig.TrackPath}'. Run tools/make_test_mod.ps1.");
            GetTree().Quit(1);
            return;
        }
        _song = song;
        _noteSchedule = TrackerNoteSchedule.Build(song);

        _player = new TrackerPlayer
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
            Pickups = _pickups,
        };
        AddChild(_view);

        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _hud.LevelUpPressed += TryOpenLevelUp;
        _hud.LoadoutPressed += () => OpenLoadoutOverlay(fromPause: _state == RunState.Paused);

        _overlay = new DebugOverlay { Name = "DebugOverlay" };
        AddChild(_overlay);

        _calibration = new CalibrationOverlay { Name = "Calibration" };
        AddChild(_calibration);

        _modal = new ModalOverlay { Name = "Modal" };
        AddChild(_modal);

        _settings = new SettingsOverlay { Name = "Settings" };
        AddChild(_settings);
        _settings.Closed += () =>
        {
            if (_state == RunState.Paused) ShowPauseModal();
        };

        _loadoutLayer = new CanvasLayer { Name = "LoadoutOverlay", Layer = 20, Visible = false };
        AddChild(_loadoutLayer);

        _ctx.World = _world;
        _ctx.Projectiles = _projectiles;
        _ctx.IsInstrumentAudible = IsInstrumentAudible;
        _ctx.Recoil = ApplyRecoil;
        _ctx.OnShot = OnDiscreteShot;
        _drainAction = OnFire;

        _world.OnImpact += OnImpact;
        _projectiles.BodyHit += OnBodyHit;

        _director.EnemyKilled += enemy =>
            _pickups.Spawn(enemy.Body.Position, Math.Max(1, enemy.Xp), _random);
        _field.AsteroidDestroyed += rock =>
            _pickups.Spawn(rock.Body.Position, rock.Size + 1, _random);

        _source = new TrackerNoteSource(_player);
        _source.NoteOn += OnNote;
        _source.RowArrived += OnRow;

        _probe = new LatencyProbe(_player)
        {
            CalibrationSeconds = GameSettings.SyncOffsetMs / 1000.0,
        };

        RefreshInstruments();
        if (!ApplyCustomLoadout())
        {
            if (!ApplyPreset(0)) ApplyFallbackLoadout();
        }
        _progress.SyncSlots(_slots.Count);
        _player.PlaySong();
        _probe.Reset();
        _scheduler.LatencySeconds = _probe.SmoothedSeconds;

        Array.Fill(_slotSwitchAt, double.NegativeInfinity);
        _ready = true;
        ParseArgs();
        if (_startPreset >= 0) ApplyPreset(_startPreset);
        if (_demoWeapons is not null) ApplyDemoWeapons();
        if (_startLevel > 1) _progress.DebugSetLevel(_startLevel);
        ApplyStress();
        UpdateHud();
        if (_pauseDemo) PauseGame();
        if (_settingsDemo) _settings.ShowPanel();
        if (_controlsDemo) _settings.OpenControls();
        if (_lowHullDemo)
        {
            _ship.Body.Hp = Mathf.Max(1f, _ship.Body.MaxHp * 0.18f);
            _view.DamageFlash = 0.7f;
        }
        if (_levelUpDemo)
        {
            _pendingLevelUps = 1;
            TryOpenLevelUp();
        }
        GD.Print($"M6: '{song.ModuleTitle}' [{song.Format}] {song.Channels}ch " +
                 $"{song.LengthSeconds:F1}s, {_instruments.Count} instruments, " +
                 $"loadout '{LoadoutName}' ({_slots.Count} slots), " +
                 $"latency {_probe.SmoothedSeconds * 1000.0:F0} ms");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_ready || _state != RunState.Running) return;

        long simStart = (long)Time.GetTicksUsec();
        float dt = (float)delta;
        _now += delta;
        _runTime += delta;

        UpdateInstrumentSwitch(delta);
        UpdateAim();
        var (thrust, turn) = _autopilot ? AutopilotControls() : ReadControls();
        _ship.Update(delta, thrust, turn, _ship.AimDirection);
        UpdateCamera(dt);

        _scheduler.LatencySeconds = _probe.Update(delta);
        _scheduler.Drain((long)Time.GetTicksUsec(), _drainAction);

        _audible = _player.GetPlayingInstruments();
        UpdateContext();

        float intensity = (float)_clock.Intensity01;

        Arena.Apply(_world, dt);
        _director.Update(delta, _runTime, intensity, _ship.Body.Position, _world, _projectiles);
        _field.Update(delta, _runTime, intensity, _ship.Body.Position, _world);

        _projectiles.ClearBeams();
        _world.Step(dt);

        for (int i = 0; i < _slots.Count; i++)
        {
            ConfigureSlotContext(i);
            _slots[i].Weapon.Tick(delta, _ctx);
        }

        PumpStressBolts(delta);
        _projectiles.Step(delta, _world);

        _pickups.Step(delta, _ship.Body.Position, _progress.MagnetRadius, OnOrbCollected);

        if (_state != RunState.Running) return;

        if (!_ship.Body.Alive || _ship.Body.Hp <= 0f)
        {
            EndRun();
            AccountSim(simStart);
            return;
        }

        _rateTimer += delta;
        if (_rateTimer >= 1.0)
        {
            _rateTimer -= 1.0;
            _noteRate = _notesThisSecond;
            _fireRate = _firesThisSecond;
            _notesThisSecond = 0;
            _firesThisSecond = 0;
        }

        AccountSim(simStart);
    }

    private void AccountSim(long startUsec)
    {
        _simUsec += (long)Time.GetTicksUsec() - startUsec;
        _simFrames++;
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;

        _runtime += delta;
        _hud.UpdateWeapons(_slots, delta, _now, _player.PlaybackSeconds, _noteSchedule);
        for (int i = 0; i < _hardpointFlash.Length; i++)
            _hardpointFlash[i] = Mathf.Max(0f, _hardpointFlash[i] - (float)delta * 8f);
        _view.HardpointFlashes = _hardpointFlash;
        _view.HardpointAims = _slotAim;
        _view.HardpointCount = _slots.Count;
        _view.ShipInvulnerable = _ship.IsInvulnerable(_now);
        _view.ViewCenter = _camera.Position;
        _view.Now = _now;

        _overlayTimer += delta;
        if (_overlayTimer >= 0.1)
        {
            _overlayTimer = 0.0;
            RebuildOverlay();
            UpdateHud();
        }

        _statTimer += delta;
        if (_statTimer >= 5.0)
        {
            _statTimer = 0.0;
            PrintStats();
        }

        if (_autoPick && _state == RunState.Running && _pendingLevelUps > 0)
            TryOpenLevelUp();

        if (_autoPick && _state == RunState.LevelUp)
        {
            _autoPickTimer += delta;
            if (_autoPickTimer >= 0.25)
            {
                _autoPickTimer = 0.0;
                ChooseUpgrade(0);
            }
        }
        else
        {
            _autoPickTimer = 0.0;
        }

        if (_autoQuitSeconds > 0.0 && _runtime >= _autoQuitSeconds)
        {
            PrintStats();
            GetTree().Quit();
        }

        if (_smokeLoadout)
            TickSmokeLoadout(delta);
    }

    private void TickSmokeLoadout(double delta)
    {
        if (!_smokeLoadoutOpened)
        {
            _smokeLevel = _progress.Level;
            _smokeRunTime = _runTime;
            _smokePosition = _player.PlaybackSeconds;
            _smokeEnemies = _director.Enemies.Count;
            if (_slots.Count > 0)
            {
                _smokeWeapon = _slots[0].Weapon.Def.Kind;
                _smokeInstrument = _slots[0].Instrument;
            }
            OpenLoadoutOverlay(fromPause: false);
            _smokeLoadoutOpened = true;
            return;
        }

        _smokeLoadoutTimer += delta;
        if (_smokeLoadoutTimer >= 0.2 && _loadoutOverlay is not null)
        {
            _loadoutOverlay.SmokeApplyVariant();
            return;
        }

        if (_smokeLoadoutTimer < 0.5) return;

        bool bindingApplied = _slots.Count == 0
            || (_slots[0].Weapon.Def.Kind != _smokeWeapon
                || _slots[0].Instrument != _smokeInstrument);
        bool configApplied = RunConfig.HasCustomLoadout
            && RunConfig.Loadout.Count == _slots.Count
            && !string.IsNullOrEmpty(RunConfig.TrackPath);
        bool preserved = _smokeLevel == _progress.Level
            && Math.Abs(_smokeRunTime - _runTime) < 1.0
            && Math.Abs(_smokePosition - _player.PlaybackSeconds) < 0.6
            && _state == RunState.Running
            && _loadoutOverlay is null
            && bindingApplied
            && configApplied;
        GD.Print($"Loadout in-run smoke: level {_progress.Level}/{_smokeLevel}, " +
                 $"run {_runTime:F2}/{_smokeRunTime:F2}, music {_player.PlaybackSeconds:F2}/{_smokePosition:F2}, " +
                 $"enemies {_director.Enemies.Count}/{_smokeEnemies}, state {_state}, " +
                 $"slot0 {_slots[0].Weapon.Def.Kind}<-{_slots[0].InstrumentName} " +
                 $"was {_smokeWeapon}<-{_smokeInstrument}, config={configApplied}, preserved={preserved}");
        _smokeLoadout = false;
        GetTree().Quit(preserved ? 0 : 1);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_ready) return;
        if (_loadoutOverlay is not null) return;
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

        if (_settings.IsShown)
        {
            if (key.Keycode == Key.Escape ||
                ControlBindings.Matches(key, ControlAction.Pause))
            {
                _settings.HidePanel();
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (ControlBindings.Matches(key, ControlAction.Pause))
        {
            if (_state == RunState.Running) PauseGame();
            else if (_state == RunState.Paused) ResumeGame();
            else return;
        }
        else if (ControlBindings.Matches(key, ControlAction.Loadout))
        {
            if (_state == RunState.Running) OpenLoadoutOverlay(fromPause: false);
            else if (_state == RunState.Paused) OpenLoadoutOverlay(fromPause: true);
        }
        else if (ControlBindings.Matches(key, ControlAction.DebugOverlay))
        {
            GameSettings.ShowDebugOverlay = !GameSettings.ShowDebugOverlay;
            GameSettings.Save();
        }
        else if (ControlBindings.Matches(key, ControlAction.Calibration))
        {
            ToggleCalibration();
        }
        else if (ControlBindings.Matches(key, ControlAction.Hitboxes))
        {
            _view.DebugShapes = !_view.DebugShapes;
        }
        else if (ControlBindings.Matches(key, ControlAction.Bot))
        {
            _autopilot = !_autopilot;
            _autoPick = _autopilot;
        }
        else if (ControlBindings.Matches(key, ControlAction.LevelUp))
        {
            TryOpenLevelUp();
        }
        else
        {
            switch (key.Keycode)
            {
                case Key.Key1:
                    HandleNumberKey(0);
                    break;
                case Key.Key2:
                    HandleNumberKey(1);
                    break;
                case Key.Key3:
                    HandleNumberKey(2);
                    break;
                case Key.Left when _calibrationMode && _state == RunState.Running:
                    AdjustOffset(-5.0);
                    break;
                case Key.Right when _calibrationMode && _state == RunState.Running:
                    AdjustOffset(5.0);
                    break;
                default:
                    return;
            }
        }

        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        _source?.Detach();
    }

    private void HandleNumberKey(int index)
    {
        if (_state == RunState.LevelUp)
        {
            ChooseUpgrade(index);
            return;
        }

        if (_state == RunState.Running) ApplyPreset(index);
    }

    // ---------------------------------------------------------------- pipeline

    private void OnRow(RowInfo info) => _clock.OnRow(info);

    private void OnNote(NoteEvent note)
    {
        _notesSeen++;
        _notesThisSecond++;

        if (!_filter.Accept(note)) return;

        bool routed = false;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (!_slots[i].Uses(note.InstrumentIndex)) continue;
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
            // Alternate notes are queued too, but only the active binding fires.
            if (_slots[i].Active != note.InstrumentIndex) continue;
            ConfigureSlotContext(i, pickTarget: true);
            _slots[i].Weapon.Trigger(note, _ctx);
        }
    }

    private void ApplyRecoil(float impulse) => _ship.Recoil(impulse);

    private void OnDiscreteShot(int hardpoint)
    {
        if ((uint)hardpoint < (uint)_hardpointFlash.Length)
            _hardpointFlash[hardpoint] = 1f;
        if (_calibrationMode) _calibration.Flash();
    }

    private bool IsInstrumentAudible(int instrumentIndex) => Array.IndexOf(_audible, instrumentIndex) >= 0;

    /// <summary>
    /// Moves each dual-bound slot to whichever instrument has notes in the next
    /// two seconds. Runs at 10 Hz; the song timeline is coarse (~0.24 s buckets),
    /// which is plenty for a hand-over that only happens at silence boundaries.
    /// </summary>
    private void UpdateInstrumentSwitch(double delta)
    {
        _switchTimer += delta;
        if (_switchTimer < 0.1) return;
        _switchTimer = 0.0;
        if (_slots.Count == 0) return;

        double songTime = _player.PlaybackSeconds;
        for (int i = 0; i < _slots.Count && i < _slotSwitchAt.Length; i++)
        {
            WeaponSlot slot = _slots[i];
            if (slot.Instrument <= 0)
            {
                slot.ActiveInstrument = 0;
                continue;
            }

            if (!slot.HasAlternate)
            {
                slot.ActiveInstrument = slot.Instrument;
                continue;
            }

            int active = slot.Active;
            int alternate = active == slot.Instrument ? slot.Instrument2 : slot.Instrument;
            if (!InstrumentSwitch.ShouldSwitch(_song, active, alternate, songTime))
                continue;
            if (_now - _slotSwitchAt[i] < InstrumentSwitch.MinDwellSeconds)
                continue;

            slot.ActiveInstrument = alternate;
            _slotSwitchAt[i] = _now;
            if (OS.IsDebugBuild())
            {
                string name = alternate == slot.Instrument
                    ? slot.InstrumentName
                    : slot.Instrument2Name;
                GD.Print($"M6: slot {i + 1} instrument switch → {name} ({alternate})");
            }
        }
    }

    private void ConfigureSlotContext(int slot, bool pickTarget = false)
    {
        int hardpoint = Hardpoints.Clamp(slot);
        _ctx.Hardpoint = hardpoint;
        _ctx.Muzzle = _ship.HardpointMuzzle(hardpoint);

        if (_manualAim)
        {
            _slotTarget[hardpoint] = null;
            _ctx.Aim = _ship.AimDirection.LengthSquared() > 1e-6f
                ? _ship.AimDirection.Normalized()
                : Vector2.Right;
        }
        else
        {
            // Auto-aim per mount. Every mount can fire all around the hull.
            float range = _slots[slot].Weapon.Def.Range;

            if (pickTarget)
            {
                // Spread fire: each shot picks one of the five closest targets
                // instead of always the nearest one.
                _slotTarget[hardpoint] = HardpointAim.PickTarget(_world, _ctx.Muzzle,
                    range, 5, _aimBuffer, _aimRandom);
                _slotTargetUntil[hardpoint] = _now + TargetHoldSeconds;
            }

            ArcadeBody? target = _slotTarget[hardpoint];
            bool held = _now <= _slotTargetUntil[hardpoint] &&
                        HardpointAim.IsValidTarget(target, _ctx.Muzzle, range);

            if (held)
            {
                Vector2 toTarget = target!.Position - _ctx.Muzzle;
                _ctx.Aim = toTarget.LengthSquared() > 1e-6f
                    ? toTarget.Normalized()
                    : _ship.AimDirection;
            }
            else
            {
                _slotTarget[hardpoint] = null;
                _ctx.Aim = HardpointAim.Resolve(_world, _ctx.Muzzle, range,
                    _ship.AimDirection);
            }
        }

        _slotAim[hardpoint] = _ctx.Aim;
    }

    private void UpdateContext()
    {
        _ctx.Aim = _ship.AimDirection;
        _ctx.Now = _now;
        _ctx.World = _world;
        _ctx.Projectiles = _projectiles;
    }

    private void UpdateAim()
    {
        _manualAim = Input.IsMouseButtonPressed(MouseButton.Right);
        if (_manualAim)
        {
            _aimTarget = null;
            Vector2 manual = GetGlobalMousePosition() - _ship.Body.Position;
            if (manual.LengthSquared() > 1f) _ship.AimDirection = manual.Normalized();
            return;
        }

        _aimTarget = _world.FindNearest(_ship.Body.Position, 900f, CollisionLayer.Enemy)
            ?? _world.FindNearest(_ship.Body.Position, 900f, CollisionLayer.Asteroid);
        if (_aimTarget is null) return;

        Vector2 toTarget = _aimTarget.Position - _ship.Body.Position;
        if (toTarget.LengthSquared() > 1f) _ship.AimDirection = toTarget.Normalized();
    }

    private void UpdateCamera(float dt)
    {
        Vector2 target = CameraFollow.Target(_ship.Body.Position, _ship.Body.TotalVelocity);
        _camera.Position = CameraFollow.Step(_camera.Position, target, dt);
        _starfield.Focus = _camera.Position;
    }

    // ---------------------------------------------------------------- damage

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
        if (_state != RunState.Running) return;
        if (_ship.IsInvulnerable(_now)) return;

        _ship.Body.Damage(amount);
        _ship.InvulnerableUntil = _now + _ship.HitInvulnerability;
        _view.DamageFlash = 1f;
    }

    // ---------------------------------------------------------------- progression

    private void OnOrbCollected(int value)
    {
        int levels = _progress.AddXp(Math.Max(1, value * _xpMultiplier));
        if (levels <= 0) return;

        // Do not interrupt the run: the player opens the card screen when ready.
        _pendingLevelUps += levels;
        UpdateHud();
    }

    private void TryOpenLevelUp()
    {
        if (_state != RunState.Running || _pendingLevelUps <= 0) return;

        _state = RunState.LevelUp;
        _player.PauseSong();
        _scheduler.Flush();
        UpdateHud();
        ShowNextLevelUp();
    }

    private void ShowNextLevelUp()
    {
        bool unlock = (_progress.Level >= 5 && _progress.SlotsUnlocked < 3) ||
                      (_progress.Level >= 8 && _progress.SlotsUnlocked < 4) ||
                      (_progress.Level >= 12 && _progress.SlotsUnlocked < 5);

        _currentOptions = unlock
            ? BuildUnlockOptions()
            : _upgradePool.Draw(3, _slots, _progress, _ship, _random);

        Color[] accents =
        {
            RetrowaveTheme.Cyan, RetrowaveTheme.Orange, RetrowaveTheme.Teal, RetrowaveTheme.Purple,
        };
        var buttons = new (string Label, Action OnPressed, Color Accent)[_currentOptions.Count];
        for (int i = 0; i < _currentOptions.Count; i++)
        {
            int index = i;
            var option = _currentOptions[i];
            buttons[i] = (Loc.T("levelup.card", i + 1, option.Title, option.Description),
                () => ChooseUpgrade(index), accents[i % accents.Length]);
        }

        string subtitle = unlock
            ? Loc.T("levelup.hardpoint", _progress.SlotsUnlocked + 1)
            : Loc.T("levelup.choose");

        _modal.ShowModal(Loc.T("levelup.title", _progress.Level), subtitle, buttons);
    }

    private List<UpgradeOption> BuildUnlockOptions()
    {
        var options = new List<UpgradeOption>();
        int slotNumber = _progress.SlotsUnlocked + 1;
        int instrument = FindFreeInstrument();
        string instrumentName = DisplayName(instrument);

        foreach (var kind in new[]
                 {
                     WeaponKind.MachineGun, WeaponKind.Laser, WeaponKind.Torpedo,
                     WeaponKind.Cannon,
                 })
        {
            WeaponKind chosen = kind;
            options.Add(new UpgradeOption
            {
                Id = $"unlock_{kind}",
                Title = Loc.T("upgrade.unlock.title", UpgradePool.WeaponName(kind), slotNumber),
                Description = instrument > 0
                    ? Loc.T("upgrade.unlock.bound", instrumentName)
                    : Loc.T("upgrade.unlock.shared"),
                Apply = () =>
                {
                    if (instrument <= 0) return;
                    _slots.Add(new WeaponSlot
                    {
                        Weapon = WeaponLibrary.Create(chosen),
                        Instrument = instrument,
                        InstrumentName = instrumentName,
                    });
                    _progress.TryUnlockSlot();
                    GD.Print($"M6: hardpoint {slotNumber} unlocked — " +
                             $"{UpgradePool.WeaponName(chosen)} ← {instrumentName}");
                },
            });
        }

        return options;
    }

    private void ChooseUpgrade(int index)
    {
        if (_state != RunState.LevelUp) return;
        if (index < 0 || index >= _currentOptions.Count) return;

        _currentOptions[index].Apply();
        _pendingLevelUps = Math.Max(0, _pendingLevelUps - 1);

        if (_pendingLevelUps > 0)
        {
            ShowNextLevelUp();
            return;
        }

        _state = RunState.Running;
        _modal.HideModal();
        _player.ResumeSong();
        _scheduler.Flush();
        UpdateHud();
    }

    // ---------------------------------------------------------------- state

    private void PauseGame()
    {
        if (_state != RunState.Running) return;

        _state = RunState.Paused;
        _player.PauseSong();
        UpdateHud();
        ShowPauseModal();
    }

    private void ShowPauseModal()
    {
        _modal.ShowModal(Loc.T("pause.title"),
            Loc.T("pause.subtitle", FormatTime(_runTime), _progress.Level),
            (Loc.T("pause.resume"), ResumeGame, RetrowaveTheme.Cyan),
            (Loc.T("pause.restart"), () => GetTree().ReloadCurrentScene(), RetrowaveTheme.Orange),
            (Loc.T("pause.settings"), OpenSettingsFromPause, RetrowaveTheme.Purple),
            (Loc.T("pause.mainMenu"),
                () => GetTree().ChangeSceneToFile("res://scenes/MainMenu.tscn"), RetrowaveTheme.Muted),
            (Loc.T("pause.quit"), () => GetTree().Quit(), RetrowaveTheme.Danger));
    }

    private void OpenSettingsFromPause()
    {
        if (_state != RunState.Paused) return;
        _modal.HideModal();
        _settings.ShowPanel();
    }

    private void ResumeGame()
    {
        if (_state != RunState.Paused) return;

        _state = RunState.Running;
        _modal.HideModal();
        _player.ResumeSong();
        _scheduler.Flush();
        UpdateHud();
    }

    private void EndRun()
    {
        if (_state == RunState.Dead) return;

        _state = RunState.Dead;
        _player.StopSong();
        _scheduler.Flush();
        UpdateHud();

        _modal.ShowModal(Loc.T("end.title"),
            Loc.T("end.stats", FormatTime(_runTime), _director.Kills, _progress.Level, _pickups.Collected),
            (Loc.T("end.retry"), () => GetTree().ReloadCurrentScene(), RetrowaveTheme.Cyan),
            (Loc.T("pause.loadout"), () => GetTree().ChangeSceneToFile("res://scenes/Loadout.tscn"),
                RetrowaveTheme.Orange),
            (Loc.T("pause.quit"), () => GetTree().Quit(), RetrowaveTheme.Danger));
    }

    // ---------------------------------------------------------------- loadout

    private void OpenLoadoutOverlay(bool fromPause)
    {
        if (_loadoutOverlay is not null || _song is null) return;

        _loadoutFromPause = fromPause;
        if (_state == RunState.Running)
        {
            _state = RunState.Paused;
            _player.PauseSong();
            UpdateHud();
        }

        _modal.HideModal();

        var packed = GD.Load<PackedScene>("res://scenes/Loadout.tscn");
        if (packed is null)
        {
            GD.PushError("M8: missing res://scenes/Loadout.tscn");
            return;
        }

        var panel = packed.Instantiate<LoadoutScreen>();
        panel.InRun = true;
        panel.InRunSong = _song;
        panel.InRunPlayer = _player;
        panel.InRunSlots = BuildSlotConfigs();
        panel.Applied += ApplyInRunLoadout;
        panel.Closed += CloseLoadoutOverlay;

        _loadoutLayer.AddChild(panel);
        _loadoutLayer.Visible = true;
        _loadoutOverlay = panel;
        GD.Print($"M8: in-run loadout opened ({_slots.Count} owned slots, {_player.PlaybackSeconds:F1}s)");
    }

    private List<LoadoutSlotConfig> BuildSlotConfigs()
    {
        var configs = new List<LoadoutSlotConfig>(_slots.Count);
        foreach (WeaponSlot slot in _slots)
        {
            configs.Add(new LoadoutSlotConfig
            {
                Weapon = slot.Weapon.Def.Kind,
                InstrumentIndex = slot.Instrument,
                InstrumentName = slot.InstrumentName,
                Instrument2Index = slot.Instrument2,
                Instrument2Name = slot.Instrument2Name,
            });
        }
        return configs;
    }

    private void ApplyInRunLoadout(IReadOnlyList<LoadoutSlotConfig> configs)
    {
        if (configs.Count != _slots.Count)
        {
            GD.PushWarning($"M8: in-run loadout changed slot count {_slots.Count} -> {configs.Count}; ignored.");
            CloseLoadoutOverlay();
            return;
        }

        for (int i = 0; i < _slots.Count; i++)
        {
            WeaponSlot old = _slots[i];
            LoadoutSlotConfig config = configs[i];
            WeaponRuntime runtime = old.Weapon.Def.Kind == config.Weapon
                ? old.Weapon
                : WeaponLibrary.Create(config.Weapon);

            _slots[i] = new WeaponSlot
            {
                Weapon = runtime,
                Instrument = config.InstrumentIndex,
                InstrumentName = config.InstrumentName,
                Instrument2 = config.Instrument2Index,
                Instrument2Name = config.Instrument2Name,
            };
        }

        RunConfig.SetLoadout(RunConfig.TrackPath, configs);
        _scheduler.Flush();
        _hud.UpdateWeapons(_slots, 0.0, _now, _player.PlaybackSeconds, _noteSchedule);
        UpdateHud();
        GD.Print("M8: in-run loadout applied: " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        CloseLoadoutOverlay();
    }

    private void CloseLoadoutOverlay()
    {
        if (_loadoutOverlay is null) return;

        _loadoutLayer.Visible = false;
        _loadoutOverlay.QueueFree();
        _loadoutOverlay = null;

        if (_loadoutFromPause)
        {
            _state = RunState.Paused;
            ShowPauseModal();
        }
        else if (_state != RunState.Dead && _state != RunState.LevelUp)
        {
            _state = RunState.Running;
            _modal.HideModal();
            _player.ResumeSong();
            _scheduler.Flush();
            UpdateHud();
        }

        GD.Print("M8: in-run loadout closed; run state preserved");
    }

    private void RefreshInstruments()
    {
        _instruments.Clear();
        foreach (var entry in _player.GetInstrumentPlayCounts())
        {
            _instruments.Add(new InstrumentInfo
            {
                Index = entry["index"].AsInt32(),
                Name = entry["name"].AsString(),
                Plays = entry["count"].AsInt32(),
                FirstSeconds = _song is null ? -1f : TrackTimeline.FirstPlay(_song, entry["index"].AsInt32()),
            });
        }
    }

    private string DisplayName(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument.Display;
        return "";
    }

    private int PlaysFor(int engineIndex)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == engineIndex) return instrument.Plays;
        return 0;
    }

    private int FindInstrument(string name)
    {
        for (int i = 0; i < _instruments.Count; i++)
            if (_instruments[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return _instruments[i].Index;
        return 0;
    }

    private int FindFreeInstrument()
    {
        int best = 0;
        int bestPlays = -1;

        foreach (var instrument in _instruments)
        {
            bool used = false;
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Instrument == instrument.Index) used = true;
            if (used) continue;
            if (InstrumentNaming.IsCreditName(instrument.Name)) continue;

            if (instrument.Plays <= bestPlays) continue;
            bestPlays = instrument.Plays;
            best = instrument.Index;
        }

        if (best > 0) return best;

        foreach (var instrument in _instruments)
            if (instrument.Plays > bestPlays) { bestPlays = instrument.Plays; best = instrument.Index; }

        return best;
    }

    private int ResolveInstrument(int preferred, string name)
    {
        foreach (var instrument in _instruments)
            if (instrument.Index == preferred) return preferred;

        foreach (var instrument in _instruments)
            if (instrument.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return instrument.Index;

        return 0;
    }

    private bool ApplyPreset(int index)
    {
        if (_instruments.Count == 0) return false;

        int presetIndex = Math.Clamp(index, 0, Presets.Length - 1);
        var preset = Presets[presetIndex];
        var built = new List<WeaponSlot>();

        foreach (var (kind, instrumentName) in preset.Slots)
        {
            int instrument = FindInstrument(instrumentName);
            if (instrument <= 0) continue;

            built.Add(new WeaponSlot
            {
                Weapon = WeaponLibrary.Create(kind),
                Instrument = instrument,
                InstrumentName = instrumentName,
            });
        }

        if (built.Count == 0)
        {
            GD.PushWarning($"M6: preset '{preset.Name}' cannot bind on this track; keeping the current loadout.");
            return false;
        }

        _slots.Clear();
        _slots.AddRange(built);
        _preset = presetIndex;
        _progress.SyncSlots(_slots.Count);
        _filter.Reset();
        GD.Print($"M6: preset {_preset + 1} '{preset.Name}' — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        return true;
    }

    /// <summary>Capture hook: bind a requested weapon list to the busiest samples.</summary>
    private bool ApplyDemoWeapons()
    {
        if (_demoWeapons is null || _demoWeapons.Length == 0 || _instruments.Count == 0)
            return false;

        var pool = _instruments
            .OrderByDescending(instrument => instrument.Plays)
            .ThenBy(instrument => instrument.Index)
            .ToList();

        _slots.Clear();
        for (int i = 0; i < _demoWeapons.Length; i++)
        {
            var instrument = pool[i % pool.Count];
            var backup = pool.Count > _demoWeapons.Length
                ? pool[(i + _demoWeapons.Length) % pool.Count]
                : instrument;
            _slots.Add(new WeaponSlot
            {
                Weapon = WeaponLibrary.Create(_demoWeapons[i]),
                Instrument = instrument.Index,
                InstrumentName = instrument.Display,
                Instrument2 = backup.Index == instrument.Index ? 0 : backup.Index,
                Instrument2Name = backup.Index == instrument.Index ? "" : backup.Display,
            });
        }

        _preset = -1;
        _progress.SyncSlots(_slots.Count);
        _filter.Reset();
        GD.Print("M6: demo loadout — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        return true;
    }

    /// <summary>
    /// Direct runs (no loadout screen) on tracks without "hat"/"bass": bind the
    /// two busiest samples so the ship is never unarmed.
    /// </summary>
    private bool ApplyFallbackLoadout()
    {
        if (_instruments.Count == 0) return false;

        var ranked = new List<InstrumentInfo>(_instruments);
        ranked.Sort(static (a, b) => b.Plays.CompareTo(a.Plays));

        var usable = new List<InstrumentInfo>();
        foreach (var instrument in ranked)
        {
            if (InstrumentNaming.IsCreditName(instrument.Name)) continue;
            usable.Add(instrument);
        }
        if (usable.Count == 0) usable = ranked;

        // Prefer instruments that are already sounding in the intro; otherwise a
        // direct run can bind the busiest sample and sit unarmed for a minute.
        var early = new List<InstrumentInfo>();
        foreach (var instrument in usable)
        {
            if (instrument.FirstSeconds >= 0f && instrument.FirstSeconds <= 8f)
                early.Add(instrument);
        }
        var pool = early.Count >= 2 ? early : usable;

        _slots.Clear();
        _slots.Add(new WeaponSlot
        {
            Weapon = WeaponLibrary.Create(WeaponKind.MachineGun),
            Instrument = pool[0].Index,
            InstrumentName = pool[0].Display,
        });

        if (pool.Count > 1)
        {
            _slots.Add(new WeaponSlot
            {
                Weapon = WeaponLibrary.Create(WeaponKind.Torpedo),
                Instrument = pool[1].Index,
                InstrumentName = pool[1].Display,
            });
        }

        _preset = -1;
        _progress.SyncSlots(_slots.Count);
        _filter.Reset();
        GD.Print("M6: fallback loadout — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        return true;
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
                GD.PushWarning($"M6: instrument '{entry.InstrumentName}' is not in this track; slot skipped.");
                continue;
            }

            int instrument2 = ResolveInstrument(entry.Instrument2Index, entry.Instrument2Name);

            _slots.Add(new WeaponSlot
            {
                Weapon = WeaponLibrary.Create(entry.Weapon),
                Instrument = instrument,
                InstrumentName = entry.InstrumentName,
                Instrument2 = instrument2 > 0 ? instrument2 : 0,
                Instrument2Name = instrument2 > 0 ? entry.Instrument2Name : "",
            });
        }

        if (_slots.Count == 0) return false;

        _preset = -1;
        _filter.Reset();
        GD.Print("M6: custom loadout — " +
                 string.Join(", ", _slots.ConvertAll(s => $"{s.Weapon.Def.Id}<-{s.InstrumentName}")));
        return true;
    }

    // ---------------------------------------------------------------- calibration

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

    // ---------------------------------------------------------------- diagnostics

    private void ApplyStress()
    {
        if (_stress <= 0) return;

        var random = new Random(4242);
        EnemyKind[] kinds = { EnemyKind.Drone, EnemyKind.Spitter, EnemyKind.Rammer, EnemyKind.Elite };

        for (int i = 0; i < _stress; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.Tau;
            float distance = 400f + (float)random.NextDouble() * 1400f;
            Vector2 position = _ship.Body.Position +
                               new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            _director.DebugSpawn(kinds[i % kinds.Length], position, _world);
        }

        for (int i = 0; i < _stress / 2; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.Tau;
            float distance = 400f + (float)random.NextDouble() * 1200f;
            Vector2 position = _ship.Body.Position +
                               new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            _field.DebugSpawn(position, _world, random.Next(3));
        }

        for (int i = 0; i < _stress * 2; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.Tau;
            float distance = 200f + (float)random.NextDouble() * 700f;
            _pickups.Spawn(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance,
                1, random);
        }

        GD.Print($"Stress: +{_stress} enemies, +{_stress / 2} rocks, +{_stress * 2} orbs");
    }

    private void PumpStressBolts(double delta)
    {
        if (_stress <= 0) return;

        _stressBoltTimer += delta;
        while (_stressBoltTimer >= 0.02)
        {
            _stressBoltTimer -= 0.02;

            for (int i = 0; i < 4; i++)
            {
                float angle = (float)_random.NextDouble() * Mathf.Tau;
                _projectiles.FireBolt(_ship.Body.Position,
                    new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                    800f, 1f, 1.2f, 3f, 0);
            }
        }
    }

    private void ParseArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--autopick")
            {
                _autoPick = true;
                continue;
            }

            if (arg == "--autopilot")
            {
                _autopilot = true;
                continue;
            }

            if (arg == "--bot")
            {
                _autopilot = true;
                _autoPick = true;
                continue;
            }

            if (arg == "--smoke-loadout")
            {
                _smokeLoadout = true;
                continue;
            }

            // Open overlays on the first frame for UI captures.
            if (arg == "--pause-demo")
            {
                _pauseDemo = true;
                continue;
            }

            if (arg == "--settings-demo")
            {
                _settingsDemo = true;
                continue;
            }

            if (arg == "--controls-demo")
            {
                _controlsDemo = true;
                continue;
            }

            if (arg == "--lowhull-demo")
            {
                _lowHullDemo = true;
                continue;
            }

            if (arg == "--levelup-demo")
            {
                _levelUpDemo = true;
                continue;
            }

            if (arg.StartsWith("--startlevel=", StringComparison.Ordinal) &&
                int.TryParse(arg.AsSpan("--startlevel=".Length), out int level))
            {
                _startLevel = Math.Clamp(level, 1, 40);
                continue;
            }

            if (arg.StartsWith("--preset=", StringComparison.Ordinal) &&
                int.TryParse(arg.AsSpan("--preset=".Length), out int preset))
            {
                _startPreset = Math.Clamp(preset, 0, Presets.Length - 1);
                continue;
            }

            // --weapons=cannon,mg: bind the named weapons to the busiest samples
            // so a capture can exercise a loadout the presets cannot cover.
            if (arg.StartsWith("--weapons=", StringComparison.Ordinal))
            {
                var kinds = new List<WeaponKind>();
                foreach (string name in arg["--weapons=".Length..]
                             .Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    WeaponKind? kind = name.Trim().ToLowerInvariant() switch
                    {
                        "mg" or "machinegun" or "machine_gun" => WeaponKind.MachineGun,
                        "laser" => WeaponKind.Laser,
                        "torpedo" => WeaponKind.Torpedo,
                        "cannon" => WeaponKind.Cannon,
                        _ => null,
                    };
                    if (kind is not null) kinds.Add(kind.Value);
                }
                if (kinds.Count > 0) _demoWeapons = kinds.ToArray();
                continue;
            }

            if (arg.StartsWith("--xpmult=", StringComparison.Ordinal) &&
                int.TryParse(arg.AsSpan("--xpmult=".Length), out int mult))
            {
                _xpMultiplier = Math.Clamp(mult, 1, 100);
                continue;
            }

            if (arg.StartsWith("--stress=", StringComparison.Ordinal) &&
                int.TryParse(arg.AsSpan("--stress=".Length), out int stress))
            {
                _stress = Math.Clamp(stress, 0, 400);
                continue;
            }

            if (arg == "--novsync")
            {
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
                continue;
            }

            const string prefix = "--autoquit=";
            if (!arg.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (double.TryParse(arg.AsSpan(prefix.Length), out double seconds))
                _autoQuitSeconds = seconds;
        }
    }

    private void UpdateHud()
    {
        _hud.UpdateValues(
            _ship.Body.Hp,
            _ship.Body.MaxHp,
            _progress.Level,
            _progress.Xp,
            _progress.XpToNext,
            _runTime,
            _director.Kills,
            (float)_clock.Intensity01,
            _director.Enemies.Count);

        _hud.SetLevelUpPrompt(_state == RunState.Running && _pendingLevelUps > 0, _pendingLevelUps);
    }

    private static string Hint(ControlAction action) =>
        ControlBindings.Display(ControlBindings.Get(action));

    private string PerfSummary()
    {
        double simMs = _simFrames == 0 ? 0.0 : _simUsec / 1000.0 / _simFrames;
        _simUsec = 0;
        _simFrames = 0;

        double drawMs = _view.TakeAverageDrawMs();
        double processMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
        int drawCalls = (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        int primitives = (int)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
        int objects = (int)Performance.GetMonitor(Performance.Monitor.ObjectCount);

        return $"sim {simMs:F1}ms  draw {drawMs:F1}ms  proc {processMs:F1}ms  " +
               $"draws {drawCalls}  prims {primitives}  objs {objects}";
    }

    private void PrintStats()
    {
        if (!OS.IsDebugBuild()) return;

        GD.Print($"[M6 {_runtime,5:F1}s] state {_state}  run {FormatTime(_runTime)}  " +
                 $"lvl {_progress.Level} ({_progress.Xp}/{_progress.XpToNext})  pending {_pendingLevelUps}  " +
                 $"enemies {_director.Enemies.Count}  rocks {_field.Asteroids.Count}  " +
                 $"kills {_director.Kills}  orbs {_pickups.ActiveCount}/{_pickups.Collected}  " +
                 $"hp {_ship.Body.Hp:F0}  slots {_slots.Count}  bot {(_autopilot ? "on" : "off")}  bolts {_projectiles.ActiveBolts}  notes {_notesSeen}  fired {_slots.Sum(s => s.Weapon.Fired)}  " +
                 $"queue {_scheduler.Count}  lead {_scheduler.LastLeadMs:F0}ms  " +
                 $"underruns {_player.UnderrunCount}  fps {Engine.GetFramesPerSecond()}  {PerfSummary()}");
    }

    private void RebuildOverlay()
    {
        _overlay.SetTextVisible(GameSettings.ShowDebugOverlay);
        if (!GameSettings.ShowDebugOverlay) return;

        string state = _state switch
        {
            RunState.Running => "RUN",
            RunState.LevelUp => "LEVEL UP",
            RunState.Paused => "PAUSED",
            RunState.Dead => "DEAD",
            _ => "?",
        };

        var text = new StringBuilder(1200);
        text.AppendLine($"M6 · {Hint(ControlAction.DebugOverlay)} overlay · {Hint(ControlAction.Calibration)} calibrate · " +
                        $"{Hint(ControlAction.Hitboxes)} hitboxes · {Hint(ControlAction.LevelUp)} level-up · RMB aim");
        text.AppendLine($"1-3 loadout/card · {Hint(ControlAction.Bot)} bot · {Hint(ControlAction.Loadout)} loadout · " +
                        $"{Hint(ControlAction.Pause)} pause");
        text.AppendLine($"State {state}  run {FormatTime(_runTime)}  level {_progress.Level} " +
                        $"({_progress.Xp}/{_progress.XpToNext} xp)  pending {_pendingLevelUps}  magnet {_progress.MagnetRadius:F0}  " +
                        $"hardpoints {_slots.Count}/{_progress.SlotsUnlocked}  bot {(_autopilot ? "ON" : "off")}  " +
                        $"autopick {(_autoPick ? "ON" : "off")}");
        text.AppendLine($"Track: {_player.Song?.ModuleTitle} [{_player.Song?.Format}]  " +
                        $"row {_player.CurrentRow}/63  row ≈ {_clock.RowSeconds * 1000.0:F0} ms  " +
                        $"intensity {_clock.Intensity01:F2}");
        text.AppendLine($"Run data: enemies {_director.Enemies.Count}  rocks {_field.Asteroids.Count}  " +
                        $"kills {_director.Kills}  orbs {_pickups.ActiveCount} (collected {_pickups.Collected})  " +
                        $"spawn {_director.SpawnRate:F1}/s");
        text.AppendLine($"Loadout {(_preset >= 0 ? (_preset + 1).ToString() : "custom")}: {LoadoutName}");

        for (int i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            string extra = slot.Weapon is LaserWeapon laser
                ? $"  {(laser.Beaming ? "ON" : "off")} chg {laser.Charge01 * 100f:F0}% " +
                  $"dmg×{laser.DamageFactor:F2} hits {laser.LastHitCount}"
                : $"  bank {slot.Weapon.Banked}";
            string bindings = slot.HasAlternate
                ? $"{slot.InstrumentName} (#{slot.Instrument}) / " +
                  $"{slot.Instrument2Name} (#{slot.Instrument2}) active " +
                  $"{(slot.Active == slot.Instrument2 ? "B" : "A")}"
                : $"{slot.InstrumentName} (#{slot.Instrument})";
            text.AppendLine($"  [{i + 1}] {slot.Weapon.Def.Id,-16} Mk{slot.Weapon.Tier} ← " +
                            $"{bindings}  fired {slot.Weapon.Fired}  dropped {slot.Weapon.Dropped}{extra}");
        }

        text.AppendLine($"Ship: hp {_ship.Body.Hp:F0}/{_ship.Body.MaxHp:F0}  deaths {_ship.Deaths}  " +
                        $"recoil {_ship.RecoilVelocity.Length():F0}  speed {_ship.Body.TotalVelocity.Length():F0}  " +
                        $"hull {Mathf.RadToDeg(_ship.Body.Heading):F0}°  aim {Mathf.RadToDeg(_ship.AimDirection.Angle()):F0}°");
        text.AppendLine($"Scheduler: queue {_scheduler.Count}  lead {_scheduler.LastLeadMs:F0} ms  " +
                        $"late {_scheduler.LastLateMs:F1} ms  latency {_probe.SmoothedSeconds * 1000.0:F0} ms  " +
                        $"offset {GameSettings.SyncOffsetMs:+0;-0;0} ms  underruns {_player.UnderrunCount}  " +
                        $"fps {Engine.GetFramesPerSecond()}");
        text.AppendLine($"Perf: {PerfSummary()}");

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

    /// <summary>
    /// Debug/balance pilot: face the nearest enemy so the front hardpoints can
    /// fire, reverse away when it gets too close, and otherwise collect XP or
    /// drift back toward the arena center. It never touches the mouse.
    /// </summary>
    private (float Thrust, float Turn) AutopilotControls()
    {
        Vector2 position = _ship.Body.Position;
        float edge = position.Length();

        EnemyUnit? nearestEnemy = null;
        float nearestEnemyDistance = float.MaxValue;
        foreach (var enemy in _director.Enemies)
        {
            if (!enemy.Body.Alive) continue;
            float distance = position.DistanceTo(enemy.Body.Position);
            if (distance >= nearestEnemyDistance) continue;
            nearestEnemyDistance = distance;
            nearestEnemy = enemy;
        }

        ArcadeBody? nearestRock = null;
        float nearestRockDistance = float.MaxValue;
        foreach (var rock in _field.Asteroids)
        {
            if (!rock.Body.Alive) continue;
            float distance = position.DistanceTo(rock.Body.Position);
            if (distance >= nearestRockDistance) continue;
            nearestRockDistance = distance;
            nearestRock = rock.Body;
        }

        Vector2 desired;
        float thrust;

        if (edge > 2400f)
        {
            // Do not let the bot pin itself against the arena barrier.
            desired = -position;
            thrust = 1f;
        }
        else if (nearestRock is not null && nearestRockDistance < 190f)
        {
            // Hard avoidance beats target tracking.
            desired = position - nearestRock.Position;
            thrust = 1f;
        }
        else if (nearestEnemy is not null)
        {
            // Keep the nose on the target so the front pair can fire, while
            // backing off if the enemy is already inside the danger ring.
            desired = nearestEnemy.Body.Position - position;
            thrust = nearestEnemyDistance < 260f ? -1f
                : nearestEnemyDistance > 520f ? 0.8f
                : 0.15f;
        }
        else
        {
            PickupSystem.Orb? target = null;
            float best = 900f;
            foreach (var orb in _pickups.Orbs)
            {
                if (!orb.Active) continue;
                float distance = position.DistanceTo(orb.Position);
                if (distance >= best) continue;
                best = distance;
                target = orb;
            }

            if (target.HasValue)
            {
                desired = target.Value.Position - position;
            }
            else
            {
                desired = -position;
            }
            thrust = 1f;
        }

        if (desired.LengthSquared() < 0.0001f) return (0f, 0f);

        float delta = Mathf.Wrap(desired.Angle() - _ship.Body.Heading, -Mathf.Pi, Mathf.Pi);
        float turn = Mathf.Clamp(delta * 3f, -1f, 1f);
        if (Mathf.Abs(delta) > 1.1f) thrust *= 0.25f;
        return (thrust, turn);
    }

    private static (float Thrust, float Turn) ReadControls()
    {
        float thrust = 0f;
        float turn = 0f;

        if (ControlBindings.IsDown(ControlAction.Thrust)) thrust += 1f;
        if (ControlBindings.IsDown(ControlAction.Reverse)) thrust -= 1f;
        if (ControlBindings.IsDown(ControlAction.TurnLeft)) turn -= 1f;
        if (ControlBindings.IsDown(ControlAction.TurnRight)) turn += 1f;

        return (thrust, turn);
    }
}
