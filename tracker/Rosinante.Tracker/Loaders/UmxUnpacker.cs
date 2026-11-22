using System;
using System.Buffers.Binary;
using System.Text;

namespace Rosinante.Tracker.Loaders;

/// <summary>
/// Unreal Engine 1 music packages (<c>.umx</c>): a small Unreal package wrapper
/// around one MOD/S3M/XM/IT module. The package header and export table use
/// FCompactIndex values, so the module payload has to be located by walking the
/// tables instead of scanning for magic alone. Layout follows libxmp's
/// <c>umx_load.c</c> (which in turn follows the Unreal package documentation).
///
/// The payload is returned as a byte array and then parsed by the normal
/// module loaders; UMX is only a container.
/// </summary>
internal static class UmxUnpacker
{
    private const uint PackageTag = 0x9E2A83C1;
    private const int HeaderSize = 36;

    public static bool LooksLikeUmx(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize) return false;
        if (ReadU32(data, 0) != PackageTag) return false;
        int version = ReadU16(data, 4); // uint16 version + uint16 licensee mode
        return version is > 0 and < 500;
    }

    /// <summary>
    /// Extracts the embedded module. Returns false for a malformed package or a
    /// payload that is not one of the tracker formats this library supports.
    /// </summary>
    public static bool TryUnpack(ReadOnlySpan<byte> data, out byte[] module)
    {
        module = [];
        if (!LooksLikeUmx(data)) return false;

        int version = ReadU16(data, 4); // uint16 version + uint16 licensee mode
        int nameCount = ReadI32(data, 12);
        int nameOffset = ReadI32(data, 16);
        int exportCount = ReadI32(data, 20);
        int exportOffset = ReadI32(data, 24);
        int importOffset = ReadI32(data, 32);

        if (nameCount < 0 || exportCount <= 0
            || nameOffset < HeaderSize || exportOffset < HeaderSize
            || importOffset < HeaderSize
            || nameOffset >= data.Length || exportOffset >= data.Length
            || importOffset >= data.Length)
        {
            return TryScanForModule(data, out module);
        }

        if (TryReadFirstExport(data, version, nameCount, nameOffset, exportOffset,
                out string? typeName, out int payloadOffset, out int payloadSize))
        {
            ReadOnlySpan<byte> payload = data[payloadOffset..];
            if (payloadSize > 0 && payloadSize < payload.Length)
                payload = payload[..payloadSize];

            string? detected = DetectPayload(payload);
            bool declaredMatches = typeName is not null
                && (string.Equals(detected, typeName, StringComparison.Ordinal)
                    || (typeName == "S3M" && detected == "IT"));

            if (declaredMatches || detected is not null)
            {
                module = payload.ToArray();
                return true;
            }
        }

        return TryScanForModule(data, out module);
    }

    private static bool TryReadFirstExport(ReadOnlySpan<byte> data, int version,
        int nameCount, int nameOffset, int exportOffset,
        out string? typeName, out int payloadOffset, out int payloadSize)
    {
        typeName = null;
        payloadOffset = 0;
        payloadSize = 0;

        int pos = exportOffset;
        if (!TryReadFci(data, ref pos, out _)) return false; // class
        if (!TryReadFci(data, ref pos, out _)) return false; // super

        // Group/package index is a plain DWORD for the UE1-era versions.
        if (version >= 60) pos += 4;

        if (!TryReadFci(data, ref pos, out _)) return false; // object name
        pos += 4; // object flags
        if (!TryReadFci(data, ref pos, out int serialSize)) return false;
        if (!TryReadFci(data, ref pos, out int serialOffset)) return false;

        if (serialSize <= 0 || serialOffset < 0 || serialOffset >= data.Length)
            return false;

        if (!TryReadObjectHeader(data, version, serialOffset,
                out int typeNameIndex, out payloadOffset, out payloadSize))
            return false;

        typeName = ReadName(data, version, nameCount, nameOffset, typeNameIndex)
            ?.ToUpperInvariant();
        if (typeName is not ("IT" or "S3M" or "XM" or "MOD"))
            return false;

        return true;
    }

    private static bool TryReadObjectHeader(ReadOnlySpan<byte> data, int version,
        int serialOffset, out int typeNameIndex, out int payloadOffset, out int payloadSize)
    {
        typeNameIndex = -1;
        payloadOffset = 0;
        payloadSize = 0;

        int pos = serialOffset;
        if (version < 40) pos += 8;
        if (version < 60) pos += 16;
        if (pos >= data.Length) return false;

        if (!TryReadFci(data, ref pos, out _)) return false; // object properties junk
        if (!TryReadFci(data, ref pos, out typeNameIndex)) return false;

        // UE1 export objects carry an extra 4-byte export-size field.
        if (version > 61) pos += 4;

        if (!TryReadFci(data, ref pos, out int objectSize)) return false;
        if (objectSize <= 0 || pos < 0 || pos >= data.Length) return false;

        int remaining = data.Length - pos;
        payloadOffset = pos;
        payloadSize = Math.Min(objectSize, remaining);
        return payloadSize > 0;
    }

    /// <summary>
    /// Best-effort fallback for packages whose tables are damaged or encode the
    /// payload type differently. Finds the first plausible tracker header and
    /// lets the real loader validate it.
    /// </summary>
    private static bool TryScanForModule(ReadOnlySpan<byte> data, out byte[] module)
    {
        module = [];
        for (int i = HeaderSize; i + 4 <= data.Length; i++)
        {
            if (data[i] == (byte)'I' && data[i + 1] == (byte)'M'
                && data[i + 2] == (byte)'P' && data[i + 3] == (byte)'M')
            {
                module = data[i..].ToArray();
                return true;
            }

            if (data[i] == (byte)'S' && data[i + 1] == (byte)'C'
                && data[i + 2] == (byte)'R' && data[i + 3] == (byte)'M' && i >= 44)
            {
                module = data[(i - 44)..].ToArray();
                return true;
            }

            if (i + 17 <= data.Length
                && data.Slice(i, 17).SequenceEqual("Extended Module: "u8))
            {
                module = data[i..].ToArray();
                return true;
            }

            if (i + 1084 <= data.Length && HasModMagic(data.Slice(i + 1080, 4)))
            {
                module = data[i..].ToArray();
                return true;
            }
        }

        return false;
    }

    private static string? DetectPayload(ReadOnlySpan<byte> payload)
    {
        if (payload.Length >= 4 && payload[..4].SequenceEqual("IMPM"u8))
            return "IT";
        if (payload.Length >= 48 && payload.Slice(44, 4).SequenceEqual("SCRM"u8))
            return "S3M";
        if (payload.Length >= 17 && payload[..17].SequenceEqual("Extended Module: "u8))
            return "XM";
        if (payload.Length >= 1084 && HasModMagic(payload.Slice(1080, 4)))
            return "MOD";
        return null;
    }

    private static bool HasModMagic(ReadOnlySpan<byte> magic)
    {
        if (magic.SequenceEqual("M.K."u8) || magic.SequenceEqual("M!K!"u8)
            || magic.SequenceEqual("M&K!"u8) || magic.SequenceEqual("N.T."u8)
            || magic.SequenceEqual("PATT"u8) || magic.SequenceEqual("FLT4"u8)
            || magic.SequenceEqual("CD81"u8) || magic.SequenceEqual("OCTA"u8)
            || magic.SequenceEqual("OKTA"u8))
            return true;

        if (magic[1] == (byte)'C' && magic[2] == (byte)'H' && magic[3] == (byte)'N'
            && magic[0] >= (byte)'1' && magic[0] <= (byte)'9')
            return true;

        return magic[2] == (byte)'C' && magic[3] == (byte)'H'
            && magic[0] >= (byte)'0' && magic[0] <= (byte)'9'
            && magic[1] >= (byte)'0' && magic[1] <= (byte)'9';
    }

    private static string? ReadName(ReadOnlySpan<byte> data, int version, int count,
        int offset, int index)
    {
        if (index < 0 || index >= count || offset < 0 || offset >= data.Length)
            return null;

        int pos = offset;
        for (int i = 0; i <= index; i++)
        {
            if (pos < 0 || pos >= data.Length) return null;

            if (version >= 64)
            {
                int length = (sbyte)data[pos];
                if (length <= 0 || pos + 1 + length > data.Length) return null;
                if (i == index)
                    return Encoding.UTF8.GetString(data.Slice(pos + 1, length - 1));
                pos += length + 5; // length byte + chars (incl. NUL) + 4-byte flags
            }
            else
            {
                int end = data[pos..].IndexOf((byte)0);
                if (end < 0) return null;
                if (i == index)
                    return Encoding.UTF8.GetString(data.Slice(pos, end));
                pos += end + 1 + 4;
            }
        }

        return null;
    }

    private static bool TryReadFci(ReadOnlySpan<byte> data, ref int pos, out int value)
    {
        value = 0;
        if (pos < 0 || pos >= data.Length) return false;

        int first = data[pos++];
        int result = first & 0x3F;

        if ((first & 0x40) != 0)
        {
            if (pos >= data.Length) return false;
            int b1 = data[pos++];
            result |= (b1 & 0x7F) << 6;

            if ((b1 & 0x80) != 0)
            {
                if (pos >= data.Length) return false;
                int b2 = data[pos++];
                result |= (b2 & 0x7F) << 13;

                if ((b2 & 0x80) != 0)
                {
                    if (pos >= data.Length) return false;
                    int b3 = data[pos++];
                    result |= (b3 & 0x7F) << 20;

                    if ((b3 & 0x80) != 0)
                    {
                        if (pos >= data.Length) return false;
                        int b4 = data[pos++];
                        result |= (b4 & 0x3F) << 27;
                    }
                }
            }
        }

        if ((first & 0x80) != 0) result = -result;
        value = result;
        return true;
    }

    private static uint ReadU32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);

    private static int ReadI32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

    private static int ReadU16(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
