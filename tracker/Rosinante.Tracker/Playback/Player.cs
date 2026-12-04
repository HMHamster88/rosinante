using System;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;

namespace Rosinante.Tracker.Playback;

public readonly record struct ChannelState(
    int Note,
    int Instrument,
    int Period,
    int Volume,
    int Pan,
    bool Active,
    long Position,
    int EffectivePeriod,
    int SampleNumber,
    bool Muted);

/// <summary>
/// Scalar tracker player. M3/M4 scope: ProTracker and Scream Tracker 3 effect
/// sets on a period-based channel model.
///
/// Tick semantics follow OpenMPT: row effects run on tick 0, slides and
/// vibrato/tremolo/arpeggio on ticks 1..speed-1, and a tempo change takes effect
/// after the row's first tick.
/// </summary>
public sealed class Player
{
    private const int RowsPerPattern = 64;

    private readonly TrackerModule _module;
    private readonly int _sampleRate;
    private readonly Voice[] _voices;
    private readonly Voice[] _virtualVoices;
    private readonly bool[] _channelMuted;

    private int _order;
    private int _row;
    private int _nextOrder;
    private int _pattern;
    private int _patternRows = RowsPerPattern;
    private int _speed;
    private int _tempo;
    private int _tick;
    private int _rowTicks = 1;
    private bool _started;
    private bool _ended;
    private bool _repeat;

    private int _patternDelay;
    private int _frameDelay;
    private bool _rowBreakSet;
    private bool _rowJumpSet;
    private bool _jumpPending;
    private int _pendingOrder;
    private int _pendingRow;
    private int _loopJumpRow = -1;
    private readonly int[] _loopStart;
    private readonly int[] _loopCount;
    private int _globalVolume;

    private double _framesUntilTick;
    private double _nextTickSamples;
    private long _renderedFrames;
    private double _positionOffsetSeconds;
    private uint _randomState = 0x9E3779B9;

    /// <summary>
    /// Raised once when a row's tick 0 has been processed, before its audio is
    /// mixed. The game uses this to emit note events exactly when a row is
    /// generated (never dropped, even for very short rows).
    /// </summary>
    public event Action<int, int, int>? RowStarted;

    public Player(TrackerModule module, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (module.OrderList.Count == 0)
            throw new ArgumentException("module has no orders", nameof(module));

        _module = module;
        _sampleRate = sampleRate;
        _voices = new Voice[Math.Max(1, module.ChannelCount)];
        // IT NNA voices: software channels beyond the pattern channels.
        _virtualVoices = new Voice[Math.Max(16, Math.Min(192, _voices.Length * 4))];
        for (int i = 0; i < _virtualVoices.Length; i++)
            _virtualVoices[i].Clear();
        _channelMuted = new bool[_voices.Length];
        for (int i = 0; i < _channelMuted.Length && i < module.ChannelMuted.Count; i++)
            _channelMuted[i] = module.ChannelMuted[i];
        _loopStart = new int[_voices.Length];
        _loopCount = new int[_voices.Length];
        _globalVolume = module.InitialGlobalVolume;
        DurationSeconds = SongLength.Seconds(module, sampleRate);
        ResetTo(0, 0);
    }

    public int SampleRate => _sampleRate;
    public double DurationSeconds { get; }
    public bool Ended => _ended && !_repeat;

    public int CurrentOrder => _order;
    public int CurrentPattern => _pattern;
    public int CurrentRow => _row;
    public int CurrentSpeed => _speed;
    public int CurrentTempo => _tempo;
    public double PositionSeconds => _positionOffsetSeconds + _renderedFrames / (double)_sampleRate;

    public void SetRepeat(bool repeat) => _repeat = repeat;

    public bool TryGetChannelState(int channel, out ChannelState state)
    {
        if ((uint)channel >= (uint)_voices.Length)
        {
            state = default;
            return false;
        }

        ref Voice voice = ref _voices[channel];
        state = new ChannelState(
            voice.Note,
            voice.Instrument,
            voice.Period,
            Math.Clamp(voice.Volume + voice.TremoloDelta, 0, 64),
            voice.Pan,
            voice.Active,
            voice.Position >> 32,
            voice.EffectivePeriod,
            voice.SampleNumber,
            _channelMuted[channel]);
        return true;
    }

    /// <summary>Mutes one channel without stopping it; the mixer skips its output.</summary>
    public void SetChannelMute(int channel, bool muted)
    {
        if ((uint)channel < (uint)_channelMuted.Length)
            _channelMuted[channel] = muted;
    }

    public bool GetChannelMute(int channel) =>
        (uint)channel < (uint)_channelMuted.Length && _channelMuted[channel];

    public void SeekToOrderRow(int order, int row)
    {
        int targetOrder = Math.Clamp(order, 0, _module.OrderList.Count - 1);
        int pattern = _module.OrderList[targetOrder];
        int rows = pattern >= 0 && pattern < _module.Patterns.Count
            ? _module.Patterns[pattern].RowCount
            : RowsPerPattern;
        ResetTo(targetOrder, Math.Clamp(row, 0, Math.Max(0, rows - 1)));
    }

    /// <summary>
    /// Row-level seek with an explicit display position. The row is the seek
    /// granularity; <paramref name="startSeconds"/> places the playhead at the
    /// requested time within that row's start for transport display.
    /// </summary>
    public void SeekToOrderRow(int order, int row, double startSeconds)
    {
        SeekToOrderRow(order, row);
        _positionOffsetSeconds = Math.Clamp(startSeconds, 0, DurationSeconds);
    }

    /// <summary>
    /// Row-level seek with the speed/tempo in effect at the target. A plain
    /// seek uses the module defaults, which can change the row rate.
    /// </summary>
    public void SeekToOrderRow(int order, int row, int speed, int tempo)
    {
        SeekToOrderRow(order, row);
        if (speed > 0) _speed = speed;
        if (tempo > 0) _tempo = tempo;
    }

    /// <summary>Row-level seek with display position and row speed/tempo.</summary>
    public void SeekToOrderRow(int order, int row, double startSeconds, int speed, int tempo)
    {
        SeekToOrderRow(order, row, startSeconds);
        if (speed > 0) _speed = speed;
        if (tempo > 0) _tempo = tempo;
    }

    public int Read(Span<float> destination)
    {
        int requested = destination.Length / 2;
        int frame = 0;

        for (; frame < requested; frame++)
        {
            if (_ended)
            {
                if (!_repeat)
                    break;
                Restart();
            }

            if (_framesUntilTick <= 0)
            {
                if (!_started)
                {
                    Start();
                }
                else
                {
                    AdvanceTick();
                    if (_ended)
                    {
                        if (!_repeat)
                            break;
                        Restart();
                    }
                }
            }

            MixFrame(out float left, out float right);
            destination[frame * 2] = left;
            destination[frame * 2 + 1] = right;

            _framesUntilTick -= 1;
            _renderedFrames++;
        }

        return frame;
    }

    private void Start()
    {
        _started = true;
        _tick = 0;

        int firstTickTempo = _tempo;
        ProcessRow();
        _nextTickSamples = TickSamples(firstTickTempo);
        _framesUntilTick = _nextTickSamples;
    }

    private void AdvanceTick()
    {
        _tick++;
        if (_tick >= _rowTicks)
        {
            _tick = 0;
            AdvanceRow();
            if (_ended)
                return;

            int firstTickTempo = _tempo;
            ProcessRow();
            _nextTickSamples = TickSamples(firstTickTempo);
        }
        else
        {
            ProcessTick();
            _nextTickSamples = TickSamples(_tempo);
        }

        _framesUntilTick = _nextTickSamples;
    }

    private double TickSamples(int tempo) =>
        // OpenMPT's classic tempo: Util::muldiv(rate, 5, tempo * 2), which truncates.
        ((long)_sampleRate * 5) / (tempo * 2L);

    private void AdvanceRow()
    {
        if (_loopJumpRow >= 0)
        {
            _row = _loopJumpRow;
            _loopJumpRow = -1;
        }
        else if (_jumpPending)
        {
            // SongLength/OpenMPT's "song length" ends on the first backward
            // jump. Only a looping player continues through it.
            if (!_repeat && _pendingOrder <= _order)
            {
                _jumpPending = false;
                _ended = true;
                return;
            }

            _order = _pendingOrder;
            _row = _pendingRow;
            _jumpPending = false;
            if (!ResolveOrder())
                return;
        }
        else
        {
            _row++;
            if (_row >= _patternRows)
            {
                _order = _nextOrder;
                _row = 0;
                if (!ResolveOrder())
                    return;
            }
        }

        _pattern = _module.OrderList[_order];
        _patternRows = (_pattern >= 0 && _pattern < _module.Patterns.Count)
            ? _module.Patterns[_pattern].RowCount
            : RowsPerPattern;
        _nextOrder = _order + 1;
    }

