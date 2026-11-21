using Godot;
using Rosinante.TrackerGodot;

namespace Rosinante.Core;

/// <summary>
/// M0 bootstrap scene: load the test module, play it, and print the data the
/// music-to-weapon pipeline will consume. Replaced by the real game flow in
/// later milestones.
/// </summary>
public partial class Boot : Node
{
    private const string TestSongPath = "res://tests/music/rosinante_test.mod";

    private TrackerPlayer _player = null!;
    private TrackerSong? _song;
    private Label _status = null!;
    private int _rowEvents;

    public override void _Ready()
    {
        EngineChoice.ConfigureFromCommandLine();
        _song = LoadSong();
        if (_song is null)
        {
            GD.PushError($"Rosinante: could not load '{TestSongPath}'. " +
                         "Run tools/make_test_mod.ps1 to generate it.");
            GetTree().Quit(1);
            return;
        }

        _player = new TrackerPlayer
        {
            Name = "MusicPlayer",
            Song = _song,
            Loop = true,
            // PLAN §4.2: 0.15 s (addon default) leaves the shots visibly late.
            BufferLength = 0.08f,
        };
        AddChild(_player);

        BuildDebugUi();
        _player.RowChanged += OnRowChanged;
        _player.PlaySong();

        PrintSongReport();
    }

    public override void _Process(double delta)
    {
        if (_song is null) return;
        _status.Text = $"{_song.ModuleTitle} [{_song.Format}]   " +
                       $"row {_player.CurrentRow,2}  pattern {_player.CurrentPattern}  " +
                       $"{_player.PlaybackSeconds:F1}s / {_song.LengthSeconds:F1}s   " +
                       $"underruns {_player.UnderrunCount}";
    }

    private static TrackerSong? LoadSong()
    {
        // Imported resource when the editor has run; raw file fallback so the
        // project boots on a fresh clone without an import cache.
        return GD.Load<TrackerSong>(TestSongPath) ?? TrackerSong.FromFile(TestSongPath);
    }

    private void BuildDebugUi()
    {
        var layer = new CanvasLayer { Name = "Ui" };
        AddChild(layer);

        _status = new Label
        {
            Name = "Status",
            Position = new Vector2(16, 12),
            Text = "Rosinante boot",
        };
        _status.AddThemeColorOverride("font_color", Colors.White);
        layer.AddChild(_status);
    }

    private void PrintSongReport()
    {
        if (_song is null) return;

        GD.Print($"Rosinante boot: '{_song.ModuleTitle}' [{_song.Format}] " +
                 $"{_song.Channels}ch, {_song.SampleCount} samples, {_song.LengthSeconds:F1}s");

        for (int i = 0; i < _song.InstrumentNames.Length; i++)
        {
            GD.Print($"  instrument {i}: {_song.InstrumentNames[i]}");
        }

        foreach (var count in _player.GetInstrumentPlayCounts())
        {
            GD.Print($"  plays[{count["index"].AsInt32()}] " +
                     $"{count["name"].AsString()} x{count["count"].AsInt32()}");
        }
    }

    private void OnRowChanged(int row, Godot.Collections.Array<Godot.Collections.Dictionary> notes)
    {
        _rowEvents++;
        if (_rowEvents > 16) return;

        foreach (var note in notes)
        {
            GD.Print($"  evt row {row,2} ch{note["channel"].AsInt32() + 1} " +
                     $"{note["instrument_name"].AsString(),-6} {note["note"].AsString(),-4} " +
                     $"vol {note["volume"].AsInt32()} dur {note["duration"].AsSingle():F2}");
        }
    }
}
