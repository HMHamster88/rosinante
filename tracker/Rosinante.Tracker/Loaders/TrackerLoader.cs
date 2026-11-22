using System;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Single entry point for module loading. Format detection lives here so the
/// game never has to know which loader to call. Every malformed input leaves
/// through <see cref="UnsupportedModuleException"/>, never a raw index/stream
/// exception, so callers can treat a bad file as "unsupported".
/// </summary>
public static class TrackerLoader
{
    public static TrackerModule Load(ReadOnlySpan<byte> data)
    {
        if (UmxUnpacker.LooksLikeUmx(data))
        {
            if (!UmxUnpacker.TryUnpack(data, out byte[] module))
                throw new UnsupportedModuleException("UMX package contains no tracker module");
            return Load(module);
        }

        if (XmLoader.LooksLikeXm(data))
            return Run(XmLoader.Load, data, "XM");

        if (S3MLoader.LooksLikeS3M(data))
            return Run(S3MLoader.Load, data, "S3M");

        if (ItLoader.LooksLikeIt(data))
            return Run(ItLoader.Load, data, "IT");

        if (ModLoader.LooksLikeMod(data))
            return Run(ModLoader.Load, data, "MOD");

        throw new UnsupportedModuleException(
            $"unrecognised module container ({data.Length} bytes)");
    }

    public static string DetectFormat(ReadOnlySpan<byte> data)
    {
        if (UmxUnpacker.LooksLikeUmx(data))
        {
            if (!UmxUnpacker.TryUnpack(data, out byte[] module))
                return "UMX";
            return DetectFormat(module);
        }

        if (XmLoader.LooksLikeXm(data)) return "XM";
        if (S3MLoader.LooksLikeS3M(data)) return "S3M";
        if (ItLoader.LooksLikeIt(data)) return "IT";
        if (ModLoader.LooksLikeMod(data)) return "MOD";
        return "unknown";
    }

    private delegate TrackerModule Loader(ReadOnlySpan<byte> data);

    private static TrackerModule Run(Loader loader, ReadOnlySpan<byte> data, string format)
    {
        try
        {
            return loader(data);
        }
        catch (UnsupportedModuleException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new UnsupportedModuleException(
                $"{format} loader rejected a malformed file: {ex.Message}", ex);
        }
    }
}
