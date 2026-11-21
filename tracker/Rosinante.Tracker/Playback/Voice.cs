using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Playback;

/// <summary>
/// Per-channel playback state. Period is OpenMPT's internal Amiga period
/// (4x the value stored in a MOD file); position and increment are 32.32 fixed
/// point. The Row* fields are reset every row; the others are effect memory and
/// survive across rows, as in ProTracker.
/// </summary>
internal struct Voice
{
    public const long FixedOne = 1L << 32;

    public Voice()
    {
        MasterChannel = -1;
        Pan = 128;
        ChannelVolume = 64;
        FilterCutoff = 127;
        FilterEnvModifier = 256;
        FilterA0 = 1f;
        VolumeEnvelopeOn = true;
        PanEnvelopeOn = true;
        PitchEnvelopeOn = true;
    }

    // Playback.
    public TrackerSample? Sample;
    public int Note;              // instrument note (after the IT note map)
    public int RealNote;          // pattern note, used by IT pitch/pan separation
    public int Instrument;
    public int SampleNumber;      // 1-based slot in TrackerModule.Samples
    public int ChannelVolume;     // 0..64, IT/S3M Mxx
    public int VolumeSwing;       // IT per-note random volume offset
    public int PanSwing;          // IT per-note random pan offset
    public int MasterChannel = -1; // >= 0 for an NNA (virtual) voice
    public NewNoteAction NnaAction;
    public bool VolumeEnvelopeOn;
    public bool PanEnvelopeOn;
    public bool PitchEnvelopeOn;
    public bool KeyOff;
    public bool NoteFade;         // IT/DNA "note fade": fade without releasing the envelope
    public int VolumeEnvTick;
    public int PanEnvTick;
    public int PitchEnvTick;
    public int FadeOutVolume;
    public int VolumeEnvelopeValue;
    public int PanEnvelopeValue;
    public int PitchEnvelopeValue; // -32..32, 0 = centre
    public bool LoopBackwards;
    public int Period;
    public int EffectivePeriod;   // after arpeggio/vibrato for the current tick
    public int TargetPeriod;
    public int Volume;       // 0..64
    public int Pan;          // 0..255
    public bool Surround;    // S9x: invert the right channel
    public long Position;    // 32.32 fixed point
    public long Increment;   // 32.32 fixed point
    public bool Active;

    // Effect memory.
    public int PortaUpSpeed;
    public int PortaDownSpeed;
    public int ExtraFinePortaUpMemory;
    public int ExtraFinePortaDownMemory;
    public int TonePortaSpeed;
    public int VolumeSlideParam;
    public int ChannelVolumeSlideParam;
    public int PanSlideParam;
    public int SampleOffset;  // in frames
    public int VibratoPos;
    public int VibratoSpeed;
    public int VibratoDepth;
    public int VibratoType;
    public int TremoloPos;
    public int TremoloSpeed;
    public int TremoloDepth;
    public int TremoloType;
    public int ArpeggioParam;
    public int FineTune;      // eighths of a semitone, -8..7

    // Row-scoped state.
    public bool RowVibrato;
    public bool RowTremolo;
    public bool RowTonePorta;
    public bool RowPortaUp;
    public bool RowPortaDown;
    public bool RowArpeggio;
    public bool RowVolumeSlide;
    public bool RowChannelVolumeSlide;
    public bool RowPanSlide;
    public int NoteDelay;
    public int NoteDelayNote;
    public int NoteDelayOffset;
    public int NoteDelayInstrument;
    public int CutTick;
    public int RetrigInterval;
    public int TremoloDelta;
    public int AutoVibPos;
    public int AutoVibDepth;

    // IT resonant filter state.
    public int FilterCutoff;
    public int FilterResonance;
    public int FilterEnvModifier;
    public bool FilterEnabled;
    public float FilterA0;
    public float FilterB0;
    public float FilterB1;
    public float FilterY0;
    public float FilterY1;
    public readonly int SampleIndex => (int)(Position >> 32);

    public readonly int SampleFraction => (int)((Position & (FixedOne - 1)) >> 16);

    public void Clear()
    {
        this = default;
        MasterChannel = -1;
        Pan = 128;
        ChannelVolume = 64;
        FilterCutoff = 127;
        FilterEnvModifier = 256;
        FilterA0 = 1f;
        VolumeEnvelopeOn = true;
        PanEnvelopeOn = true;
        PitchEnvelopeOn = true;
    }

    /// <summary>Resets only the per-row effect activation, keeping memories.</summary>
    public void ResetRow()
    {
        RowVibrato = false;
        RowTremolo = false;
        RowTonePorta = false;
        RowPortaUp = false;
        RowPortaDown = false;
        RowArpeggio = false;
        RowVolumeSlide = false;
        RowChannelVolumeSlide = false;
        RowPanSlide = false;
        NoteDelay = 0;
        NoteDelayNote = 0;
        NoteDelayOffset = 0;
        NoteDelayInstrument = 0;
        CutTick = -1;
        RetrigInterval = 0;
        TremoloDelta = 0;
    }
}
