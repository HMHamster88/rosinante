namespace Rosinante.Tracker;

/// <summary>
/// Normalised effect identifiers. The numbering mirrors OpenMPT's
/// <c>CMD_*</c> enumeration (soundlib/Snd_defs.h) so a ported effect handler can
/// be compared with its source one-to-one. Loaders translate format-specific
/// commands (MOD nibbles, S3M letters, XM numbers) into these values.
/// </summary>
public enum TrackerEffect : ushort
{
    None = 0,
    Arpeggio = 1,
    PortamentoUp = 2,
    PortamentoDown = 3,
    TonePortamento = 4,
    Vibrato = 5,
    TonePortamentoVolumeSlide = 6,
    VibratoVolumeSlide = 7,
    Tremolo = 8,
    Panning8 = 9,
    SampleOffset = 10,
    VolumeSlide = 11,
    PositionJump = 12,
    SetVolume = 13,
    PatternBreak = 14,
    Retrigger = 15,
    SetSpeed = 16,
    SetTempo = 17,
    Tremor = 18,
    ModCommandExtended = 19,
    S3MCommandExtended = 20,
    ChannelVolume = 21,
    ChannelVolumeSlide = 22,
    GlobalVolume = 23,
    GlobalVolumeSlide = 24,
    KeyOff = 25,
    FineVibrato = 26,
    Panbrello = 27,
    ExtraFinePortamentoUpDown = 28,
    PanningSlide = 29,
    SetEnvelopePosition = 30,
    Midi = 31,
    SmoothMidi = 32,
    DelayCut = 33,
    ExtendedParameter = 34,
    NoteSlideUp = 35,
    NoteSlideDown = 36,
    NoteSlideUpRetrigger = 37,
    NoteSlideDownRetrigger = 38,
    ReverseOffset = 39,
    DbModEcho = 40,
    OffsetPercentage = 41,
    Invalid = 0xFFFF,
}
