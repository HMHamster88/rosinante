using System;
using System.Collections.Generic;

namespace Rosinante.Tracker;

public enum TrackerEngineKind
{
    /// <summary>The vendored SharpMod engine that ships today.</summary>
    SharpMod,

    /// <summary>The managed OpenMPT port. Selectable only once it can render.</summary>
    Port,
}

/// <summary>
/// Chooses which tracker implementation the game instantiates. Kept in the
/// engine-neutral assembly so the selection can be unit-tested without Godot.
/// The switch is process-wide: exactly one engine drives music per run.
/// </summary>
public static class TrackerEngineSelection
{
    public static TrackerEngineKind Kind { get; private set; } = TrackerEngineKind.SharpMod;

    /// <summary>
    /// True when the implementation can actually play. The port stays
    /// unavailable until its first renderer milestone lands, so requesting it
    /// early degrades to SharpMod with a warning instead of going silent.
    /// </summary>
    public static bool IsAvailable(TrackerEngineKind kind) => kind == TrackerEngineKind.SharpMod;

    /// <summary>
    /// Applies <c>--engine=&lt;sharpmod|port&gt;</c>. Returns a human-readable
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
                warning = $"unknown --engine value '{value}' (expected 'sharpmod' or 'port'); using {Name(Kind)}";
                continue;
            }

            if (!IsAvailable(kind))
            {
                warning = $"engine '{Name(kind)}' is not available in this build yet; using {Name(Kind)}";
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
                kind = TrackerEngineKind.SharpMod;
                return false;
        }
    }

    private static string Name(TrackerEngineKind kind) =>
        kind == TrackerEngineKind.Port ? "port" : "sharpmod";
}
