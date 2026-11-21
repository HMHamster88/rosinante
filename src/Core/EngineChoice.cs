using Godot;
using System;
using Rosinante.Tracker;

namespace Rosinante.Core;

/// <summary>
/// Applies <c>--engine=port|sharpmod</c> once per process. The managed port is
/// the only engine since M6; requesting the removed SharpMod engine logs a
/// warning and keeps the port.
/// </summary>
public static class EngineChoice
{
    private static bool _configured;

    public static TrackerEngineKind Kind => TrackerEngineSelection.Kind;

    public static void ConfigureFromCommandLine()
    {
        if (_configured)
            return;

        _configured = true;

        bool requested = false;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--engine=", StringComparison.Ordinal))
            {
                requested = true;
                break;
            }
        }

        string? warning = TrackerEngineSelection.ApplyCommandLine(OS.GetCmdlineUserArgs());
        if (warning is not null)
            GD.PushWarning("tracker engine: " + warning);
        else if (requested)
            GD.Print($"tracker engine: {TrackerEngineSelection.Kind.ToString().ToLowerInvariant()}");
    }
}
