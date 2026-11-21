using System;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;

namespace Rosinante.Tracker.Playback;

/// <summary>A read-only snapshot of one channel, used by tests and diagnostics.</summary>
public readonly record struct ChannelState(
    int Note,
    int Instrument,
    int Period,
    int Volume,
    int Pan,
    bool Active,
    long Position,
    int EffectivePeriod);

/// <summary>
/// Scalar tracker player. M3 scope: the ProTracker MOD effect set — portamento,
/// tone portamento, vibrato, tremolo, arpeggio, volume slides, sample offset,
/// retrigger, note cut/delay, fine slides and Amiga period limits.
///
/// Tick semantics follow OpenMPT: row effects run on tick 0, slides and
/// vibrato/tremolo/arpeggio on ticks 1..speed-1, and a tempo change takes effect
/// after the row's first tick. Periods are OpenMPT's internal values (4x the MOD
/// file period); frequency comes from OpenMPT's PAL-clock conversion.
/// </summary>
public sealed class Player
{
    private const int RowsPerPattern = 64;

    private readonly TrackerModule _module;
    private readonly int _sampleRate;
    private readonly Voice[] _voices;

    private int _order;
    private int _row;
    private int _nextOrder;
    private int _pattern;
    private int _speed;
    private int _tempo;
    private int _tick;
    private int _rowTicks = 1;
    private bool _started;
    private bool _ended;
    private bool _repeat;

    private int _patternDelay;
    private bool _rowBreakSet;
    private bool _rowJumpSet;
    private bool _jumpPending;
    private int _pendingOrder;
    private int _pendingRow;
    private int _loopJumpRow = -1;
    private readonly int[] _loopStart;
    private readonly int[] _loopCount;

    private double _framesUntilTick;
    private double _nextTickSamples;
    private long _renderedFrames;

    public Player(TrackerModule module, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (module.OrderList.Count == 0)
            throw new ArgumentException("module has no orders", nameof(module));

        _module = module;
        _sampleRate = sampleRate;
        _voices = new Voice[Math.Max(1, module.ChannelCount)];
        _loopStart = new int[_voices.Length];
        _loopCount = new int[_voices.Length];
        DurationSeconds = SongLength.Seconds(module);
        ResetTo(0, 0);
    }

    public int SampleRate => _sampleRate;
    public double DurationSeconds { get; }
    public bool Ended => _ended && !_repeat;

