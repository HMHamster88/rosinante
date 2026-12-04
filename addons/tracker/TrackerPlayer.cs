using Godot;
using System;
using System.Collections.Generic;
using Rosinante.Tracker;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Plays a <see cref="TrackerSong"/> through Godot's audio pipeline using the
/// managed OpenMPT port.
///
/// The engine is a pull-based producer: every <c>_Process</c> reads the next
/// float chunk on the main thread (the engine is not thread-safe) and pushes it
/// into an <see cref="AudioStreamGeneratorPlayback"/>. The generator ring buffer
/// provides the back-pressure, so a slow frame only risks a short underrun.
/// </summary>
[GlobalClass]
public partial class TrackerPlayer : AudioStreamPlayer
{
    [Signal] public delegate void SongLoadedEventHandler();
    [Signal] public delegate void PatternChangedEventHandler(int order, int pattern, int row);
    [Signal] public delegate void RowChangedEventHandler(int row, Godot.Collections.Array<Godot.Collections.Dictionary> notes);

    /// <summary>Module resource to play. Takes precedence over <see cref="SongPath"/>.</summary>
    [Export] public TrackerSong? Song { get; set; }

    /// <summary>Fallback path (res://, user:// or absolute) when <see cref="Song"/> is null.</summary>
    [Export(PropertyHint.File, "*.mod, *.s3m, *.xm, *.it")]
    public string SongPath { get; set; } = "";

    [Export] public bool PlayOnLoad { get; set; }
    [Export] public bool Loop { get; set; }

    /// <summary>Generator and engine sample rate. Applied when a module is loaded.</summary>
    [Export(PropertyHint.Range, "8000,192000,1")]
    public float MixRate { get; set; } = 44100f;

    /// <summary>Audio ahead of the playback cursor, in seconds.</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")]
    public float BufferLength { get; set; } = 0.15f;

    /// <summary>Frames generated per read. Applied when a module is loaded.</summary>
    [Export(PropertyHint.Range, "64,4096,1")]
    public int ChunkFrames { get; set; } = 512;

    private TrackerModule? _module;
    private ITrackerEngine? _engine;
    private IReadOnlyList<RowTiming>? _seekRows;
    private AudioStreamGenerator? _generator;
    private AudioStreamGeneratorPlayback? _playback;
    private float[] _pcm = [];
    private Vector2[] _frames = [];
    private int[] _channelInstrument = [];
    private int[]? _instrumentPlayCounts;
    private int _lastRow = -1;
    private int _lastPattern = -1;
    private int _lastEmittedOrder = -1;
    private int _lastEmittedPattern = -1;
    private int _lastEmittedRow = -1;
    private bool _ended;
    private bool _pendingRowEvent;
    private bool _suppressRowEvents;

    public bool IsSongPlaying => _engine != null && Playing && !StreamPaused && !_ended;
    public int CurrentPattern => _engine?.CurrentPattern ?? -1;
    public int CurrentRow => _engine?.CurrentRow ?? -1;
    public int CurrentOrder => _engine?.CurrentOrder ?? -1;
    public int OrderCount => _engine?.OrderCount ?? 0;
    public double SongLength => _engine?.DurationSeconds ?? 0;

    /// <summary>Generator underruns (skipped buffers) since the current stream started.</summary>
    public int UnderrunCount => _playback?.GetSkips() ?? 0;

    /// <summary>Position in seconds, clamped to the song length.</summary>
    public double PlaybackSeconds => _engine is null
        ? 0
        : Math.Clamp(_engine.PositionSeconds, 0, _engine.DurationSeconds);

    public override void _Ready()
    {
        SetProcess(false);

        if (Song != null)
            Load(Song);
        else if (!string.IsNullOrEmpty(SongPath))
            LoadFromFile(SongPath);

        if (PlayOnLoad) PlaySong();
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        if (Playing) Stop();
        ReleasePlayback();
        DetachEngine();
        Stream = null;
        _generator?.Dispose();
        _generator = null;
    }

    public override void _Process(double delta) => FillAvailable();

    /// <summary>Loads a module resource. Returns false for null/empty/invalid songs.</summary>
    public bool Load(TrackerSong? song)
    {
        if (song == null || song.Data == null || song.Data.Length == 0)
        {
            GD.PushError("Tracker: cannot load an empty song resource.");
            return false;
        }

        return LoadBytes(song.Data, song.ModuleTitle);
    }

