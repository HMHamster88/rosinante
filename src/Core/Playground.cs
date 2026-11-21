using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rosinante.Core.Music;
using Rosinante.Core.Notes;
using Rosinante.Enemies;
using Rosinante.Fx;
using Rosinante.Player;
using Rosinante.UI;
using Rosinante.Weapons;
using SharpModGodot;

namespace Rosinante.Core;

/// <summary>
/// M1 playground: the whole note pipeline wired end to end.
///
/// tracker row -> SharpModNoteSource -> NoteFilter (chord dedupe) -> FiringScheduler
/// (audio latency compensation) -> PlaceholderCannon (cooldown + bank) -> shot,
/// with the measured row clock and a calibration overlay on top.
/// </summary>
public partial class Playground : Node2D
{
    private const string TrackPath = "res://assets/music/rosinante_test.mod";

    private readonly List<DummyTarget> _targets = new();
    private readonly List<(int Index, string Name)> _instruments = new();
    private readonly NoteFilter _filter = new();
    private readonly FiringScheduler _scheduler = new();
    private readonly MusicClock _clock = new();

    private SharpModPlayer _player = null!;
    private SharpModNoteSource _source = null!;
    private LatencyProbe _probe = null!;
    private PlayerShip _ship = null!;
    private ProjectileLayer _projectiles = null!;
    private PlaceholderCannon _cannon = null!;
    private DebugOverlay _overlay = null!;
    private CalibrationOverlay _calibration = null!;
    private Action<NoteEvent> _drainAction = null!;

    private bool _ready;
    private int _selectedSlot;
    private bool _calibrationMode;
    private double _overlayTimer;
    private double _rateTimer;
    private double _runtime;
    private double _statTimer;
    private double _autoQuitSeconds = -1.0;
    private DummyTarget? _aimTarget;
    private int _notesThisSecond;
    private int _firesThisSecond;
    private int _noteRate;
    private int _fireRate;
    private long _notesSeen;

    private int SelectedInstrumentIndex =>
        _instruments.Count == 0 ? 0 : _instruments[Math.Clamp(_selectedSlot, 0, _instruments.Count - 1)].Index;

    private string SelectedInstrumentName =>
        _instruments.Count == 0 ? "-" : _instruments[Math.Clamp(_selectedSlot, 0, _instruments.Count - 1)].Name;