    public int CurrentOrder => _order;
    public int CurrentPattern => _pattern;
    public int CurrentRow => _row;
    public double PositionSeconds => _renderedFrames / (double)_sampleRate;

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
            voice.EffectivePeriod);
        return true;
    }

    public void SeekToOrderRow(int order, int row)
    {
        ResetTo(
            Math.Clamp(order, 0, _module.OrderList.Count - 1),
            Math.Clamp(row, 0, RowsPerPattern - 1));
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

    private double TickSamples(int tempo) => _sampleRate * 2.5 / tempo;

    private void AdvanceRow()
    {
        if (_loopJumpRow >= 0)
        {
            _row = _loopJumpRow;
            _loopJumpRow = -1;
        }
        else if (_jumpPending)
        {
            _order = _pendingOrder;
            _row = _pendingRow;
            _jumpPending = false;
        }
        else
        {
            _row++;
            if (_row >= RowsPerPattern)
            {
                _order = _nextOrder;
                _row = 0;
            }
        }

        if (_order < 0 || _order >= _module.OrderList.Count)
        {
            _ended = true;
            return;
        }

        _pattern = _module.OrderList[_order];
        _nextOrder = _order + 1;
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
        for (int channel = 0; channel < _voices.Length; channel++)
            _voices[channel].ResetRow();

        for (int channel = 0; channel < _voices.Length; channel++)
        {
            if (!_module.Patterns[_pattern].TryGetCell(_row, channel, out TrackerCell cell))
                continue;
            ApplyRowCell(channel, cell);
        }

        _rowTicks = Math.Max(1, _speed * (_patternDelay + 1));
        _patternDelay = 0;

        for (int channel = 0; channel < _voices.Length; channel++)
            UpdateIncrement(channel);
    }

    private void ApplyRowCell(int channel, in TrackerCell cell)
    {
        ref Voice voice = ref _voices[channel];

        bool tonePorta = cell.Effect is TrackerEffect.TonePortamento
            or TrackerEffect.TonePortamentoVolumeSlide;
        bool delayed = cell.Effect == TrackerEffect.ModCommandExtended
            && (cell.EffectParam >> 4) == 0x0D
            && (cell.EffectParam & 0x0F) != 0;

        // 9xx applies to a note on the same row; 900 recalls the per-channel
        // memory. A note without 9xx always starts at offset 0.
        int noteOffset = 0;
        if (cell.Effect == TrackerEffect.SampleOffset)
        {
            noteOffset = cell.EffectParam != 0 ? cell.EffectParam * 256 : voice.SampleOffset;
            if (cell.EffectParam != 0)
                voice.SampleOffset = noteOffset;
        }

        if (cell.HasNote)
        {
            if (cell.Note == TrackerCell.NoteCut)
            {
                voice.Volume = 0;
                voice.Active = false;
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
                if (cell.HasInstrument)
                    SetInstrument(ref voice, cell.Instrument);

                voice.Note = cell.Note;
                voice.TargetPeriod = ProTrackerTables.PeriodFromNote(cell.Note, voice.FineTune);

                if (!voice.Active)
                    TriggerNote(ref voice, cell.Note, cell.Instrument, noteOffset);
            }
            else
            {
                TriggerNote(ref voice, cell.Note, cell.Instrument, noteOffset);
            }
        }
        else if (cell.HasInstrument)
        {
            SetInstrument(ref voice, cell.Instrument);
            if (voice.Note != 0)
            {
                voice.Period = ProTrackerTables.PeriodFromNote(voice.Note, voice.FineTune);
                voice.TargetPeriod = voice.Period;
            }
        }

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
                _pendingOrder = cell.EffectParam & 0x7F;
                if (!_rowBreakSet)
                    _pendingRow = 0;
                break;

            case TrackerEffect.PortamentoUp:
                if (cell.EffectParam != 0)
                    voice.PortaUpSpeed = cell.EffectParam;
                voice.RowPortaUp = voice.PortaUpSpeed != 0;
                break;

            case TrackerEffect.PortamentoDown:
                if (cell.EffectParam != 0)
                    voice.PortaDownSpeed = cell.EffectParam;
                voice.RowPortaDown = voice.PortaDownSpeed != 0;
                break;

            case TrackerEffect.TonePortamento:
                ApplyTonePortamentoRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.TonePortamentoVolumeSlide:
                ApplyTonePortamentoRow(ref voice, 0);
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.Vibrato:
                ApplyVibratoRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.VibratoVolumeSlide:
                ApplyVibratoRow(ref voice, 0);
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.Tremolo:
                ApplyTremoloRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.VolumeSlide:
                ApplyVolumeSlideRow(ref voice, cell.EffectParam);
                break;

            case TrackerEffect.Arpeggio:
                if (cell.EffectParam != 0)
                    voice.ArpeggioParam = cell.EffectParam;
                voice.RowArpeggio = voice.ArpeggioParam != 0;
                break;

            case TrackerEffect.Panning8:
                voice.Pan = Math.Clamp((int)cell.EffectParam, 0, 255);
                break;

            case TrackerEffect.ModCommandExtended:
                ApplyModExtended(channel, ref voice, cell.EffectParam);
                break;

            case TrackerEffect.S3MCommandExtended:
                ApplyS3MExtended(channel, cell.EffectParam);
                break;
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

    private void ApplyVibratoRow(ref Voice voice, byte param)
    {
        int depth = param & 0x0F;
        int speed = (param >> 4) & 0x0F;
        if (depth != 0)
            voice.VibratoDepth = depth * 4;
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

    private static void ApplyVolumeSlideRow(ref Voice voice, byte param)
    {
        // MOD/XM nibble priority: a non-zero high nibble wins.
        int value = (param & 0xF0) != 0 ? param & 0xF0 : param & 0x0F;
        if (value != 0)
            voice.VolumeSlideParam = value;
        voice.RowVolumeSlide = voice.VolumeSlideParam != 0;
    }

    private void ApplyModExtended(int channel, ref Voice voice, byte param)
    {
        int command = param & 0xF0;
        int value = param & 0x0F;

        switch (command)
        {
            case 0x10: // fine portamento up
                if (value != 0 && voice.Period != 0)
                    voice.Period = ProTrackerTables.ClampPeriod(voice.Period - value * 4);
                break;

            case 0x20: // fine portamento down
                if (value != 0 && voice.Period != 0)
                    voice.Period = ProTrackerTables.ClampPeriod(voice.Period + value * 4);
                break;

            case 0x40:
                voice.VibratoType = value & 0x07;
                break;

            case 0x50: // set finetune
                voice.FineTune = value >= 8 ? value - 16 : value;
                if (voice.Note != 0)
                {
                    voice.Period = ProTrackerTables.PeriodFromNote(voice.Note, voice.FineTune);
                    voice.TargetPeriod = voice.Period;
                }
                break;

            case 0x60:
                ApplyPatternLoop(channel, value);
                break;

            case 0x70:
                voice.TremoloType = value & 0x07;
                break;

            case 0x80: // set 4-bit panning (MPT extension)
                voice.Pan = value * 17;
                break;

            case 0x90: // retrigger
                voice.RetrigInterval = value;
                break;

            case 0xA0: // fine volume up
                voice.Volume = Math.Min(64, voice.Volume + value);
                break;

            case 0xB0: // fine volume down
                voice.Volume = Math.Max(0, voice.Volume - value);
                break;

            case 0xC0: // note cut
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

    private void ApplyS3MExtended(int channel, byte param)
    {
        switch (param >> 4)
        {
            case 0xB:
                ApplyPatternLoop(channel, param & 0x0F);
                break;
            case 0xE:
                _patternDelay = Math.Max(_patternDelay, param & 0x0F);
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
                TriggerNote(ref voice, voice.NoteDelayNote, voice.NoteDelayInstrument, voice.NoteDelayOffset);
                voice.NoteDelay = 0;
            }

            if (voice.CutTick >= 0 && _tick == voice.CutTick)
                voice.Volume = 0;

            if (voice.RetrigInterval > 0 && _tick % voice.RetrigInterval == 0)
                voice.Position = 0;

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
                voice.Period = ProTrackerTables.ClampPeriod(voice.Period);

            if (voice.RowVolumeSlide)
                ApplyVolumeSlideTick(ref voice);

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

            UpdateIncrement(channel);

            if (voice.RowVibrato)
                voice.VibratoPos += voice.VibratoSpeed;
        }
    }

    private static void ApplyVolumeSlideTick(ref Voice voice)
    {
        int param = voice.VolumeSlideParam;
        if ((param & 0x0F) != 0)
            voice.Volume -= param & 0x0F;
        else
            voice.Volume += (param & 0xF0) >> 4;

        voice.Volume = Math.Clamp(voice.Volume, 0, 64);
    }

    private void UpdateIncrement(int channel)
    {
        ref Voice voice = ref _voices[channel];
        if (!voice.Active || voice.Sample is null)
            return;

        if (_module.PitchMode != TrackerPitchMode.AmigaMod)
        {
            voice.Increment = IncrementForNote(voice.Sample, voice.Note);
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
                int arpPeriod = ProTrackerTables.PeriodFromNote(note, voice.FineTune);
                if (arpPeriod > 0)
                    period = arpPeriod;
            }
        }

        if (_tick > 0 && voice.RowVibrato && voice.VibratoDepth != 0)
        {
            int delta = (-ModEffectTables.Delta(voice.VibratoType, voice.VibratoPos) * voice.VibratoDepth) / 64;
            period += delta;
        }

        period = ProTrackerTables.ClampPeriod(period);
        voice.EffectivePeriod = period;
        voice.Increment = IncrementForPeriod(period);
    }

    private void TriggerNote(ref Voice voice, int note, int instrument, int offsetFrames)
    {
        if (instrument != 0)
            SetInstrument(ref voice, instrument);

        if (note <= 0)
            return;

        voice.Note = note;
        TrackerSample? sample = voice.Sample;
        if (sample is null)
        {
            voice.Active = false;
            return;
        }

        voice.Period = ProTrackerTables.PeriodFromNote(note, voice.FineTune);
        voice.TargetPeriod = voice.Period;

        long position = (long)offsetFrames << 32;
        voice.Position = position;
        voice.Active = offsetFrames < sample.Length;
        voice.Increment = IncrementForPeriod(voice.Period);
    }

    private void SetInstrument(ref Voice voice, int instrument)
    {
        TrackerSample? sample = _module.GetSample((byte)instrument);
        voice.Instrument = instrument;
        voice.Sample = sample;
        if (sample is not null)
        {
            voice.Volume = sample.Volume;
            voice.FineTune = sample.Finetune;
        }
    }

    private long IncrementForPeriod(int period)
    {
        double frequency = ProTrackerTables.FrequencyFromPeriod(period);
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

        for (int i = 0; i < _voices.Length; i++)
        {
            ref Voice voice = ref _voices[i];
            if (!voice.Active || voice.Sample is null)
                continue;

            float value = ReadVoice(ref voice);
            int volume = Math.Clamp(voice.Volume + voice.TremoloDelta, 0, 64);
            float gain = volume / 64f;
            float pan = voice.Pan / 256f;

            left += value * gain * (1f - pan);
            right += value * gain * pan;
        }

        left = Math.Clamp(left, -1f, 1f);
        right = Math.Clamp(right, -1f, 1f);
    }

    private static float ReadVoice(ref Voice voice)
    {
        TrackerSample sample = voice.Sample!;
        if (sample.Length == 0 || sample.Data.Length == 0)
        {
            voice.Active = false;
            return 0;
        }

        int index = voice.SampleIndex;
        if (index < 0 || index >= sample.Length)
        {
            voice.Active = false;
            return 0;
        }

        float value = Cubic(sample, index, voice.SampleFraction);
        voice.Position += voice.Increment;

        if (sample.HasLoop)
        {
            long loopEnd = (long)sample.LoopEnd << 32;
            long loopStart = (long)sample.LoopStart << 32;
            long loopLength = (long)sample.LoopLength << 32;

            if (voice.Position >= loopEnd)
            {
                long overrun = voice.Position - loopEnd;
                voice.Position = loopStart + overrun % loopLength;
            }
        }
        else if (voice.Position >= ((long)sample.Length << 32))
        {
            voice.Active = false;
        }

        return value;
    }

    /// <summary>
    /// Catmull-Rom cubic interpolation. OpenMPT's default is an 8-tap windowed
    /// sinc; the resampler is isolated here so M7 can swap in the exact table.
    /// </summary>
    private static float Cubic(TrackerSample sample, int index, int fraction)
    {
        float p0 = SampleAt(sample, index - 1);
        float p1 = SampleAt(sample, index);
        float p2 = SampleAt(sample, index + 1);
        float p3 = SampleAt(sample, index + 2);
        float t = fraction / 65536f;

        float a = -0.5f * p0 + 1.5f * p1 - 1.5f * p2 + 0.5f * p3;
        float b = p0 - 2.5f * p1 + 2f * p2 - 0.5f * p3;
        float c = -0.5f * p0 + 0.5f * p2;
        float d = p1;

        return ((a * t + b) * t + c) * t + d;
    }

    private static float SampleAt(TrackerSample sample, int index)
    {
        if (sample.HasLoop)
        {
            int start = sample.LoopStart;
            int length = sample.LoopLength;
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
        _nextOrder = order + 1;
        _pattern = _module.OrderList[order];
        _speed = _module.InitialSpeed;
        _tempo = _module.InitialTempo;
        _tick = 0;
        _rowTicks = 1;
        _started = false;
        _ended = false;
        _patternDelay = 0;
        _jumpPending = false;
        _rowBreakSet = false;
        _rowJumpSet = false;
        _pendingOrder = 0;
        _pendingRow = 0;
        _loopJumpRow = -1;
        _framesUntilTick = 0;
        _renderedFrames = 0;
        Array.Fill(_loopStart, -1);
        Array.Clear(_loopCount);
        for (int i = 0; i < _voices.Length; i++)
            _voices[i].Clear();

        Start();
    }
}