    /// <summary>Loads a module from a Godot or filesystem path.</summary>
    public bool LoadFromFile(string path)
    {
        TrackerSong? song = TrackerSong.FromFile(path);
        if (song == null)
        {
            GD.PushError($"Tracker: cannot load module '{path}'.");
            return false;
        }

        Song = song;
        return Load(song);
    }

    private bool LoadBytes(byte[] data, string label)
    {
        TrackerModule module;
        try
        {
            module = TrackerLoader.Load(data);
        }
        catch (Exception ex)
        {
            GD.PushError($"Tracker: failed to parse '{label}': {ex.Message}");
            return false;
        }

        StopSong();
        DetachEngine();
        _generator?.Dispose();
        _generator = null;

        int chunk = Math.Clamp(ChunkFrames, 64, 4096);
        int rate = (int)Math.Max(8000f, MixRate);

        _module = module;
        _seekRows = null;
        _pcm = new float[chunk * 2];
        _frames = new Vector2[chunk];
        _channelInstrument = new int[Math.Max(1, module.ChannelCount)];
        _instrumentPlayCounts = null;
        _lastRow = -1;
        _lastPattern = -1;
        _ended = false;

        _engine = TrackerEngineSelection.CreateEngine(module, data, rate);
        if (TrackerEngineSelection.LastEngineWarning is string engineWarning)
            GD.PushWarning("tracker engine: " + engineWarning);
        _engine.SetRepeat(Loop);
        _engine.RowStarted += OnRowStarted;
        // The engine processes row 0 while constructing, before we can hear it.
        // Emit that row just before the first chunk so gameplay sees it.
        _pendingRowEvent = true;

        _generator = new AudioStreamGenerator
        {
            MixRate = rate,
            BufferLength = Math.Max(0.05f, BufferLength),
        };
        Stream = _generator;

        EmitSignal(SignalName.SongLoaded);
        return true;
    }

    /// <summary>Starts (or resumes) playback, loading the configured song if needed.</summary>
    public void PlaySong()
    {
        if (_engine == null)
        {
            if (Song != null)
            {
                if (!Load(Song)) return;
            }
            else if (!string.IsNullOrEmpty(SongPath))
            {
                if (!LoadFromFile(SongPath)) return;
            }
            else
            {
                return;
            }
        }

        if (_engine == null) return;

        if (_ended)
        {
            _suppressRowEvents = true;
            _engine.SeekToOrderRow(0, 0);
            _suppressRowEvents = false;
            ResetRowState();
            _pendingRowEvent = true;
        }

        if (!Playing) Play();
        ReleasePlayback();
        _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
        if (_playback == null)
        {
            GD.PushError("Tracker: the audio generator is unavailable (is the stream assigned?).");
            return;
        }

        StreamPaused = true;
        _ended = false;
        SetProcess(true);
        // Fill the ring before unmuting so playback does not start against an
        // empty buffer (each skipped mix block shows up in UnderrunCount).
        FillAvailable();
        StreamPaused = false;
    }

    public void PauseSong()
    {
        if (_engine == null || !Playing || _ended) return;
        StreamPaused = true;
        SetProcess(false);
    }

    public void ResumeSong()
    {
        if (_engine == null || _ended) return;
        if (!Playing || _playback == null)
        {
            PlaySong();
            return;
        }

        StreamPaused = false;
        SetProcess(true);
        FillAvailable();
    }

    /// <summary>Stops playback and rewinds to the start of the module.</summary>
    public void StopSong()
    {
        SetProcess(false);
        if (Playing) Stop();
        ReleasePlayback();
        _ended = false;
        _suppressRowEvents = true;
        _engine?.SeekToOrderRow(0, 0);
        _suppressRowEvents = false;
        ResetRowState();
        _pendingRowEvent = false;
    }

    /// <summary>Enables looping; unlike SharpMod this needs no re-parse.</summary>
    public void SetLoop(bool loop)
    {
        Loop = loop;
        _engine?.SetRepeat(loop);
    }

    public void SeekToOrderRow(int order, int row) =>
        SeekToOrderRowCore(order, row, null);

    public void SeekToOrderRow(int order, int row, double displaySeconds) =>
        SeekToOrderRowCore(order, row, displaySeconds);