    /// <summary>Skips S3M "++" markers and stops at the end of the order list.</summary>
    private bool ResolveOrder()
    {
        while (_order >= 0 && _order < _module.OrderList.Count)
        {
            int pattern = _module.OrderList[_order];
            if (pattern == 0xFE)
            {
                _order++;
                continue;
            }

            if (pattern >= _module.Patterns.Count)
            {
                _ended = true;
                return false;
            }

            return true;
        }

        _ended = true;
        return false;
    }

    private void ProcessRow()
    {
        if (_pattern < 0 || _pattern >= _module.Patterns.Count)
        {
            _ended = true;
            return;
        }

        _rowBreakSet = false;
        _rowJumpSet = false;
        _frameDelay = 0;
        for (int channel = 0; channel < _voices.Length; channel++)
            _voices[channel].ResetRow();

        for (int channel = 0; channel < _voices.Length; channel++)
        {
            if (!_module.Patterns[_pattern].TryGetCell(_row, channel, out TrackerCell cell))
                continue;
            ApplyRowCell(channel, cell);
        }

        _rowTicks = Math.Max(1, (_speed + _frameDelay) * (_patternDelay + 1));
        _patternDelay = 0;
        _frameDelay = 0;

        if (_module.Style == TrackerStyle.ImpulseTracker)
        {
            // IT envelope positions advance on every tick, including tick 0.
            // New notes already evaluated their first point in TriggerNote.
            for (int channel = 0; channel < _voices.Length; channel++)
            {
                ref Voice voice = ref _voices[channel];
                if (voice.Active)
                {
                    voice.VolumeEnvTick++;
                    voice.PanEnvTick++;
                    voice.PitchEnvTick++;
                }
            }
            for (int i = 0; i < _virtualVoices.Length; i++)
            {
                ref Voice voice = ref _virtualVoices[i];
                if (voice.Active)
                {
                    voice.VolumeEnvTick++;
                    voice.PanEnvTick++;
                    voice.PitchEnvTick++;
                }
            }
        }

        for (int channel = 0; channel < _voices.Length; channel++)
        {
            UpdateIncrement(ref _voices[channel]);
            UpdateEnvelopes(ref _voices[channel], GetInstrument(_voices[channel].Instrument));
        }
        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            ref Voice voice = ref _virtualVoices[i];
            if (!voice.Active)
                continue;
            UpdateEnvelopes(ref voice, GetInstrument(voice.Instrument));
        }

