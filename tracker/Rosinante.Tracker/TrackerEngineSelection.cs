using System;
using System.Collections.Generic;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker;

public enum TrackerEngineKind
{
    /// <summary>
    /// Historical alias for the removed SharpMod engine. Parsed so old command
    /// lines do not fail, but it can no longer be selected.
    /// </summary>
    SharpMod,

    /// <summary>The managed OpenMPT port. The default engine.</summary>
    Port,

    /// <summary>
    /// The LibOpenMPTSharp pure-C# libopenmpt translation. Available when the
    /// optional sibling-repo project reference is present
    /// (<c>LIBOPENMPT_AVAILABLE</c>).
    /// </summary>
    LibOpenMPT,
}

/// <summary>
/// Chooses which tracker implementation the game instantiates. Kept in the
/// engine-neutral assembly so the selection can be unit-tested without Godot.
/// The switch is process-wide: exactly one engine drives music per run.
///
/// M6 removed the vendored SharpMod engine, so <see cref="TrackerEngineKind.Port"/>
/// is the default and an <c>--engine=sharpmod</c> request degrades with a warning.
/// <c>--engine=libopenmpt</c> selects the LibOpenMPTSharp adapter when it was
/// compiled into the tracker assembly.
/// </summary>
public static class TrackerEngineSelection
{
    public static TrackerEngineKind Kind { get; private set; } = TrackerEngineKind.Port;

    /// <summary>
    /// Non-null when the last <see cref="CreateEngine"/> request had to fall back
    /// to the classic engine (for example, LibOpenMPTSharp rejected the module).
    /// </summary>
    public static string? LastEngineWarning { get; private set; }

    public static bool IsAvailable(TrackerEngineKind kind)
    {
        if (kind == TrackerEngineKind.Port)
            return true;
#if LIBOPENMPT_AVAILABLE
        if (kind == TrackerEngineKind.LibOpenMPT)
            return true;
#endif
        return false;
    }

    /// <summary>
    /// Creates the selected engine for an already-parsed module. Playback falls
    /// back to <see cref="TrackerEngine"/> when the LibOpenMPTSharp adapter is
    /// unavailable or cannot load the data, setting <see cref="LastEngineWarning"/>.
    /// </summary>
    public static ITrackerEngine CreateEngine(TrackerModule module, byte[] data, int sampleRate)
    {
        LastEngineWarning = null;
        if (Kind == TrackerEngineKind.LibOpenMPT)
        {
#if LIBOPENMPT_AVAILABLE
            try
            {
                return new LibOpenMPTEngine(module, data, sampleRate);
            }
            catch (Exception ex)
            {
                LastEngineWarning = $"libopenmpt engine failed ({ex.Message}); using port";
            }
#else
            LastEngineWarning = "libopenmpt engine is not available in this build; using port";
#endif
        }
        return new TrackerEngine(module, sampleRate);
    }

    /// <summary>
    /// Applies <c>--engine=&lt;port|libopenmpt|sharpmod&gt;</c>. Returns a
    /// human-readable warning when the requested engine cannot be used,
    /// otherwise null. Later arguments win, matching the rest of the command line.
    /// </summary>
    public static string? ApplyCommandLine(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? warning = null;
        foreach (string arg in args)
        {
            if (!arg.StartsWith("--engine=", StringComparison.Ordinal))
                continue;

            string value = arg["--engine=".Length..];
            if (!TryParse(value, out TrackerEngineKind kind))
            {
                warning = $"unknown --engine value '{value}' (expected 'port' or 'libopenmpt'); using {Name(Kind)}";
                continue;
            }

            if (!IsAvailable(kind))
            {
                warning = kind == TrackerEngineKind.SharpMod
                    ? $"engine 'sharpmod' was removed in M6; using {Name(Kind)}"
                    : $"engine '{Name(kind)}' is not available in this build; using {Name(Kind)}";
                continue;
            }

            Kind = kind;
            warning = null;
        }

        return warning;
    }

    public static bool TryParse(string value, out TrackerEngineKind kind)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "sharpmod":
            case "classic":
            case "legacy":
                kind = TrackerEngineKind.SharpMod;
                return true;
            case "port":
            case "tracker":
            case "csharp":
            case "managed":
                kind = TrackerEngineKind.Port;
                return true;
            case "libopenmpt":
            case "openmpt":
            case "libopenmptsharp":
                kind = TrackerEngineKind.LibOpenMPT;
                return true;
            default:
                kind = TrackerEngineKind.Port;
                return false;
        }
    }

    private static string Name(TrackerEngineKind kind) => kind switch
    {
        TrackerEngineKind.LibOpenMPT => "libopenmpt",
        TrackerEngineKind.Port => "port",
        _ => "sharpmod",
    };
}
