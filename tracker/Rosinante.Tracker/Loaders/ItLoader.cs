using System;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Impulse Tracker loader. M8.1 ports OpenMPT's <c>soundlib/Load_it.cpp</c> and
/// <c>soundlib/ITCompression.cpp</c>; until that lands the container is
/// recognised here so callers get one clear M8 message instead of "unknown
/// format". See <c>tracker/IT_PLAN.md</c>.
/// </summary>
public static class ItLoader
{
    public static bool LooksLikeIt(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[..4].SequenceEqual("IMPM"u8);

    public static TrackerModule Load(ReadOnlySpan<byte> data) =>
        throw new UnsupportedModuleException(
            "Impulse Tracker support lands in milestone M8 (see tracker/IT_PLAN.md)");
}
