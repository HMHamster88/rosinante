using Godot;
using Rosinante.Tracker;

namespace Rosinante.Core;

/// <summary>
/// Applies <c>--engine=sharpmod|port</c> once per process. The managed port is
/// selectable but not yet able to render, so requesting it logs a warning and
/// keeps the shipping engine; M6 flips the default.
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
        string? warning = TrackerEngineSelection.ApplyCommandLine(OS.GetCmdlineUserArgs());
        if (warning is not null)
            GD.PushWarning("tracker engine: " + warning);
        else if (TrackerEngineSelection.Kind != TrackerEngineKind.SharpMod)
            GD.Print($"tracker engine: {TrackerEngineSelection.Kind.ToString().ToLowerInvariant()}");
    }
}
