using System;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;

namespace Rosinante.Tracker.Playback;

/// <summary>
/// Scalar tracker player. M2 scope: notes, sample triggers, volume, speed and
/// tempo, position jumps, breaks, pattern loops and pattern delay. Effect
/// families (portamento, vibrato, envelopes, …) land in M3 and later.
///
/// The tick loop mirrors ProTracker/OpenMPT timing: a tempo change takes effect
/// after the row's first tick, a speed change applies to the whole row, and
/// pattern delay repeats the row without re-processing its effects.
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
                        Start();
                    }
                }

                _framesUntilTick += _nextTickSamples;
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
        {
            if (!_module.Patterns[_pattern].TryGetCell(_row, channel, out TrackerCell cell))
                continue;
            ApplyCell(channel, cell);
        }

        _rowTicks = Math.Max(1, _speed * (_patternDelay + 1));
        _patternDelay = 0;
    }

    private void ProcessTick()
    {
        // M3 adds per-tick effect work (slides, vibrato, envelopes).
    }

    private void ApplyCell(int channel, in TrackerCell cell)
    {
        ref Voice voice = ref _voices[channel];

        if (cell.HasNote)
        {
            if (cell.Note == TrackerCell.NoteCut)
            {
                voice.Active = false;
            }
            else
            {
                if (cell.HasInstrument)
                {
                    voice.Sample = _module.GetSample(cell.Instrument);
                    voice.Volume = voice.Sample?.Volume ?? 0;
                }

                voice.Note = cell.Note;
                voice.Position = 0;
                voice.Active = voice.Sample is not null;

                if (voice.Sample is not null)
                    voice.Increment = Increment(voice.Sample, cell.Note);
            }
        }
        else if (cell.HasInstrument)
        {
            voice.Sample = _module.GetSample(cell.Instrument);
            voice.Volume = voice.Sample?.Volume ?? 0;
            if (voice.Sample is not null && voice.Note != 0)
                voice.Increment = Increment(voice.Sample, voice.Note);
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

            case TrackerEffect.ModCommandExtended:
                ApplyModExtended(channel, cell.EffectParam);
                break;

            case TrackerEffect.S3MCommandExtended:
                ApplyS3MExtended(channel, cell.EffectParam);
                break;
        }
    }

    private void ApplyModExtended(int channel, byte param)
    {
        switch (param >> 4)
        {
            case 0x6:
                ApplyPatternLoop(channel, param & 0x0F);
                break;
            case 0xE:
                _patternDelay = Math.Max(_patternDelay, param & 0x0F);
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

    private long Increment(TrackerSample sample, int note)
    {
        double frequency = _module.PitchMode == TrackerPitchMode.AmigaMod
            ? ProTrackerTables.ModFrequency(note, sample.Finetune)
            : sample.C5Speed * Math.Pow(2.0, ((note - 61) + sample.Finetune / 8.0) / 12.0);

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
            float gain = voice.Volume / 64f;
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
    }
}
