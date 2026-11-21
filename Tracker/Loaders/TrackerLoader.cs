using System;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Single entry point for module loading. Format detection lives here so the
/// game never has to know which loader to call. S3M and XM are recognised but
/// rejected with a roadmap message until their loaders land in M4/M5.
/// </summary>
public static class TrackerLoader
{
    private static ReadOnlySpan<byte> S3MMagic => "SCRM"u8;
    private static ReadOnlySpan<byte> XMMagic => "Extended Module: "u8;

    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        if (data.Length >= XMMagic.Length && data[..XMMagic.Length].SequenceEqual(XMMagic))
            throw new UnsupportedModuleException("XM support lands in milestone M5");

        if (data.Length >= 0x30 && data.Slice(0x2C, 4).SequenceEqual(S3MMagic))
            throw new UnsupportedModuleException("S3M support lands in milestone M4");

        if (ModLoader.LooksLikeMod(data))
            return ModLoader.Load(data);

        throw new UnsupportedModuleException(
            $"unrecognised module container ({data.Length} bytes)");
    }

    public static string DetectFormat(ReadOnlySpan<byte> data)
    {
        if (data.Length >= XMMagic.Length && data[..XMMagic.Length].SequenceEqual(XMMagic)) return "XM";
        if (data.Length >= 0x30 && data.Slice(0x2C, 4).SequenceEqual(S3MMagic)) return "S3M";
        if (ModLoader.LooksLikeMod(data)) return "MOD";
        return "unknown";
    }
}