    private void SeekToOrderRowCore(int order, int row, double? displaySeconds, int speed = 0, int tempo = 0)
    {
        if (_engine == null) return;

        _suppressRowEvents = true;
        if (displaySeconds.HasValue)
            _engine.SeekToOrderRow(order, row, displaySeconds.Value, speed, tempo);
        else
            _engine.SeekToOrderRow(order, row, speed, tempo);
        _suppressRowEvents = false;
        ResetRowState();
        _pendingRowEvent = true;
        _ended = false;

        // AudioStreamGeneratorPlayback.clear_buffer() refuses to run while the
        // generator is active, so restart the stream to drop the stale queue.
        if (Playing)
        {
            bool paused = StreamPaused;
            if (!RecreatePlayback(paused)) return;
            if (!paused) FillAvailable();
        }
    }

    /// <summary>Seeks to the row containing the requested time (binary search).</summary>
    public void SeekToSeconds(double seconds)
    {
        if (_engine == null || _engine.DurationSeconds <= 0 || _module == null) return;

        double target = Math.Clamp(seconds, 0.0, _engine.DurationSeconds);

        // Use the live module's row walk rather than the imported timeline so
        // the seek also knows the speed/tempo in effect at the target row.
        _seekRows ??= Rosinante.Tracker.Playback.SongLength.Rows(_module);
        IReadOnlyList<RowTiming> rows = _seekRows;
        if (rows.Count == 0)
        {
            double fraction = Math.Clamp(target / _engine.DurationSeconds, 0.0, 1.0);
            SeekToOrderRow((int)(fraction * _engine.OrderCount), 0);
            return;
        }

        int low = 0;
        int high = rows.Count - 1;
        int found = 0;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (rows[middle].StartSeconds <= target)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        RowTiming timing = rows[found];
        SeekToOrderRowCore(timing.Order, timing.Row, target, timing.Speed, timing.Tempo);
    }

    /// <summary>Mutes/unmutes one engine channel without stopping playback.</summary>
    public void SetChannelMute(int channel, bool muted) => _engine?.SetChannelMute(channel, muted);

    /// <summary>Returns the current mute state of an engine channel.</summary>
    public bool GetChannelMute(int channel) => _engine?.GetChannelMute(channel) ?? false;

    /// <summary>
    /// Notes triggered on the current pattern row. Each entry is a Dictionary with:
    /// channel (0-based), order, pattern, row, note ("C-5", "OFF", "CUT"),
    /// note_number, instrument (sample slot), instrument_name, frequency (Hz),
    /// duration (seconds; -1 = loops indefinitely), looping, volume.
    /// </summary>
    public Godot.Collections.Array<Godot.Collections.Dictionary> GetRowNotes()
    {
        if (_engine == null)
            return [];

        return BuildRowNotes(_engine.CurrentOrder, _engine.CurrentPattern, _engine.CurrentRow);
    }

    /// <summary>
    /// Samples available in the current module. Each entry is a Dictionary with:
    /// index (1-based sample slot), name, length (frames), loop_start, loop_end,
    /// volume, is16bit, isstereo. Empty slots are skipped.
    /// </summary>
    public Godot.Collections.Array<Godot.Collections.Dictionary> GetInstruments()
    {
        var instruments = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        if (_module == null) return instruments;

        for (int i = 0; i < _module.Samples.Count; i++)
        {
            TrackerSample sample = _module.Samples[i];
            if (sample.Length == 0) continue;

            instruments.Add(new Godot.Collections.Dictionary
            {
                { "index", i + 1 },
                { "name", sample.Name ?? "" },
                { "length", sample.Length },
                { "loop_start", sample.LoopStart },
                { "loop_end", sample.LoopEnd },
                { "volume", sample.Volume },
                { "is16bit", sample.Is16Bit },
                { "isstereo", sample.IsStereo },
            });
        }

        return instruments;
    }

    /// <summary>
    /// Sample slots currently producing sound (unmuted, audible, sample not
    /// finished), sorted ascending. Cheap enough to poll for UI highlighting.
    /// </summary>
    public int[] GetPlayingInstruments()
    {
        if (_engine == null) return [];

        int count = _module?.Samples.Count ?? 0;
        bool[] seen = new bool[count + 1];
        int unique = 0;

        for (int channel = 0; channel < (_module?.ChannelCount ?? 0); channel++)
        {
            if (!_engine.TryGetChannelState(channel, out ChannelState state))
                continue;
            if (!state.Active || state.Muted || state.Volume <= 0) continue;

            int index = state.SampleNumber;
            if (index > 0 && index <= count && !seen[index])
            {
                seen[index] = true;
                unique++;
            }
        }

        if (unique == 0) return [];
        int[] result = new int[unique];
        int n = 0;
        for (int i = 1; i <= count; i++)
        {
            if (seen[i]) result[n++] = i;
        }
        return result;
    }

