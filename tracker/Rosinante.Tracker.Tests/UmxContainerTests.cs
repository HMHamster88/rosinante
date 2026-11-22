using System;
using System.Collections.Generic;
using System.IO;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Xunit;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// UMX is an Unreal package wrapper around a normal module. These tests build
/// small packages around the upstream loader fixtures (old and new name-table
/// encodings) and verify that the container is transparent to callers.
/// </summary>
public sealed class UmxContainerTests
{
    [Theory]
    [InlineData(61, "MOD", "test.mod")]
    [InlineData(64, "MOD", "test.mod")]
    [InlineData(68, "MOD", "test.mod")]
    [InlineData(61, "S3M", "test.s3m")]
    [InlineData(64, "S3M", "test.s3m")]
    [InlineData(68, "S3M", "test.s3m")]
    [InlineData(61, "XM", "test.xm")]
    [InlineData(64, "XM", "test.xm")]
    [InlineData(68, "XM", "test.xm")]
    public void UnpacksAndLoadsCorpusModules(int version, string format, string file)
    {
        byte[] module = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, file));
        byte[] umx = Pack(module, format, version);

        Assert.Equal(format, TrackerLoader.DetectFormat(umx));

        TrackerModule direct = TrackerLoader.Load(module);
        TrackerModule unpacked = TrackerLoader.Load(umx);
        Assert.Equal(format, unpacked.Info.Format);
        Assert.Equal(direct.Info.Title, unpacked.Info.Title);
        Assert.Equal(direct.ChannelCount, unpacked.ChannelCount);
        Assert.Equal(direct.OrderList.Count, unpacked.OrderList.Count);
        Assert.Equal(direct.Patterns.Count, unpacked.Patterns.Count);
        Assert.Equal(direct.Samples.Count, unpacked.Samples.Count);
    }

    [Theory]
    [InlineData(61)]
    [InlineData(64)]
    [InlineData(68)]
    public void UnpacksItModule(int version)
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "it-instrument.it");
        byte[] module = File.ReadAllBytes(fixture);
        byte[] umx = Pack(module, "IT", version);

        Assert.Equal("IT", TrackerLoader.DetectFormat(umx));
        TrackerModule unpacked = TrackerLoader.Load(umx);
        Assert.Equal("IT", unpacked.Info.Format);
        Assert.Equal(TrackerLoader.Load(module).Info.Title, unpacked.Info.Title);
    }

    [Fact]
    public void S3MTypeNameWithItPayloadIsAccepted()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules", "it-instrument.it");
        byte[] module = File.ReadAllBytes(fixture);
        byte[] umx = Pack(module, "S3M", 64);

        // Real UMX files occasionally declare S3M while carrying IT data.
        Assert.Equal("IT", TrackerLoader.DetectFormat(umx));
        Assert.Equal("IT", TrackerLoader.Load(umx).Info.Format);
    }

    [Fact]
    public void MismatchedDeclaredTypeFallsBackToPayloadMagic()
    {
        byte[] module = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.mod"));
        byte[] umx = Pack(module, "XM", 61);

        // The declared type does not match; the payload is still a valid MOD,
        // which the unpacker accepts and the loader validates.
        Assert.Equal("MOD", TrackerLoader.DetectFormat(umx));
        Assert.Equal("MOD", TrackerLoader.Load(umx).Info.Format);
    }

    [Fact]
    public void FallsBackToMagicScanWhenTablesAreBroken()
    {
        byte[] module = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.mod"));
        byte[] umx = Pack(module, "MOD", 61);

        // Break the export table pointer: the package is still a UMX container,
        // so the unpacker should find the module by signature.
        BitConverter.GetBytes(0).CopyTo(umx, 20); // exportCount = 0
        BitConverter.GetBytes(0).CopyTo(umx, 24); // exportOffset = 0

        Assert.Equal("MOD", TrackerLoader.DetectFormat(umx));
        Assert.Equal("MOD", TrackerLoader.Load(umx).Info.Format);
    }

    [Fact]
    public void TruncatedPackageIsRejected()
    {
        byte[] module = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.mod"));
        byte[] umx = Pack(module, "MOD", 61);
        byte[] truncated = umx[..Math.Min(64, umx.Length)];

        Assert.Throws<UnsupportedModuleException>(() => TrackerLoader.Load(truncated));
    }

    /// <summary>Builds a minimal Unreal-package wrapper around a module.</summary>
    private static byte[] Pack(byte[] module, string typeName, int version)
    {
        const int headerSize = 36;
        const int exportOffsetGuess = 4096;

        var names = new List<string> { "None", "Music", typeName };
        byte[] nameTable = BuildNameTable(names, version);

        // Object properties are skipped by the reader as one FCI "junk" value;
        // then the declared payload type and its size follow.
        var objectHeader = new List<byte>();
        if (version < 40) objectHeader.AddRange(new byte[8]);
        if (version < 60) objectHeader.AddRange(new byte[16]);
        WriteFci(objectHeader, 1); // properties terminator approximation
        WriteFci(objectHeader, 2); // name-table index of the payload type
        if (version > 61) objectHeader.AddRange(new byte[4]); // UE1 export size
        WriteFci(objectHeader, module.Length);

        int nameOffset = headerSize;
        int exportOffset = nameOffset + nameTable.Length;
        int serialSize = objectHeader.Count + module.Length;

        // serialOffset depends on the encoded export entry length; iterate until
        // the compact-index widths stop changing.
        int serialOffset = exportOffsetGuess;
        byte[] exportEntry = [];
        for (int attempt = 0; attempt < 8; attempt++)
        {
            exportEntry = BuildExportEntry(version, serialSize, serialOffset);
            int next = exportOffset + exportEntry.Length;
            if (next == serialOffset) break;
            serialOffset = next;
        }

        var package = new List<byte>(serialOffset + serialSize);
        package.AddRange(BitConverter.GetBytes(0x9E2A83C1u));
        package.AddRange(BitConverter.GetBytes((uint)version));
        package.AddRange(BitConverter.GetBytes(0u)); // package flags
        package.AddRange(BitConverter.GetBytes(names.Count));
        package.AddRange(BitConverter.GetBytes(nameOffset));
        package.AddRange(BitConverter.GetBytes(1)); // export count
        package.AddRange(BitConverter.GetBytes(exportOffset));
        package.AddRange(BitConverter.GetBytes(0)); // import count
        package.AddRange(BitConverter.GetBytes(headerSize)); // import offset

        package.AddRange(nameTable);
        package.AddRange(exportEntry);
        package.AddRange(objectHeader);
        package.AddRange(module);

        return package.ToArray();
    }

    private static byte[] BuildNameTable(List<string> names, int version)
    {
        var table = new List<byte>();
        foreach (string name in names)
        {
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes(name);
            if (version >= 64)
                table.Add((byte)(bytes.Length + 1)); // includes terminator
            table.AddRange(bytes);
            table.Add(0); // NUL terminator
            table.AddRange(new byte[4]); // name flags
        }
        return table.ToArray();
    }

    private static byte[] BuildExportEntry(int version, int serialSize, int serialOffset)
    {
        var entry = new List<byte>();
        WriteFci(entry, 0); // class
        WriteFci(entry, 0); // super
        if (version >= 60) entry.AddRange(new byte[4]); // group/package index
        WriteFci(entry, 1); // object name ("Music")
        entry.AddRange(new byte[4]); // object flags
        WriteFci(entry, serialSize);
        WriteFci(entry, serialOffset);
        return entry.ToArray();
    }

    private static void WriteFci(List<byte> output, int value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));

        if (value < 0x40)
        {
            output.Add((byte)value);
            return;
        }

        if (value < 0x2000)
        {
            output.Add((byte)((value & 0x3F) | 0x40));
            output.Add((byte)((value >> 6) & 0x7F));
            return;
        }

        if (value < 0x100000)
        {
            output.Add((byte)((value & 0x3F) | 0x40));
            output.Add((byte)(((value >> 6) & 0x7F) | 0x80));
            output.Add((byte)((value >> 13) & 0x7F));
            return;
        }

        if (value < 0x8000000)
        {
            output.Add((byte)((value & 0x3F) | 0x40));
            output.Add((byte)(((value >> 6) & 0x7F) | 0x80));
            output.Add((byte)(((value >> 13) & 0x7F) | 0x80));
            output.Add((byte)((value >> 20) & 0x7F));
            return;
        }

        output.Add((byte)((value & 0x3F) | 0x40));
        output.Add((byte)(((value >> 6) & 0x7F) | 0x80));
        output.Add((byte)(((value >> 13) & 0x7F) | 0x80));
        output.Add((byte)(((value >> 20) & 0x7F) | 0x80));
        output.Add((byte)((value >> 27) & 0x3F));
    }
}