    public override void _Ready()
    {
        GameSettings.Load();

        AddChild(new Starfield { Name = "Starfield" });
        AddChild(new Camera2D
        {
            Name = "Camera",
            // Physics interpolation is on, so the camera must follow the physics tick.
            ProcessCallback = Camera2D.Camera2DProcessCallback.Physics,
        });

        var song = GD.Load<SharpModSong>(TrackPath) ?? SharpModSong.FromFile(TrackPath);
        if (song is null)
        {
            GD.PushError($"M1: could not load '{TrackPath}'. Run tools/make_test_mod.ps1.");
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

        _ship = new PlayerShip { Name = "Rosinante" };
        AddChild(_ship);

        _projectiles = new ProjectileLayer { Name = "Projectiles" };
        AddChild(_projectiles);

        for (int i = 0; i < 4; i++)
        {
            var target = new DummyTarget
            {
                Name = $"Dummy{i}",
                Phase = Mathf.Tau * i / 4f,
                OrbitRadius = 220f + i * 40f,
                OrbitSpeed = 0.35f + i * 0.08f,
            };
            AddChild(target);
            _targets.Add(target);
        }

        _projectiles.Targets = _targets;

        _overlay = new DebugOverlay { Name = "DebugOverlay" };
        AddChild(_overlay);

        _calibration = new CalibrationOverlay { Name = "Calibration" };
        AddChild(_calibration);

        _cannon = new PlaceholderCannon(FireShot);
        _drainAction = OnFire;

        _source = new SharpModNoteSource(_player);
        _source.NoteOn += OnNote;
        _source.RowArrived += OnRow;

        _probe = new LatencyProbe(_player)
        {
            CalibrationSeconds = GameSettings.SyncOffsetMs / 1000.0,
        };

        RefreshInstruments();

        _player.PlaySong();
        _probe.Reset();
        _scheduler.LatencySeconds = _probe.SmoothedSeconds;

        _ready = true;
        ParseArgs();
        GD.Print($"M1: '{song.ModuleTitle}' [{song.Format}] {song.Channels}ch " +
                 $"{song.LengthSeconds:F1}s, latency estimate {_probe.SmoothedSeconds * 1000.0:F0} ms, " +
                 $"selected instrument '{SelectedInstrumentName}' (#{SelectedInstrumentIndex})");
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;

        UpdateAim();

        // Refresh the latency estimate before scheduling new events: the ring
        // buffer depth moves as the audio thread drains it.
        _scheduler.LatencySeconds = _probe.Update(delta);
        _scheduler.Drain((long)Time.GetTicksUsec(), _drainAction);
        _cannon.Tick(delta);

        _rateTimer += delta;
        if (_rateTimer >= 1.0)
        {
            _rateTimer -= 1.0;
            _noteRate = _notesThisSecond;
            _fireRate = _firesThisSecond;
            _notesThisSecond = 0;
            _firesThisSecond = 0;
        }

        _overlayTimer += delta;
        if (_overlayTimer >= 0.1)
        {
            _overlayTimer = 0.0;
            RebuildOverlay();
        }

        _runtime += delta;
        _statTimer += delta;
        if (_statTimer >= 5.0)
        {
            _statTimer = 0.0;
            PrintStats();
        }

        if (_autoQuitSeconds > 0.0 && _runtime >= _autoQuitSeconds)
        {
            PrintStats();
            GetTree().Quit();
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
            case Key.R:
                Restart();
                break;
            case Key.Escape:
                GetTree().Quit();
                break;
            case Key.Key1:
            case Key.Key2:
            case Key.Key3:
            case Key.Key4:
                SelectSlot((int)(key.Keycode - Key.Key1));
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

        // One trigger per instrument per row, no matter how many channels hit it.
        if (!_filter.Accept(note)) return;

        int selected = SelectedInstrumentIndex;
        if (selected > 0 && note.InstrumentIndex != selected) return;

        _scheduler.Enqueue(note, (long)Time.GetTicksUsec());
    }

    private void OnFire(NoteEvent note)
    {
        _firesThisSecond++;
        _cannon.Trigger();
    }

    private void FireShot()
    {
        Vector2 aim = _ship.AimDirection;
        _projectiles.Fire(_ship.MuzzlePosition, aim, 1400f, 0.9f);
        _ship.ApplyRecoil(aim, 22f);

        if (_calibrationMode) _calibration.Flash();
    }

    private void UpdateAim()
    {
        Vector2 aim;

        if (Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _aimTarget = null;
            aim = GetGlobalMousePosition() - _ship.Position;
        }
        else
        {
            _aimTarget = AimSolver.Nearest(_ship.Position, _targets, 900f);
            aim = _aimTarget is not null ? _aimTarget.Position - _ship.Position : _ship.Velocity;
        }

        if (aim.LengthSquared() > 1f)
            _ship.AimDirection = aim.Normalized();

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_aimTarget is null || !_aimTarget.Alive) return;

        Vector2 from = _ship.Position;
        Vector2 to = _aimTarget.Position;

        // Faint lock line so "why didn't it shoot" has a visible answer.
        DrawLine(from, to, new Color(0.55f, 0.95f, 1f, 0.12f), 1f);
        DrawArc(to, _aimTarget.Radius + 7f, -Mathf.Pi * 0.35f, Mathf.Pi * 0.35f,
            12, new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, true);
        DrawArc(to, _aimTarget.Radius + 7f, Mathf.Pi * 0.65f, Mathf.Pi * 1.35f,
            12, new Color(0.55f, 0.95f, 1f, 0.35f), 1.5f, true);
    }

    private void RefreshInstruments()
    {
        _instruments.Clear();
        foreach (var entry in _player.GetInstruments())
            _instruments.Add((entry["index"].AsInt32(), entry["name"].AsString()));

        _selectedSlot = 0;
        for (int i = 0; i < _instruments.Count; i++)
        {
            if (!_instruments[i].Name.Equals("hat", StringComparison.OrdinalIgnoreCase)) continue;
            _selectedSlot = i;
            break;
        }
    }

    private void SelectSlot(int index)
    {
        if (_instruments.Count == 0) return;
        _selectedSlot = Math.Clamp(index, 0, _instruments.Count - 1);
        RebuildOverlay();
    }

    private void ToggleCalibration()
    {
        _calibrationMode = !_calibrationMode;
        _calibration.SetActive(_calibrationMode);
        IfCalibrationEnablingShowOverlay();
        RebuildOverlay();
    }

    private void IfCalibrationEnablingShowOverlay()
    {
        if (!_calibrationMode) return;
        GameSettings.ShowDebugOverlay = true;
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
        _cannon.Reset();
        _player.StopSong();
        _player.PlaySong();
        _probe.Reset();
        _scheduler.LatencySeconds = _probe.SmoothedSeconds;
    }

    private void ParseArgs()
    {
        // Passed after `--` on the command line: godot ... -- --autoquit=8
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

        GD.Print($"[M1 {_runtime,5:F1}s] notes {_noteRate}/s  triggers {_fireRate}/s  " +
                 $"fired {_cannon.Fired}  dropped {_cannon.Dropped}  queue {_scheduler.Count}  " +
                 $"lead {_scheduler.LastLeadMs:F0}ms  late {_scheduler.LastLateMs:F1}ms  " +
                 $"props {_projectiles.ActiveCount}  hits {_projectiles.Hits}  " +
                 $"underruns {_player.UnderrunCount}  fps {Engine.GetFramesPerSecond()}");
    }

    private void RebuildOverlay()
    {
        _overlay.SetTextVisible(GameSettings.ShowDebugOverlay);
        if (!GameSettings.ShowDebugOverlay) return;

        long kills = 0;
        foreach (var target in _targets) kills += target.Kills;

        var text = new StringBuilder(640);
        text.AppendLine("M1 · F3 overlay · C calibrate · 1-4 instrument · RMB manual aim · R restart · Esc quit");
        text.AppendLine($"Track: {_player.Song?.ModuleTitle} [{_player.Song?.Format}]  " +
                        $"row {_player.CurrentRow}/63  order {_player.CurrentOrder}  pattern {_player.CurrentPattern}");
        text.AppendLine($"Row ≈ {_clock.RowSeconds * 1000.0:F0} ms  intensity {_clock.Intensity01:F2}  " +
                        $"notes {_noteRate}/s  triggers {_fireRate}/s");

        text.Append("Instruments:");
        for (int i = 0; i < _instruments.Count; i++)
        {
            string marker = i == _selectedSlot ? "*" : " ";
            text.Append($" [{i + 1}{marker}]{_instruments[i].Name}");
        }
        text.AppendLine();

        text.AppendLine($"Shot: fired {_cannon.Fired}  banked {_cannon.Charge}  dropped {_cannon.Dropped}  " +
                        $"props {_projectiles.ActiveCount}  hits {_projectiles.Hits}  kills {kills}");
        text.AppendLine($"Scheduler: queue {_scheduler.Count}  lead {_scheduler.LastLeadMs:F0} ms  " +
                        $"late {_scheduler.LastLateMs:F1} ms  fired {_scheduler.Fired}  underruns {_player.UnderrunCount}");
        text.AppendLine($"Audio: estimate {_probe.SmoothedSeconds * 1000.0:F0} ms  " +
                        $"offset {GameSettings.SyncOffsetMs:+0;-0;0} ms  fps {Engine.GetFramesPerSecond()}");

        if (_calibrationMode)
        {
            text.AppendLine();
            text.AppendLine("CALIBRATION: flash = the shot you would see. ←/→ offset ±5 ms until flash and sound align.");
            text.AppendLine($"Locked instrument: {SelectedInstrumentName} (#{SelectedInstrumentIndex})");
        }

        _overlay.SetText(text.ToString());
    }
}