    /// <summary>
    /// Number of times each sample slot is triggered across the module's first
    /// pass. Notes without an instrument use the channel's last one; XM
    /// instruments resolve through their keymap. Returns one entry per
    /// non-empty sample: index, name, count.
    /// </summary>
    public Godot.Collections.Array<Godot.Collections.Dictionary> GetInstrumentPlayCounts()
    {
        var counts = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        if (_module == null) return counts;

        _instrumentPlayCounts ??= ComputeInstrumentPlayCounts(_module);
        for (int i = 0; i < _module.Samples.Count; i++)
        {
            TrackerSample sample = _module.Samples[i];
            if (sample.Length == 0) continue;

            counts.Add(new Godot.Collections.Dictionary
            {
                { "index", i + 1 },
                { "name", sample.Name ?? "" },
                { "count", _instrumentPlayCounts[i + 1] },
            });
        }
        return counts;
    }

    /// <summary>Whole-track play count for one sample slot (0 when empty/out of range).</summary>
    public int GetInstrumentPlayCount(int instrumentIndex)
    {
        if (_module == null || instrumentIndex <= 0 || instrumentIndex > _module.Samples.Count) return 0;
        _instrumentPlayCounts ??= ComputeInstrumentPlayCounts(_module);
        return _instrumentPlayCounts[instrumentIndex];
    }

    private static int[] ComputeInstrumentPlayCounts(TrackerModule module)
    {
        int[] counts = new int[module.Samples.Count + 1];
        int channels = module.ChannelCount;
        if (channels <= 0) return counts;

        int[] lastInstrument = new int[channels];

        foreach (RowTiming timing in Rosinante.Tracker.Playback.SongLength.Rows(module))
        {
            if (timing.Pattern < 0 || timing.Pattern >= module.Patterns.Count)
                continue;

            TrackerPattern pattern = module.Patterns[timing.Pattern];
            for (int channel = 0; channel < channels; channel++)
            {
                if (channel < module.ChannelMuted.Count && module.ChannelMuted[channel])
                    continue;
                if (!pattern.TryGetCell(timing.Row, channel, out TrackerCell cell))
                    continue;

                // Instrument-only cells change the sample an instrument-less note will use.
                if (cell.HasInstrument)
                    lastInstrument[channel] = cell.Instrument;

                if (!cell.HasNote || cell.Note >= TrackerCell.NoteCut)
                    continue;

                int instrument = cell.HasInstrument ? cell.Instrument : lastInstrument[channel];
                int sample = TrackerNoteMap.ResolveSample(module, instrument, cell.Note);
                if (sample <= 0 || sample > module.Samples.Count) continue;
                if (module.Samples[sample - 1].Length == 0) continue;
                counts[sample]++;
            }
        }

        return counts;
    }

    private void OnRowStarted(int order, int pattern, int row)
    {
        if (_module == null || _suppressRowEvents) return;

        // The initial pending event can coincide with the first row the new
        // engine processes on its first Read; emit each row once.
        if (order == _lastEmittedOrder && pattern == _lastEmittedPattern && row == _lastEmittedRow)
            return;
        _lastEmittedOrder = order;
        _lastEmittedPattern = pattern;
        _lastEmittedRow = row;

        if (pattern != _lastPattern)
        {
            _lastPattern = pattern;
            EmitSignal(SignalName.PatternChanged, order, pattern, row);
        }

        _lastRow = row;
        EmitSignal(SignalName.RowChanged, row, BuildRowNotes(order, pattern, row));
    }

