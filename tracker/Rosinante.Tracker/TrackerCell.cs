namespace Rosinante.Tracker;

/// <summary>
/// One normalised pattern cell. Note numbering follows OpenMPT: 0 = empty,
/// 1..120 = C-0 .. B-9, with the two special values below. Instrument is
/// 1-based; 0 means "no instrument". Volume is 0..64, or <see cref="NoVolume"/>.
/// Pan is 0..255, or <see cref="NoPan"/> (S3M volume-column panning).
/// </summary>
public readonly struct TrackerCell
{
    public const byte NoNote = 0;
    public const byte NoteCut = 254;
    public const byte NoteFade = 255;
    public const byte NoInstrument = 0;
    public const byte NoVolume = 255;
    public const byte NoPan = 255;
    public const byte NoVolumeColumn = 255;

    public static readonly TrackerCell Empty =
        new(NoNote, NoInstrument, NoVolume, NoPan, NoVolumeColumn, TrackerEffect.None, 0);

    public TrackerCell(byte note, byte instrument, byte volume, TrackerEffect effect, byte effectParam)
        : this(note, instrument, volume, NoPan, NoVolumeColumn, effect, effectParam)
    {
    }

    public TrackerCell(byte note, byte instrument, byte volume, byte pan,
        TrackerEffect effect, byte effectParam)
        : this(note, instrument, volume, pan, NoVolumeColumn, effect, effectParam)
    {
    }

    public TrackerCell(byte note, byte instrument, byte volume, byte pan, byte volumeColumn,
        TrackerEffect effect, byte effectParam)
    {
        Note = note;
        Instrument = instrument;
        Volume = volume;
        Pan = pan;
        VolumeColumn = volumeColumn;
        Effect = effect;
        EffectParam = effectParam;
    }

    public byte Note { get; }
    public byte Instrument { get; }
    public byte Volume { get; }
    public byte Pan { get; }
    public byte VolumeColumn { get; }
    public TrackerEffect Effect { get; }
    public byte EffectParam { get; }

    public bool HasNote => Note != NoNote;
    public bool HasInstrument => Instrument != NoInstrument;
    public bool HasVolume => Volume != NoVolume;
    public bool HasPan => Pan != NoPan;
    public bool HasVolumeColumn => VolumeColumn != NoVolumeColumn;
    public bool HasEffect => Effect != TrackerEffect.None;

    public override string ToString() =>
        $"{(HasNote ? Note.ToString() : "--")} {(HasInstrument ? Instrument.ToString() : "--")} " +
        $"{(HasVolume ? Volume.ToString() : "--")} {Effect}{(HasEffect ? EffectParam.ToString("X2") : "")}";
}
