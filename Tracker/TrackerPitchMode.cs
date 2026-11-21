namespace Rosinante.Tracker;

/// <summary>How a module's note numbers map to playback frequency.</summary>
public enum TrackerPitchMode
{
    /// <summary>Note 61 = the sample's C5Speed; the sample's finetune is a semitone fraction.</summary>
    C5Speed = 0,

    /// <summary>Amiga/ProTracker: period tables and the PAL clock, as OpenMPT does for MOD.</summary>
    AmigaMod = 1,
}