    private Godot.Collections.Array<Godot.Collections.Dictionary> BuildRowNotes(int order, int pattern, int row)
    {
        var notes = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        if (_module == null || pattern < 0 || pattern >= _module.Patterns.Count)
            return notes;

        TrackerPattern data = _module.Patterns[pattern];
        int channels = _module.ChannelCount;

        for (int channel = 0; channel < channels; channel++)
        {
            if (GetChannelMute(channel)) continue;
            if (!data.TryGetCell(row, channel, out TrackerCell cell))
                continue;

            if (cell.HasInstrument)
                _channelInstrument[channel] = cell.Instrument;

            if (!cell.HasNote) continue;

            bool noteCut = cell.Note == TrackerCell.NoteCut;
            bool noteOff = cell.Note == TrackerCell.NoteFade;
            bool mute = noteCut || noteOff;

            int openMptNote = mute ? 0 : cell.Note;
            int displayNote = mute ? 0 : openMptNote - 1;

            int instrument = cell.HasInstrument ? cell.Instrument : _channelInstrument[channel];
            int sampleSlot = mute ? 0 : TrackerNoteMap.ResolveSample(_module, instrument, openMptNote);
            TrackerSample? sample = sampleSlot > 0 && sampleSlot <= _module.Samples.Count
                ? _module.Samples[sampleSlot - 1]
                : null;

            double frequency = 0;
            double duration = 0;
            bool looping = false;
            if (!mute && sample is not null)
            {
                frequency = TrackerNoteMap.Frequency(_module, sample, openMptNote);
                looping = sample.HasLoop;
                if (looping)
                {
                    duration = -1.0;
                }
                else if (frequency > 0)
                {
                    duration = sample.Length * sample.C5Speed / frequency / MixRate;
                }
            }

            notes.Add(new Godot.Collections.Dictionary
            {
                { "channel", channel },
                { "order", order },
                { "pattern", pattern },
                { "row", row },
                { "note", mute ? (noteOff ? "OFF" : "CUT") : NoteName(displayNote) },
                { "note_number", mute ? 0 : displayNote },
                { "instrument", sampleSlot },
                { "instrument_name", sample?.Name ?? "" },
                { "frequency", frequency },
                { "duration", duration },
                { "looping", looping },
                { "volume", cell.HasVolume ? cell.Volume : sample?.Volume ?? 0 },
            });
        }

        return notes;
    }

    private static readonly string[] NoteNames =
        ["C-", "C#", "D-", "D#", "E-", "F-", "F#", "G-", "G#", "A-", "A#", "B-"];

    private static string NoteName(int note)
    {
        if (note < 0) note = 0;
        return NoteNames[note % 12] + (note / 12);
    }

    private void ResetRowState()
    {
        _lastRow = -1;
        _lastPattern = -1;
        _lastEmittedOrder = -1;
        _lastEmittedPattern = -1;
        _lastEmittedRow = -1;
        Array.Clear(_channelInstrument);
    }

    private void ReleasePlayback()
    {
        _playback?.Dispose();
        _playback = null;
    }

    private void DetachEngine()
    {
        if (_engine is not null)
        {
            _engine.RowStarted -= OnRowStarted;
            _engine.Dispose();
            _engine = null;
        }

        _module = null;
    }

    /// <summary>Stops and restarts the generator, flushing the queued audio.</summary>
    private bool RecreatePlayback(bool paused)
    {
        if (Playing) Stop();
        ReleasePlayback();
        Play();
        _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
        if (_playback == null)
        {
            GD.PushError("Tracker: the audio generator is unavailable after a stream restart.");
            return false;
        }

        // Prime before unmuting (see PlaySong) so seeking does not count as an
        // underrun; leave the stream paused when the caller was paused.
        StreamPaused = true;
        FillAvailable();
        StreamPaused = paused;
        return true;
    }

    private void FillAvailable()
    {
        if (_playback == null || _frames.Length == 0) return;

        // A seek/restart leaves the target row already processed by the engine;
        // report it before the first chunk that will make it audible.
        if (_pendingRowEvent)
        {
            _pendingRowEvent = false;
            if (_engine is not null)
                OnRowStarted(_engine.CurrentOrder, _engine.CurrentPattern, _engine.CurrentRow);
        }

        // Keep the ring buffer topped up. Pushing full chunks keeps the reusable
        // frame array exactly sized, so the hot path allocates nothing.
        int guard = 0;
        while (_playback.GetFramesAvailable() >= _frames.Length && guard++ < 128)
        {
            if (!PushChunk()) return;
        }
    }

    private bool PushChunk()
    {
        if (_engine == null || _playback == null) return false;

        int frames = _engine.Read(_pcm);
        if (frames == 0)
        {
            // With repeat enabled the engine wraps internally and keeps
            // producing; a zero read is therefore a real end-of-song.
            if (!Loop)
            {
                FinishSong();
                return false;
            }

            Array.Clear(_pcm, 0, _pcm.Length);
        }
        else if (frames < _frames.Length)
        {
            Array.Clear(_pcm, frames * 2, _pcm.Length - frames * 2);
        }

        TrackerAudio.ToFrames(_pcm, _frames, frames);
        _playback.PushBuffer(_frames);
        return true;
    }

    private void FinishSong()
    {
        _ended = true;
        SetProcess(false);
        StreamPaused = true;
        // AudioStreamPlayer's own "finished" signal; the generator itself never ends.
        EmitSignal(AudioStreamPlayer.SignalName.Finished);
    }
}
