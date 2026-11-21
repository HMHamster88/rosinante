using System;
using System.Collections.Generic;

namespace Rosinante.Tracker;

public enum TrackerEngineKind
{
    /// <summary>
    /// Historical alias for the removed SharpMod engine. Parsed so old command
    /// lines do not fail, but it can no longer be selected.
    /// </summary>
    SharpMod,

    /// <summary>The managed OpenMPT port. The only shipping engine.</summary>
    Port,
}

/// <summary>
/// Chooses which tracker implementation the game instantiates. Kept in the
/// engine-neutral assembly so the selection can be unit-tested without Godot.
/// The switch is process-wide: exactly one engine drives music per run.
///
/// M6 removed the vendored SharpMod engine, so <see cref="TrackerEngineKind.Port"/>
/// is the default and an <c>--engine=sharpmod</c> request degrades with a warning.
/// </summary>
public static class TrackerEngineSelection
{
    public static TrackerEngineKind Kind { get; private set; } = TrackerEngineKind.Port;

    public static bool IsAvailable(TrackerEngineKind kind) => kind == TrackerEngineKind.Port;

    /// <summary>
    /// Applies <c>--engine=&lt;port|sharpmod&gt;</c>. Returns a human-readable
    /// warning when the requested engine cannot be used, otherwise null.
    /// Later arguments win, matching the rest of the command line.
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
                warning = $"unknown --engine value '{value}' (expected 'port'); using {Name(Kind)}";
                continue;
            }

            if (!IsAvailable(kind))
            {
                warning = $"engine '{Name(kind)}' was removed in M6; using {Name(Kind)}";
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
            default:
                kind = TrackerEngineKind.Port;
                return false;
        }
    }

    private static string Name(TrackerEngineKind kind) =>
        kind == TrackerEngineKind.Port ? "port" : "sharpmod";
}
