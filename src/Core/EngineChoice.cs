using Godot;
using System;
using Rosinante.Tracker;

namespace Rosinante.Core;

/// <summary>
/// Applies <c>--engine=port|libopenmpt</c> once per process. The managed port is
/// the default; <c>libopenmpt</c> selects the LibOpenMPTSharp adapter when it is
/// compiled into the tracker assembly. Requesting the removed SharpMod engine
/// logs a warning and keeps the current engine.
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
