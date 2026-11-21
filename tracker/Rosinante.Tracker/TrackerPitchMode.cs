namespace Rosinante.Tracker;

/// <summary>How a module's note numbers map to playback frequency.</summary>
public enum TrackerPitchMode
{
    /// <summary>Note 61 = the sample's C5Speed; the sample's finetune is a semitone fraction.</summary>
    C5Speed = 0,

    /// <summary>Amiga/ProTracker: period tables and the PAL clock, as OpenMPT does for MOD.</summary>
    AmigaMod = 1,

    /// <summary>Scream Tracker 3: 8363-tuned periods derived from the sample C-5 speed.</summary>
    S3M = 2,

    /// <summary>FastTracker 2: note pitch from the sample C-5 speed (linear or Amiga slides).</summary>
    XM = 3,

    /// <summary>Impulse Tracker: C-5 speed, linear or Amiga slides, IT effects.</summary>
    IT = 4,
}