        RowStarted?.Invoke(_order, _pattern, _row);
    }

    private void ApplyRowCell(int channel, in TrackerCell cell)
    {
        ref Voice voice = ref _voices[channel];

        bool tonePorta = cell.Effect is TrackerEffect.TonePortamento
            or TrackerEffect.TonePortamentoVolumeSlide;
        bool delayed = (cell.Effect == TrackerEffect.ModCommandExtended
                && (cell.EffectParam >> 4) == 0x0D
                && (cell.EffectParam & 0x0F) != 0)
            || (cell.Effect == TrackerEffect.S3MCommandExtended
                && (cell.EffectParam >> 4) == 0x0D
                && (cell.EffectParam & 0x0F) != 0);

        // 9xx/Oxx applies to a note on the same row; 900/O00 recalls the
        // per-channel memory. A note without the command always starts at 0.
        int noteOffset = 0;
        if (cell.Effect == TrackerEffect.SampleOffset)
        {
            noteOffset = cell.EffectParam != 0 ? cell.EffectParam * 256 : voice.SampleOffset;
            if (cell.EffectParam != 0)
                voice.SampleOffset = noteOffset;
        }

        // IT volume-column offset (223..232) starts the sample at value * 256.
        if (_module.Style == TrackerStyle.ImpulseTracker
            && cell.HasVolumeColumn
            && (cell.VolumeColumn & 0x0F) == ItVolumeColumn.Offset
            && cell.Effect != TrackerEffect.SampleOffset)
        {
            noteOffset = (cell.VolumeColumn >> 4) * 256;
        }

        // IT SAx adds a 64K offset to the sample start (Oxx + SAx combine).
        if (cell.Effect == TrackerEffect.S3MCommandExtended
            && (cell.EffectParam >> 4) == 0x0A)
        {
            noteOffset += (cell.EffectParam & 0x0F) << 16;
        }

        if (cell.HasNote)
        {
            if (cell.Note == TrackerCell.NoteCut)
            {
                voice.Volume = 0;
                voice.Active = false;
            }
            else if (cell.Note == TrackerCell.NoteFade)
            {
                KeyOffVoice(ref voice);
            }
            else if (delayed)
            {
                voice.NoteDelay = cell.EffectParam & 0x0F;
                voice.NoteDelayNote = cell.Note;
                voice.NoteDelayInstrument = cell.Instrument;
                voice.NoteDelayOffset = noteOffset;
            }
            else if (tonePorta)
            {
                TrackerInstrument? targetInstrument = GetInstrument(
                    cell.Instrument != 0 ? cell.Instrument : voice.Instrument);
                int targetNote = MapNote(targetInstrument, cell.Note);
                voice.Note = targetNote;
                voice.RealNote = cell.Note;
                voice.TargetPeriod = PeriodForNote(targetNote, voice);

                if (!voice.Active)
                    TriggerNote(channel, ref voice, cell.Note, cell.Instrument, noteOffset);
                // While the sample keeps playing, tone portamento does not reload
                // the instrument or its volume (OpenMPT/ST3 NoteChange).
            }
            else
            {
                TriggerNote(channel, ref voice, cell.Note, cell.Instrument, noteOffset);
            }
        }
        else if (cell.HasInstrument)
        {
            SetInstrument(ref voice, cell.Instrument, voice.Note != 0 ? voice.Note : 61);
            if (voice.Note != 0 && voice.Sample is not null)
            {
                voice.Period = PeriodForNote(voice.Note, voice);
                voice.TargetPeriod = voice.Period;
            }
        }

        // S3M stores its volume column in Volume (0..64), and it applies on
        // every row - including volume-only rows with no note. Ignoring those
        // rows made notes sustain through "volume 0" cells.
        if (cell.HasVolume)
            voice.Volume = cell.Volume;
        if (cell.HasPan)
            voice.Pan = cell.Pan;
        if (cell.HasVolumeColumn)
            ApplyVolumeColumn(ref voice, cell.VolumeColumn);

        switch (cell.Effect)
        {
            case TrackerEffect.SetVolume:
                voice.Volume = Math.Min((int)cell.EffectParam, 64);
                break;

            case TrackerEffect.SetSpeed:
                if (cell.EffectParam > 0)
                    _speed = cell.EffectParam;
                break;

            case TrackerEffect.SetTempo:
                if (cell.EffectParam >= 0x20)
                    _tempo = cell.EffectParam;
                break;

            case TrackerEffect.PatternBreak:
                _jumpPending = true;
                _rowBreakSet = true;
                _pendingRow = cell.EffectParam & 0x3F;
                if (!_rowJumpSet)
                    _pendingOrder = _nextOrder;
                break;

            case TrackerEffect.PositionJump:
                _jumpPending = true;
                _rowJumpSet = true;
                _pendingOrder = cell.EffectParam;
                if (!_rowBreakSet)
                    _pendingRow = 0;
                break;

            case TrackerEffect.PortamentoUp:
                ApplyPortamentoRow(ref voice, cell.EffectParam, up: true);
                break;

            case TrackerEffect.PortamentoDown:
                ApplyPortamentoRow(ref voice, cell.EffectParam, up: false);
                break;

            case TrackerEffect.ExtraFinePortamentoUpDown:
                ApplyExtraFinePorta(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.TonePortamento:
                ApplyTonePortamentoRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.TonePortamentoVolumeSlide:
                ApplyTonePortamentoRow(ref voice, 0);
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.Vibrato:
                ApplyVibratoRow(ref voice, cell.EffectParam, fine: false);
                break;

            case TrackerEffect.FineVibrato:
                ApplyVibratoRow(ref voice, cell.EffectParam, fine: true);
                break;

            case TrackerEffect.VibratoVolumeSlide:
                ApplyVibratoRow(ref voice, 0, fine: false);
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.Tremolo:
                ApplyTremoloRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.VolumeSlide:
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.SampleOffset:
                break;

            case TrackerEffect.Arpeggio:
                if (cell.EffectParam != 0)
                    voice.ArpeggioParam = cell.EffectParam;
                voice.RowArpeggio = voice.ArpeggioParam != 0;
                break;

            case TrackerEffect.Retrigger:
                voice.RetrigInterval = cell.EffectParam & 0x0F;
                break;

            case TrackerEffect.KeyOff:
                KeyOffVoice(ref voice);
                break;

            case TrackerEffect.Panning8:
                voice.Pan = _module.Style == TrackerStyle.ScreamTracker
                    ? Math.Min((int)cell.EffectParam, 0x80) * 2
                    : Math.Clamp((int)cell.EffectParam, 0, 255);
                break;

            case TrackerEffect.PanningSlide:
                ApplyPanningSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.ChannelVolume:
                voice.ChannelVolume = Math.Clamp((int)cell.EffectParam, 0, 64);
                break;

            case TrackerEffect.ChannelVolumeSlide:
                ApplyChannelVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.GlobalVolume:
                int globalParam = _module.Style == TrackerStyle.ImpulseTracker
                    ? cell.EffectParam / 2
                    : cell.EffectParam;
                _globalVolume = Math.Clamp(globalParam, 0, 64);
                break;

            case TrackerEffect.Panbrello:
            case TrackerEffect.GlobalVolumeSlide:
                break;

            case TrackerEffect.Midi:
                if (_module.Style == TrackerStyle.ImpulseTracker)
                    ApplyFilterMacro(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.ModCommandExtended:
                ApplyModExtended(channel, ref voice, cell.EffectParam);
                break;

            case TrackerEffect.S3MCommandExtended:
                ApplyS3MExtended(channel, ref voice, cell.EffectParam);
                break;
        }
    }

    private void ApplyPortamentoRow(ref Voice voice, byte param, bool up)
    {
        // S3M/IT combine fine slides into E/F: F0x/Exx is fine, FEx/EFx extra fine.
        if (_module.Style is TrackerStyle.ScreamTracker or TrackerStyle.ImpulseTracker
            && param >= 0xE0)
        {
            int value = param & 0x0F;
            if (value == 0)
                return;

            bool extraFine = param < 0xF0;
            int delta = extraFine ? value : value * 4;
            voice.Period = ClampPeriod(voice.Period + (up ? -delta : delta), voice);
            return;
        }

        if (up)
        {
            if (param != 0)
                voice.PortaUpSpeed = param;
            voice.RowPortaUp = voice.PortaUpSpeed != 0;
        }
        else
        {
            if (param != 0)
                voice.PortaDownSpeed = param;
            voice.RowPortaDown = voice.PortaDownSpeed != 0;
        }
    }

    private void ApplyExtraFinePorta(ref Voice voice, byte param)
    {
        int direction = (param >> 4) & 0x0F;
        int value = param & 0x0F;

        if (direction == 0x1)
        {
            if (value != 0)
                voice.ExtraFinePortaUpMemory = value;
            else
                value = voice.ExtraFinePortaUpMemory;
            if (value != 0 && voice.Period != 0)
                voice.Period = ClampPeriod(voice.Period - value, voice);
        }
        else if (direction == 0x2)
        {
            if (value != 0)
                voice.ExtraFinePortaDownMemory = value;
            else
                value = voice.ExtraFinePortaDownMemory;
            if (value != 0 && voice.Period != 0)
                voice.Period = ClampPeriod(voice.Period + value, voice);
        }
    }

    private void ApplyTonePortamentoRow(ref Voice voice, byte param)
    {
        if (param != 0)
            voice.TonePortaSpeed = param;
        voice.RowTonePorta = voice.TonePortaSpeed != 0;
        if (voice.TargetPeriod == 0)
            voice.TargetPeriod = voice.Period;
    }

    private void ApplyVibratoRow(ref Voice voice, byte param, bool fine)
    {
        int depth = param & 0x0F;
        int speed = (param >> 4) & 0x0F;
        if (depth != 0)
            voice.VibratoDepth = fine ? depth : depth * 4;
        if (speed != 0)
            voice.VibratoSpeed = speed;
        voice.RowVibrato = voice.VibratoDepth != 0;
    }

    private void ApplyTremoloRow(ref Voice voice, byte param)
    {
        int depth = param & 0x0F;
        int speed = (param >> 4) & 0x0F;
        if (depth != 0)
            voice.TremoloDepth = depth << 2;
        if (speed != 0)
            voice.TremoloSpeed = speed;
        voice.RowTremolo = voice.TremoloDepth != 0;
    }

    /// <summary>
    /// MOD: high nibble wins, plain slides on ticks 1..n.
    /// S3M: low nibble wins, and DxF/DFx are fine slides on tick 0.
    /// </summary>
    private void ApplyVolumeSlideRow(ref Voice voice, byte param)
    {
        if (_module.Style is TrackerStyle.ScreamTracker or TrackerStyle.ImpulseTracker)
        {
            int low = param & 0x0F;
            int high = (param >> 4) & 0x0F;

            if (low == 0x0F && high != 0)
            {
                voice.Volume = Math.Min(64, voice.Volume + high);
                return;
            }

            if (high == 0x0F && low != 0)
            {
                voice.Volume = Math.Max(0, voice.Volume - low);
                return;
            }

            if (param != 0)
                voice.VolumeSlideParam = param;
            voice.RowVolumeSlide = voice.VolumeSlideParam != 0;
            return;
        }

        int value = (param & 0xF0) != 0 ? param & 0xF0 : param & 0x0F;
        if (value != 0)
            voice.VolumeSlideParam = value;
        voice.RowVolumeSlide = voice.VolumeSlideParam != 0;
    }

    private void ApplyChannelVolumeSlideRow(ref Voice voice, byte param)
    {
        if (param == 0)
        {
            voice.RowChannelVolumeSlide = voice.ChannelVolumeSlideParam != 0;
            return;
        }

        int low = param & 0x0F;
        int high = (param >> 4) & 0x0F;

        // S3M/IT fine forms: xF is fine up, Fx is fine down.
        if (low == 0x0F && high != 0)
        {
            voice.ChannelVolume = Math.Min(64, voice.ChannelVolume + high);
            return;
        }

        if (high == 0x0F && low != 0)
        {
            voice.ChannelVolume = Math.Max(0, voice.ChannelVolume - low);
            return;
        }

        voice.ChannelVolumeSlideParam = param;
        voice.RowChannelVolumeSlide = true;
    }

    private void ApplyPanningSlideRow(ref Voice voice, byte param)
    {
        // IT/S3M panning slide memory.
        if (param != 0)
            voice.PanSlideParam = param;
        else
            param = (byte)voice.PanSlideParam;

        int low = param & 0x0F;
        int high = (param >> 4) & 0x0F;

        // Fine forms apply on tick 0 only.
        if (low == 0x0F && high != 0)
        {
            voice.Pan = Math.Clamp(voice.Pan - high / 4, 0, 255);
            return;
        }

        if (high == 0x0F && low != 0)
        {
            voice.Pan = Math.Clamp(voice.Pan + low * 4, 0, 255);
            return;
        }

        voice.RowPanSlide = param != 0;
    }

    private void ApplyModExtended(int channel, ref Voice voice, byte param)
    {
        int command = param & 0xF0;
        int value = param & 0x0F;

        switch (command)
        {
            case 0x10:
                if (value != 0 && voice.Period != 0)
                    voice.Period = ClampPeriod(voice.Period - value * 4, voice);
                break;

            case 0x20:
                if (value != 0 && voice.Period != 0)
                    voice.Period = ClampPeriod(voice.Period + value * 4, voice);
                break;

            case 0x40:
                voice.VibratoType = value & 0x07;
                break;

            case 0x50:
                voice.FineTune = value >= 8 ? value - 16 : value;
                if (voice.Note != 0)
                {
                    voice.Period = PeriodForNote(voice.Note, voice);
                    voice.TargetPeriod = voice.Period;
                }
                break;

            case 0x60:
                ApplyPatternLoop(channel, value);
                break;

            case 0x70:
                voice.TremoloType = value & 0x07;
                break;

            case 0x80:
                voice.Pan = value * 17;
                break;

            case 0x90:
                voice.RetrigInterval = value;
                break;

            case 0xA0:
                voice.Volume = Math.Min(64, voice.Volume + value);
                break;

            case 0xB0:
                voice.Volume = Math.Max(0, voice.Volume - value);
                break;

            case 0xC0:
                if (value == 0)
                    voice.Volume = 0;
                else
                    voice.CutTick = value;
                break;

            case 0xE0:
                _patternDelay = Math.Max(_patternDelay, value);
                break;
        }
    }

    private void ApplyS3MExtended(int channel, ref Voice voice, byte param)
    {
        int command = param >> 4;
        int value = param & 0x0F;

        switch (command)
        {
            case 0x3:
                voice.VibratoType = value & 0x07;
                break;
            case 0x4:
                voice.TremoloType = value & 0x07;
                break;

            case 0x6:
                // S6x: fine pattern delay, in ticks.
                _frameDelay += value;
                break;

            case 0x7:
                ApplyInstrumentControl(channel, ref voice, value);
                break;

            case 0x8:
                voice.Pan = value * 17;
                break;

            case 0x9:
                ApplySurround(ref voice, value);
                break;

            case 0xB:
                ApplyPatternLoop(channel, value);
                break;

            case 0xC:
                if (value == 0)
                    voice.Volume = 0;
                else
                    voice.CutTick = value;
                break;

            case 0xE:
                _patternDelay = Math.Max(_patternDelay, value);
                break;
        }
    }

    private void ApplySurround(ref Voice voice, int value)
    {
        switch (value)
        {
            case 0x0:
                voice.Surround = false;
                break;
            case 0x1:
                voice.Surround = true;
                voice.Pan = 128;
                break;
            case 0xE:
                voice.LoopBackwards = false;
                break;
            case 0xF:
                voice.LoopBackwards = true;
                break;
        }
    }

    private void ApplyFilterMacro(ref Voice voice, byte param)
    {
        if (param <= 0x7F)
            voice.FilterCutoff = param;
        else if (param <= 0x8F)
            voice.FilterResonance = (param & 0x0F) * 8;
        else
            return;
        RebuildFilter(ref voice, reset: false);
    }

    private void RebuildFilter(ref Voice voice, bool reset)
    {
        int cutoff = Math.Clamp(voice.FilterCutoff, 0, 127);
        int resonance = Math.Clamp(voice.FilterResonance, 0, 127);
        int envModifier = Math.Clamp(voice.FilterEnvModifier, -256, 256);
        int computedCutoff = cutoff * (envModifier + 256) / 256;

        // IT only filters when the cutoff is not fully open or resonance is set.
        if (resonance == 0 && computedCutoff >= 254)
        {
            voice.FilterEnabled = false;
            if (reset)
            {
                voice.FilterY0 = 0;
                voice.FilterY1 = 0;
            }
            return;
        }

        voice.FilterEnabled = true;

        double damping = Math.Pow(10.0, -resonance * (24.0 / 128.0) / 20.0);
        double frequency = CutOffToFrequency(cutoff, envModifier);
        frequency = Math.Clamp(frequency, 120.0, Math.Min(20000.0, _sampleRate * 0.5));
        double r = _sampleRate / (frequency * 2 * Math.PI);
        double d = damping * r + damping - 1.0;
        double e = r * r;
        double denominator = 1.0 + d + e;
        voice.FilterA0 = (float)(1.0 / denominator);
        voice.FilterB0 = (float)((d + e + e) / denominator);
        voice.FilterB1 = (float)(-e / denominator);

        if (reset)
        {
            voice.FilterY0 = 0;
            voice.FilterY1 = 0;
        }
    }

    private double CutOffToFrequency(int cutoff, int envModifier)
    {
        double computed = cutoff * (envModifier + 256.0);
        double range = _module.ExtendedFilterRange ? 20.0 : 24.0;
        return 110.0 * Math.Pow(2.0, 0.25 + computed / (range * 512.0));
    }

    private static float FilterSample(ref Voice voice, float sample)
    {
        float y0 = Math.Clamp(voice.FilterY0, -2f, 2f);
        float y1 = Math.Clamp(voice.FilterY1, -2f, 2f);
        float filtered = sample * voice.FilterA0 + y0 * voice.FilterB0 + y1 * voice.FilterB1;
        voice.FilterY1 = voice.FilterY0;
        voice.FilterY0 = filtered;
        return filtered;
    }

    private void ApplyInstrumentControl(int channel, ref Voice voice, int value)
    {
        switch (value)
        {
            case 0:
            case 1:
            case 2:
                for (int i = 0; i < _virtualVoices.Length; i++)
                {
                    ref Voice past = ref _virtualVoices[i];
                    if (!past.Active || past.MasterChannel != channel)
                        continue;
                    switch (value)
                    {
                        case 0: // cut
                            past.FadeOutVolume = 0;
                            past.Active = false;
                            break;
                        case 1: // note off
                            KeyOffVoice(ref past);
                            break;
                        case 2: // note fade
                            past.NoteFade = true;
                            break;
                    }
                }
                break;

            case 3:
            case 4:
            case 5:
            case 6:
                voice.NnaAction = (NewNoteAction)(value - 3);
                break;

            case 7:
                voice.VolumeEnvelopeOn = false;
                break;
            case 8:
                voice.VolumeEnvelopeOn = true;
                break;
            case 9:
                voice.PanEnvelopeOn = false;
                break;
            case 0xA:
                voice.PanEnvelopeOn = true;
                break;
            case 0xB:
                voice.PitchEnvelopeOn = false;
                break;
            case 0xC:
                voice.PitchEnvelopeOn = true;
                break;
        }
    }

    private void ApplyPatternLoop(int channel, int repeat)
    {
        if (repeat == 0)
        {
            _loopStart[channel] = _row;
            return;
        }

        if (_loopCount[channel] != 0)
        {
            _loopCount[channel]--;
            if (_loopCount[channel] == 0)
                return;
        }
        else
        {
            _loopCount[channel] = repeat;
        }

        if (_loopStart[channel] >= 0)
            _loopJumpRow = _loopStart[channel];
    }

    private void ProcessTick()
    {
        for (int channel = 0; channel < _voices.Length; channel++)
        {
            ref Voice voice = ref _voices[channel];

            if (voice.NoteDelay > 0 && _tick == voice.NoteDelay)
            {
                TriggerNote(channel, ref voice, voice.NoteDelayNote, voice.NoteDelayInstrument, voice.NoteDelayOffset);
                voice.NoteDelay = 0;
            }

            if (voice.CutTick >= 0 && _tick == voice.CutTick)
                voice.Volume = 0;

            if (voice.RetrigInterval > 0 && _tick % voice.RetrigInterval == 0)
            {
                voice.Position = 0;
                voice.LoopBackwards = false;
            }

            if (voice.RowPortaUp)
                voice.Period -= voice.PortaUpSpeed * 4;
            if (voice.RowPortaDown)
                voice.Period += voice.PortaDownSpeed * 4;
            if (voice.RowTonePorta && voice.TonePortaSpeed != 0)
            {
                int speed = voice.TonePortaSpeed * 4;
                if (voice.Period < voice.TargetPeriod)
                    voice.Period = Math.Min(voice.TargetPeriod, voice.Period + speed);
                else if (voice.Period > voice.TargetPeriod)
                    voice.Period = Math.Max(voice.TargetPeriod, voice.Period - speed);
            }

            if (voice.Period != 0)
                voice.Period = ClampPeriod(voice.Period, voice);

            if (voice.RowVolumeSlide)
                ApplyVolumeSlideTick(ref voice);

            if (voice.RowChannelVolumeSlide)
            {
                int slide = voice.ChannelVolumeSlideParam;
                int up = (slide >> 4) & 0x0F;
                int down = slide & 0x0F;
                if (down != 0)
                    voice.ChannelVolume -= down;
                else
                    voice.ChannelVolume += up;
                voice.ChannelVolume = Math.Clamp(voice.ChannelVolume, 0, 64);
            }

            if (voice.RowPanSlide)
            {
                int slide = voice.PanSlideParam;
                int low = slide & 0x0F;
                int high = (slide >> 4) & 0x0F;
                int delta = low != 0 && high == 0 ? low * 4 : -(high / 4);
                voice.Pan = Math.Clamp(voice.Pan + delta, 0, 255);
            }

            if (voice.RowTremolo && voice.TremoloDepth != 0)
            {
                int delta = (ModEffectTables.Delta(voice.TremoloType, voice.TremoloPos) * voice.TremoloDepth) / 128;
                voice.TremoloDelta = delta;
                voice.TremoloPos += voice.TremoloSpeed;
            }
            else
            {
                voice.TremoloDelta = 0;
            }

            UpdateIncrement(ref voice);
            voice.VolumeEnvTick++;
            voice.PanEnvTick++;
            voice.PitchEnvTick++;
            UpdateEnvelopes(ref voice, GetInstrument(voice.Instrument));

            if (voice.RowVibrato)
                voice.VibratoPos += voice.VibratoSpeed;
        }

        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            ref Voice voice = ref _virtualVoices[i];
            if (!voice.Active)
                continue;

            UpdateIncrement(ref voice);
            voice.VolumeEnvTick++;
            voice.PanEnvTick++;
            voice.PitchEnvTick++;
            UpdateEnvelopes(ref voice, GetInstrument(voice.Instrument));
        }
    }

    private static void ApplyVolumeSlideTick(ref Voice voice)
    {
        int param = voice.VolumeSlideParam;
        int low = param & 0x0F;
        int high = (param >> 4) & 0x0F;
        if (low != 0)
            voice.Volume -= low;
        else
            voice.Volume += high;

        voice.Volume = Math.Clamp(voice.Volume, 0, 64);
    }

    private void UpdateIncrement(ref Voice voice)
    {
        if (!voice.Active || voice.Sample is null)
            return;

        if (_module.PitchMode == TrackerPitchMode.C5Speed)
        {
            voice.Increment = IncrementForNote(voice.Sample, voice.Note);
            ApplyPitchEnvelope(ref voice);
            if (_module.Style == TrackerStyle.ImpulseTracker)
                ApplyItAutoVibrato(ref voice);
            return;
        }

        int period = voice.Period;
        if (voice.RowArpeggio && voice.ArpeggioParam != 0)
        {
            int step = (_tick % 3) switch
            {
                1 => voice.ArpeggioParam >> 4,
                2 => voice.ArpeggioParam & 0x0F,
                _ => 0,
            };

            if (step != 0)
            {
                int note = Math.Clamp(voice.Note + step, 1, 120);
                int arpPeriod = PeriodForNote(note, voice);
                if (arpPeriod > 0)
                    period = arpPeriod;
            }
        }

        if (_tick > 0 && voice.RowVibrato && voice.VibratoDepth != 0)
        {
            int delta = (-ModEffectTables.Delta(voice.VibratoType, voice.VibratoPos) * voice.VibratoDepth) / 64;
            period += delta;
        }

        if (_module.Style == TrackerStyle.FastTracker2)
            period += XmAutoVibratoDelta(ref voice);

        period = ClampPeriod(period, voice);
        voice.EffectivePeriod = period;
        voice.Increment = IncrementForPeriod(period, voice.Sample);
        ApplyPitchEnvelope(ref voice);
        if (_module.Style == TrackerStyle.ImpulseTracker)
            ApplyItAutoVibrato(ref voice);
    }

    private static void ApplyItAutoVibrato(ref Voice voice)
    {
        TrackerSample? sample = voice.Sample;
        if (sample is null || sample.VibratoDepth <= 0 || sample.VibratoRate <= 0)
            return;

        int depth = voice.AutoVibDepth + sample.VibratoSweep;
        depth = Math.Min(depth, sample.VibratoDepth * 256);
        voice.AutoVibDepth = depth;
        int amplitude = depth / 256;

        int position = voice.AutoVibPos & 0xFF;
        voice.AutoVibPos += sample.VibratoRate;
        int delta = sample.VibratoType switch
        {
            1 => 64 - (position + 1) / 2,                 // ramp down
            2 => position < 128 ? 64 : 0,                 // square
            3 => ModEffectTables.Random[(position >> 2) & 0x3F] / 2, // random
            4 => (position + 1) / 2 - 64,                 // ramp up
            _ => ModEffectTables.ItSinus[position],       // sine
        };
        delta = delta * amplitude / 64;
        if (delta == 0)
            return;
        voice.Increment = Math.Max(1, (long)(voice.Increment * Math.Pow(2.0, delta / 768.0)));
    }

    private int XmAutoVibratoDelta(ref Voice voice)
    {
        TrackerInstrument? instrument = GetInstrument(voice.Instrument);
        if (instrument is null || instrument.VibratoDepth <= 0 || instrument.VibratoRate <= 0)
            return 0;

        int fullDepth = instrument.VibratoDepth * 256;
        if (instrument.VibratoSweep == 0)
        {
            voice.AutoVibDepth = fullDepth;
        }
        else if (!voice.KeyOff && voice.AutoVibDepth <= fullDepth)
        {
            voice.AutoVibDepth += Math.Max(1, fullDepth / instrument.VibratoSweep);
            if (voice.AutoVibDepth > fullDepth)
                voice.AutoVibDepth = fullDepth;
        }

        int position = voice.AutoVibPos & 0xFF;
        voice.AutoVibPos += instrument.VibratoRate;
        int delta = instrument.VibratoType switch
        {
            1 => (position & 128) != 0 ? 64 : -64,
            2 => ((0x40 + position / 2) & 0x7F) - 0x40,
            3 => ((0x40 - position / 2) & 0x7F) - 0x40,
            4 => ModEffectTables.Random[position & 0x3F],
            _ => -ModEffectTables.ItSinus[position],
        };

        int n = delta * voice.AutoVibDepth / 256;
        return n / 64;
    }

    private static void ApplyPitchEnvelope(ref Voice voice)
    {
        if (voice.PitchEnvelopeValue == 0)
            return;
        // IT pitch envelopes span +/- 32 semitones in 1/8-semitone steps; the
        // linear slide table has 192 steps per octave.
        double factor = Math.Pow(2.0, voice.PitchEnvelopeValue / 24.0);
        voice.Increment = Math.Max(1, (long)(voice.Increment * factor));
    }

    private void TriggerNote(int channel, ref Voice voice, int note, int instrument, int offsetFrames)
    {
        int incomingInstrument = instrument != 0 ? instrument : voice.Instrument;
        TrackerInstrument? incoming = GetInstrument(incomingInstrument);
        int mappedNote = MapNote(incoming, note);
        bool ignoredNote = incoming is not null
            && _module.Style == TrackerStyle.ImpulseTracker
            && KeySample(incoming, note) == 0;

        if (_module.Instruments.Count > 0)
            ApplyNoteActions(channel, ref voice, incomingInstrument, note, mappedNote);

        if (instrument != 0)
            SetInstrument(ref voice, instrument, note);
        else if (incoming is not null)
        {
            // Instrument mode: a note without an instrument number still picks
            // the sample from the current instrument's keymap.
            TrackerSample? keyedSample = ResolveSample(incomingInstrument, note, out int sampleNumber);
            if (keyedSample is not null)
            {
                voice.Sample = keyedSample;
                voice.SampleNumber = sampleNumber;
                voice.NnaAction = incoming.NewNoteAction;
                voice.FineTune = keyedSample.Finetune;
            }
        }

        if (note <= 0 || ignoredNote)
            return;

        voice.Note = mappedNote;
        voice.RealNote = note;
        TrackerSample? sample = voice.Sample;
        if (sample is null)
        {
            voice.Active = false;
            return;
        }

        TrackerInstrument? swingInstrument = GetInstrument(voice.Instrument);
        if (swingInstrument is not null)
            RollSwing(ref voice, swingInstrument);
        else
        {
            voice.VolumeSwing = 0;
            voice.PanSwing = 0;
        }

        voice.KeyOff = false;
        voice.NoteFade = false;
        TrackerInstrument? carried = GetInstrument(voice.Instrument);
        voice.VolumeEnvTick = CarryTick(carried?.VolumeEnvelope, voice.VolumeEnvTick);
        voice.PanEnvTick = CarryTick(carried?.PanningEnvelope, voice.PanEnvTick);
        voice.PitchEnvTick = CarryTick(carried?.PitchEnvelope, voice.PitchEnvTick);
        voice.FadeOutVolume = 65536;
        voice.VolumeEnvelopeValue = 64;
        voice.PanEnvelopeValue = -1;
        voice.PitchEnvelopeValue = 0;
        voice.LoopBackwards = false;
        voice.AutoVibPos = 0;
        voice.AutoVibDepth = 0;

        voice.Period = PeriodForNote(mappedNote, voice);
        voice.TargetPeriod = voice.Period;

        // S3M wraps offsets beyond the loop end back into the loop. IT resets
        // an out-of-range offset to the start (or clips to the end with old
        // effects). Starting silent there is audibly wrong on real IT tracks.
        if (_module.PitchMode == TrackerPitchMode.IT)
        {
            bool pastEnd = offsetFrames >= sample.Length
                || (sample.HasLoop && offsetFrames >= sample.LoopEnd);
            if (pastEnd)
                offsetFrames = _module.OldEffects ? sample.Length : 0;
        }
        else if (_module.Style == TrackerStyle.ScreamTracker && sample.HasLoop
            && offsetFrames >= sample.LoopEnd)
        {
            offsetFrames = (offsetFrames - sample.LoopStart) % sample.LoopLength + sample.LoopStart;
        }

        long position = (long)offsetFrames << 32;
        voice.Position = position;
        voice.Active = offsetFrames < sample.Length;
        voice.Increment = IncrementForPeriod(voice.Period, sample);
        UpdateEnvelopes(ref voice, GetInstrument(voice.Instrument));
        ApplyPitchEnvelope(ref voice);
    }

    private void SetInstrument(ref Voice voice, int instrument, int note)
    {
        voice.Instrument = instrument;
        TrackerInstrument? ins = GetInstrument(instrument);
        TrackerSample? sample = ResolveSample(instrument, note, out int sampleNumber);
        voice.Sample = sample;
        voice.SampleNumber = sampleNumber;
        voice.NnaAction = ins?.NewNoteAction ?? NewNoteAction.NoteCut;
        if (sample is null)
            return;

        int volume = sample.Volume;
        if (ins is not null)
            volume = (volume * ins.GlobalVolume + 32) / 64;
        voice.Volume = Math.Clamp(volume, 0, 64);

        // IT: sample panning takes precedence over instrument panning.
        if (sample.HasDefaultPan)
            voice.Pan = sample.DefaultPan;
        else if (ins is { HasDefaultPan: true })
            voice.Pan = ins.DefaultPan;
        voice.FineTune = sample.Finetune;

        if (ins is not null)
        {
            voice.VolumeEnvelopeOn = true;
            voice.PanEnvelopeOn = true;
            voice.PitchEnvelopeOn = true;
            voice.FilterCutoff = ins.FilterCutoffEnabled ? ins.FilterCutoff : 127;
            voice.FilterResonance = ins.FilterResonanceEnabled ? ins.FilterResonance : 0;
            voice.FilterEnvModifier = 256;
            RebuildFilter(ref voice, reset: true);
        }
    }

    private static int KeySample(TrackerInstrument instrument, int note)
    {
        if (note <= 0)
            return 0;
        int index = Math.Clamp(note - 1, 0, instrument.KeyMap.Length - 1);
        return instrument.KeyMap[index];
    }

    private static int MapNote(TrackerInstrument? instrument, int note)
    {
        if (instrument is null || note <= 0)
            return note;
        int index = Math.Clamp(note - 1, 0, instrument.NoteMap.Length - 1);
        return Math.Clamp(instrument.NoteMap[index], 1, TrackerInstrument.NoteCount);
    }

    private TrackerSample? ResolveSample(int instrument, int note, out int sampleNumber)
    {
        if (_module.Instruments.Count > 0
            && instrument >= 1 && instrument <= _module.Instruments.Count)
        {
            TrackerInstrument ins = _module.Instruments[instrument - 1];
            int sample = KeySample(ins, note);
            sampleNumber = sample;
            return sample > 0 ? _module.GetSample((byte)sample) : null;
        }

        sampleNumber = instrument;
        return _module.GetSample((byte)instrument);
    }

    private TrackerInstrument? GetInstrument(int instrument) =>
        _module.Instruments.Count > 0 && instrument >= 1 && instrument <= _module.Instruments.Count
            ? _module.Instruments[instrument - 1]
            : null;

    /// <summary>
    /// IT duplicate-note checks and new-note action: the outgoing note is moved
    /// to a virtual voice (or silenced) before the pattern channel is retriggered.
    /// </summary>
    private void ApplyNoteActions(int channel, ref Voice source, int instrument,
        int patternNote, int mappedNote)
    {
        TrackerInstrument? incoming = GetInstrument(instrument);
        int incomingSample = incoming is null ? 0 : KeySample(incoming, patternNote);

        CheckDuplicate(ref source, instrument, incomingSample, mappedNote);
        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            ref Voice candidate = ref _virtualVoices[i];
            if (candidate.Active && candidate.MasterChannel == channel)
                CheckDuplicate(ref candidate, instrument, incomingSample, mappedNote);
        }

        if (!source.Active || source.Sample is null)
            return;

        int slot = AllocateVirtualVoice();
        if (slot < 0)
        {
            source.Active = false;
            return;
        }

        Voice copy = source;
        copy.ResetRow();
        copy.MasterChannel = channel;
        copy.NoteDelay = 0;
        copy.NoteDelayNote = 0;
        copy.NoteDelayOffset = 0;
        copy.NoteDelayInstrument = 0;

        switch (source.NnaAction)
        {
            case NewNoteAction.NoteCut:
                copy.Active = false;
                copy.FadeOutVolume = 0;
                break;

            case NewNoteAction.NoteOff:
                KeyOffVoice(ref copy);
                break;

            case NewNoteAction.NoteFade:
                copy.NoteFade = true;
                break;
        }

        if (copy.Volume == 0)
            copy.FadeOutVolume = 0;

        source.Active = false;
        source.Position = 0;
        _virtualVoices[slot] = copy;
    }

    private void CheckDuplicate(ref Voice candidate, int instrument, int incomingSample,
        int mappedNote)
    {
        TrackerInstrument? candidateInstrument = GetInstrument(candidate.Instrument);
        if (candidateInstrument is null)
            return;

        bool duplicate = candidateInstrument.DuplicateCheckType switch
        {
            DuplicateCheckType.Note =>
                candidate.Note == mappedNote && candidate.Instrument == instrument,
            DuplicateCheckType.Sample =>
                candidate.SampleNumber == incomingSample && candidate.Instrument == instrument,
            DuplicateCheckType.Instrument => candidate.Instrument == instrument,
            _ => false,
        };
        if (!duplicate)
            return;

        switch (candidateInstrument.DuplicateNoteAction)
        {
            case DuplicateNoteAction.NoteCut:
                KeyOffVoice(ref candidate);
                candidate.Volume = 0;
                candidate.FadeOutVolume = 0;
                candidate.Active = false;
                break;

            case DuplicateNoteAction.NoteOff:
                KeyOffVoice(ref candidate);
                break;

            case DuplicateNoteAction.NoteFade:
                candidate.NoteFade = true;
                break;
        }
    }

    private int AllocateVirtualVoice()
    {
        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            if (!_virtualVoices[i].Active)
                return i;
        }

        int quietest = -1;
        long quietestVolume = long.MaxValue;
        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            ref Voice voice = ref _virtualVoices[i];
            long volume = (long)voice.Volume * Math.Max(1, voice.VolumeEnvelopeValue)
                * voice.FadeOutVolume / 65536;
            if (volume < quietestVolume)
            {
                quietestVolume = volume;
                quietest = i;
            }
        }

        return quietest;
    }

    private void RollSwing(ref Voice voice, TrackerInstrument instrument)
    {
        if (_module.Style != TrackerStyle.ImpulseTracker)
        {
            voice.VolumeSwing = 0;
            voice.PanSwing = 0;
            return;
        }

        int instrumentVolume = voice.Sample is null
            ? 64
            : voice.Sample.Volume * instrument.GlobalVolume / 64;
        voice.VolumeSwing = instrument.VolumeSwing > 0
            ? ((NextRandomSByte() * instrument.VolumeSwing / 64) + 1) * instrumentVolume / 199
            : 0;
        voice.PanSwing = instrument.PanSwing > 0
            ? NextRandomSByte() * instrument.PanSwing * 4 / 128
            : 0;
    }

    private int NextRandomSByte()
    {
        // Deterministic xorshift32: swing is random per note but reproducible
        // across restarts and seeks (OpenMPT seeds its PRNG externally).
        uint x = _randomState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _randomState = x;
        return unchecked((sbyte)(x >> 24));
    }

    private void KeyOffVoice(ref Voice voice)
    {
        voice.KeyOff = true;
        TrackerInstrument? instrument = GetInstrument(voice.Instrument);
        if (instrument is null)
        {
            voice.NoteFade = true;
            return;
        }

        TrackerEnvelope? volume = instrument.VolumeEnvelope;
        if (_module.Style == TrackerStyle.ImpulseTracker)
        {
            // IT only fades on key-off when the volume envelope is absent/looped;
            // otherwise the envelope release is the only change.
            if (volume is not { Enabled: true } || volume.Loop)
                voice.NoteFade = instrument.FadeOut > 0;
        }
        else
        {
            voice.NoteFade = true;
        }
    }

    private void UpdateEnvelopes(ref Voice voice, TrackerInstrument? instrument)
    {
        if (instrument is null)
        {
            voice.VolumeEnvelopeValue = 64;
            voice.PanEnvelopeValue = -1;
            voice.PitchEnvelopeValue = 0;
            return;
        }

        if (voice.NoteFade && instrument.FadeOut > 0)
            voice.FadeOutVolume = Math.Max(0, voice.FadeOutVolume - instrument.FadeOut);

        bool it = _module.Style == TrackerStyle.ImpulseTracker;
        TrackerEnvelope? volume = instrument.VolumeEnvelope;
        voice.VolumeEnvelopeValue = volume is { Enabled: true } && voice.VolumeEnvelopeOn && !volume.IsEmpty
            ? EvaluateEnvelope(volume, voice.VolumeEnvTick, voice, it)
            : 64;

        TrackerEnvelope? panning = instrument.PanningEnvelope;
        voice.PanEnvelopeValue = panning is { Enabled: true } && voice.PanEnvelopeOn && !panning.IsEmpty
            ? EvaluateEnvelope(panning, voice.PanEnvTick, voice, it)
            : -1;

        TrackerEnvelope? pitch = instrument.PitchEnvelope;
        voice.PitchEnvelopeValue = pitch is { Enabled: true } && voice.PitchEnvelopeOn && !pitch.IsEmpty
            && !instrument.PitchEnvelopeIsFilter
            ? EvaluateEnvelope(pitch, voice.PitchEnvTick, voice, it) - 32
            : 0;

        if (pitch is { Enabled: true } && voice.PitchEnvelopeOn && !pitch.IsEmpty && instrument.PitchEnvelopeIsFilter)
        {
            int env = EvaluateEnvelope(pitch, voice.PitchEnvTick, voice, it);
            int modifier = (env - 32) * 8;
            if (modifier != voice.FilterEnvModifier)
            {
                voice.FilterEnvModifier = modifier;
                RebuildFilter(ref voice, reset: false);
            }
        }

        if (voice.VolumeEnvelopeValue == 0 && voice.KeyOff && instrument.FadeOut == 0
            && _module.Style == TrackerStyle.ImpulseTracker)
        {
            voice.Active = false;
        }
    }

    private static int CarryTick(TrackerEnvelope? envelope, int previous) =>
        envelope is { Carry: true, Enabled: true } && !envelope.IsEmpty ? previous : 0;

    private static int EvaluateEnvelope(TrackerEnvelope envelope, int tick, in Voice voice, bool it)
    {
        if (it)
        {
            int start;
            int end;
            if (envelope.Sustain && !voice.KeyOff
                && envelope.SustainEnd >= envelope.SustainStart)
            {
                start = envelope.Ticks[envelope.SustainStart];
                end = envelope.Ticks[envelope.SustainEnd] + 1;
            }
            else if (envelope.Loop && envelope.LoopEnd > envelope.LoopStart)
            {
                start = envelope.Ticks[envelope.LoopStart];
                end = envelope.Ticks[envelope.LoopEnd] + 1;
            }
            else
            {
                return envelope.ValueAt(tick);
            }

            if (end <= start)
                return envelope.ValueAt(start);
            if (tick >= end)
                tick = start + (tick - start) % (end - start);
            return envelope.ValueAt(tick);
        }

        if (!voice.KeyOff && envelope.Sustain)
        {
            int sustainTick = envelope.Ticks[envelope.SustainStart];
            if (tick > sustainTick)
                tick = sustainTick;
        }

        if (envelope.Loop && envelope.LoopEnd > envelope.LoopStart)
        {
            int loopStart = envelope.Ticks[envelope.LoopStart];
            int loopEnd = envelope.Ticks[envelope.LoopEnd];
            if (loopEnd > loopStart && tick >= loopEnd)
                tick = loopStart + (tick - loopStart) % (loopEnd - loopStart);
        }

        return envelope.ValueAt(tick);
    }

    private void ApplyVolumeColumn(ref Voice voice, byte column)
    {
        if (_module.Style == TrackerStyle.ImpulseTracker)
        {
            ApplyITVolumeColumn(ref voice, column);
            return;
        }

        if (column is >= 0x10 and <= 0x50)
        {
            voice.Volume = column - 0x10;
            return;
        }

        int value = column & 0x0F;
        switch (column >> 4)
        {
            case 0x6:
                if (value != 0)
                {
                    voice.VolumeSlideParam = value;
                    voice.RowVolumeSlide = true;
                }
                break;

            case 0x7:
                if (value != 0)
                {
                    voice.VolumeSlideParam = value << 4;
                    voice.RowVolumeSlide = true;
                }
                break;

            case 0x8:
                voice.Volume = Math.Max(0, voice.Volume - value);
                break;

            case 0x9:
                voice.Volume = Math.Min(64, voice.Volume + value);
                break;

            case 0xA:
                if (value != 0) voice.VibratoSpeed = value;
                break;

            case 0xB:
                if (value != 0) voice.VibratoDepth = value * 4;
                voice.RowVibrato = voice.VibratoDepth != 0;
                break;

            case 0xC:
                voice.Pan = value * 17;
                break;

            case 0xF:
                if (value != 0) voice.TonePortaSpeed = value;
                voice.RowTonePorta = voice.TonePortaSpeed != 0;
                if (voice.TargetPeriod == 0) voice.TargetPeriod = voice.Period;
                break;
        }
    }

    private void ApplyITVolumeColumn(ref Voice voice, byte column)
    {
        int value = ItVolumeColumn.Value(column);
        switch (ItVolumeColumn.Code(column))
        {
            case ItVolumeColumn.FineUp:
                voice.Volume = Math.Min(64, voice.Volume + value);
                break;

            case ItVolumeColumn.FineDown:
                voice.Volume = Math.Max(0, voice.Volume - value);
                break;

            case ItVolumeColumn.SlideUp:
                if (value != 0)
                {
                    voice.VolumeSlideParam = value << 4;
                    voice.RowVolumeSlide = true;
                }
                break;

            case ItVolumeColumn.SlideDown:
                if (value != 0)
                {
                    voice.VolumeSlideParam = value;
                    voice.RowVolumeSlide = true;
                }
                break;

            case ItVolumeColumn.PitchDown:
                if (value != 0)
                {
                    voice.PortaDownSpeed = value;
                    voice.RowPortaDown = true;
                }
                break;

            case ItVolumeColumn.PitchUp:
                if (value != 0)
                {
                    voice.PortaUpSpeed = value;
                    voice.RowPortaUp = true;
                }
                break;

            case ItVolumeColumn.TonePorta:
                if (value != 0)
                {
                    voice.TonePortaSpeed = value;
                    voice.RowTonePorta = true;
                    if (voice.TargetPeriod == 0)
                        voice.TargetPeriod = voice.Period;
                }
                break;

            case ItVolumeColumn.VibratoDepth:
                if (value != 0)
                {
                    voice.VibratoDepth = value;
                    voice.RowVibrato = true;
                }
                break;
        }
    }

    private bool LinearPeriods =>
        _module.LinearFrequency &&
        _module.PitchMode is TrackerPitchMode.XM or TrackerPitchMode.IT;

    private int PeriodForNote(int note, in Voice voice)
    {
        if (LinearPeriods)
            return Math.Clamp(7680 - note * 64, 1, 32767);

        return _module.PitchMode switch
        {
            TrackerPitchMode.AmigaMod => ProTrackerTables.PeriodFromNote(note, voice.FineTune),
            TrackerPitchMode.S3M or TrackerPitchMode.XM or TrackerPitchMode.IT =>
                S3MTables.PeriodFromNote(note, voice.Sample?.C5Speed ?? 8363),
            _ => 0,
        };
    }

    private int ClampPeriod(int period, in Voice voice)
    {
        if (LinearPeriods)
            return Math.Clamp(period, 1, 32767);

        return _module.PitchMode switch
        {
            TrackerPitchMode.AmigaMod => ProTrackerTables.ClampPeriod(period),
            TrackerPitchMode.S3M or TrackerPitchMode.XM or TrackerPitchMode.IT =>
                S3MTables.ClampPeriod(period),
            _ => period,
        };
    }

    private long IncrementForPeriod(int period, TrackerSample? sample)
    {
        double frequency;
        if (LinearPeriods)
        {
            // Linear period: 64 units per semitone, 3776 = C-5 (the C5Speed note).
            int c5 = sample?.C5Speed ?? 8363;
            frequency = c5 * Math.Pow(2.0, (3776 - period) / 768.0);
        }
        else if (_module.PitchMode is TrackerPitchMode.S3M or TrackerPitchMode.XM or TrackerPitchMode.IT)
        {
            frequency = S3MTables.FrequencyFromPeriod(period);
        }
        else
        {
            frequency = ProTrackerTables.FrequencyFromPeriod(period);
        }

        double increment = frequency / _sampleRate * Voice.FixedOne;
        return Math.Max(1, (long)increment);
    }

    private long IncrementForNote(TrackerSample sample, int note)
    {
        double frequency = sample.C5Speed * Math.Pow(2.0, ((note - 61) + sample.Finetune / 8.0) / 12.0);
        double increment = frequency / _sampleRate * Voice.FixedOne;
        return Math.Max(1, (long)increment);
    }

    private void MixFrame(out float left, out float right)
    {
        left = 0;
        right = 0;

        float global = _globalVolume / 64f;
        for (int i = 0; i < _voices.Length; i++)
        {
            ref Voice voice = ref _voices[i];
            if (!voice.Active || voice.Sample is null || _channelMuted[i])
                continue;
            MixVoice(ref voice, global, ref left, ref right);
        }

        for (int i = 0; i < _virtualVoices.Length; i++)
        {
            ref Voice voice = ref _virtualVoices[i];
            if (!voice.Active || voice.Sample is null)
                continue;
            if ((uint)voice.MasterChannel < (uint)_channelMuted.Length
                && _channelMuted[voice.MasterChannel])
            {
                continue;
            }
            MixVoice(ref voice, global, ref left, ref right);
        }

        left = Math.Clamp(left * (_module.SamplePreAmp / 128f), -1f, 1f);
        right = Math.Clamp(right * (_module.SamplePreAmp / 128f), -1f, 1f);
    }

    private void MixVoice(ref Voice voice, float global, ref float left, ref float right)
    {
        float value = ReadVoice(ref voice);
        if (voice.FilterEnabled)
            value = FilterSample(ref voice, value);
        int volume = Math.Clamp(voice.Volume + voice.TremoloDelta + voice.VolumeSwing, 0, 64);
        float envelope = voice.VolumeEnvelopeValue / 64f;
        float fade = voice.FadeOutVolume / 65536f;
        float channelVolume = voice.ChannelVolume / 64f;
        float gain = volume / 64f * envelope * fade * channelVolume * global;

        int pan = Math.Clamp(voice.Pan + voice.PanSwing, 0, 255);
        if (voice.PanEnvelopeValue >= 0)
        {
            int env = voice.PanEnvelopeValue - 32;
            int shifted = pan >= 128
                ? pan + env * (256 - pan) / 32
                : pan + env * pan / 32;
            pan = Math.Clamp(shifted, 0, 255);
        }

        TrackerInstrument? instrument = GetInstrument(voice.Instrument);
        if (instrument is { PitchPanSeparation: not 0 } && voice.RealNote > 0)
        {
            int delta = (voice.RealNote - instrument.PitchPanCenter - 1)
                * instrument.PitchPanSeparation / 2;
            pan = Math.Clamp(pan + delta, 0, 255);
        }

        float panPosition = pan / 256f;
        left += value * gain * (1f - panPosition);
        float rightContribution = value * gain * panPosition;
        right += voice.Surround ? -rightContribution : rightContribution;
    }

    private float ReadVoice(ref Voice voice)
    {
        TrackerSample sample = voice.Sample!;
        if (sample.Length == 0 || sample.Data.Length == 0)
        {
            voice.Active = false;
            return 0;
        }

        bool sustain = sample.HasSustainLoop && !voice.KeyOff;

        int index = voice.SampleIndex;
        if (index < 0 || index >= sample.Length)
        {
            voice.Active = false;
            return 0;
        }

        float value = Cubic(sample, index, voice.SampleFraction, sustain);
        voice.Position += voice.LoopBackwards ? -voice.Increment : voice.Increment;

        int loopStartFrames = sustain ? sample.SustainStart : sample.LoopStart;
        int loopLengthFrames = sustain ? sample.SustainLength : sample.LoopLength;
        bool hasLoop = sustain || sample.HasLoop;
        bool pingPong = sustain ? sample.SustainPingPong : sample.PingPong;

        if (hasLoop)
        {
            long loopEnd = (long)(loopStartFrames + loopLengthFrames) << 32;
            long loopStart = (long)loopStartFrames << 32;
            long loopLength = (long)loopLengthFrames << 32;

            if (pingPong && _module.Style == TrackerStyle.ImpulseTracker)
            {
                // IT ping-pong: 2*length-1 positions (the loop edges are not
                // repeated), matching OpenMPT's kITPingPongMode. Positions
                // before the loop are played forwards as the sample intro.
                if (voice.Position >= loopEnd
                    || (voice.LoopBackwards && voice.Position < loopStart))
                {
                    if (voice.Position < loopStart)
                    {
                        voice.Position = loopStart + (loopStart - voice.Position);
                        voice.LoopBackwards = !voice.LoopBackwards;
                    }

                    long relative = voice.Position - loopStart;
                    long pingPongLength = 2 * loopLength - (1L << 32);
                    if (pingPongLength <= 0)
                        pingPongLength = loopLength;
                    relative %= pingPongLength;
                    if (relative < 0)
                        relative += pingPongLength;

                    bool forward = relative < loopLength;
                    voice.Position = forward
                        ? loopStart + relative
                        : loopEnd - (relative - loopLength);
                    if (forward == voice.LoopBackwards)
                        voice.LoopBackwards = !voice.LoopBackwards;
                }
            }
            else if (pingPong)
            {
                if (!voice.LoopBackwards && voice.Position >= loopEnd)
                {
                    voice.Position = loopEnd - (voice.Position - loopEnd);
                    voice.LoopBackwards = true;
                }
                else if (voice.LoopBackwards && voice.Position <= loopStart)
                {
                    voice.Position = loopStart + (loopStart - voice.Position);
                    voice.LoopBackwards = false;
                }

                if (voice.Position < 0) voice.Position = 0;
            }
            else if (voice.Position >= loopEnd)
            {
                long overrun = voice.Position - loopEnd;
                voice.Position = loopStart + overrun % loopLength;
            }
        }
        else if (voice.Position >= ((long)sample.Length << 32) || voice.Position < 0)
        {
            voice.Active = false;
        }

        return value;
    }

    private static float Cubic(TrackerSample sample, int index, int fraction, bool sustain)
    {
        float p0 = SampleAt(sample, index - 1, sustain);
        float p1 = SampleAt(sample, index, sustain);
        float p2 = SampleAt(sample, index + 1, sustain);
        float p3 = SampleAt(sample, index + 2, sustain);
        float t = fraction / 65536f;

        float a = -0.5f * p0 + 1.5f * p1 - 1.5f * p2 + 0.5f * p3;
        float b = p0 - 2.5f * p1 + 2f * p2 - 0.5f * p3;
        float c = -0.5f * p0 + 0.5f * p2;
        float d = p1;

        return ((a * t + b) * t + c) * t + d;
    }

    private static float SampleAt(TrackerSample sample, int index, bool sustain)
    {
        bool hasLoop = sustain ? sample.HasSustainLoop : sample.HasLoop;
        if (hasLoop)
        {
            int start = sustain ? sample.SustainStart : sample.LoopStart;
            int length = sustain ? sample.SustainLength : sample.LoopLength;
            int relative = index - start;
            relative %= length;
            if (relative < 0)
                relative += length;
            index = start + relative;
        }
        else
        {
            if (index < 0) index = 0;
            else if (index >= sample.Length) index = sample.Length - 1;
        }

        if (sample.Is16Bit)
        {
            int offset = index * 2;
            short value = (short)(sample.Data[offset] | (sample.Data[offset + 1] << 8));
            return value / 32768f;
        }

        return (sbyte)sample.Data[index] / 128f;
    }

    private void Restart()
    {
        ResetTo(_module.RestartOrder, 0);
        _ended = false;
    }

    private void ResetTo(int order, int row)
    {
        _order = order;
        _row = row;
        if (!ResolveOrder())
        {
            _order = Math.Clamp(order, 0, _module.OrderList.Count - 1);
            _ended = false;
        }
        _nextOrder = _order + 1;
        _pattern = _module.OrderList[_order];
        _patternRows = (_pattern >= 0 && _pattern < _module.Patterns.Count)
            ? _module.Patterns[_pattern].RowCount
            : RowsPerPattern;
        _speed = _module.InitialSpeed;
        _tempo = _module.InitialTempo;
        _tick = 0;
        _rowTicks = 1;
        _started = false;
        _ended = false;
        _patternDelay = 0;
        _frameDelay = 0;
        _jumpPending = false;
        _rowBreakSet = false;
        _rowJumpSet = false;
        _pendingOrder = 0;
        _pendingRow = 0;
        _loopJumpRow = -1;
        _framesUntilTick = 0;
        _renderedFrames = 0;
        _positionOffsetSeconds = 0;
        _globalVolume = _module.InitialGlobalVolume;
        _randomState = 0x9E3779B9;
        Array.Fill(_loopStart, -1);
        Array.Clear(_loopCount);
        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i].Clear();
            if (i < _module.ChannelPans.Count)
                _voices[i].Pan = Math.Clamp(_module.ChannelPans[i], 0, 255);
            if (i < _module.ChannelVolumes.Count)
                _voices[i].ChannelVolume = Math.Clamp(_module.ChannelVolumes[i], 0, 64);
        }
        for (int i = 0; i < _virtualVoices.Length; i++)
            _virtualVoices[i].Clear();

        Start();
    }
}
