using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Xunit;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// M7 hardening: malformed and truncated modules must fail through
/// <see cref="UnsupportedModuleException"/> (or load as a best-effort module),
/// never with a raw index/stream exception. This is the contract the game's
/// importer relies on.
/// </summary>
public sealed class LoaderRobustnessTests
{
    public static IEnumerable<object[]> ModuleFiles()
    {
        foreach (string name in new[] { "test.mod", "test.s3m", "test.xm" })
            yield return new object[] { Path.Combine(RepoPaths.Corpus, name) };

        foreach (string name in new[]
        {
            "CRONOLOG.S3M", "2nd_pm.s3m", "aryx.s3m",
            "DEADLOCK.XM", "elw-sick.xm", "external.xm", "Godown.xm",
            "ELYSIUM.MOD", "space_debris.mod", "stardstm.mod",
            "Run.it", "Organic.it", "Uttitle.it", "Foregone.it",
        })
        {
            yield return new object[] { Path.Combine(RepoPaths.Music, name) };
        }

        string fixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules");
        yield return new object[] { Path.Combine(fixtureDir, "it-instrument.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-duplicate.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-envelopes.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-pan.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-pitch.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-autovibrato.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-carry.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-delay.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-filter.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-filter-zxx.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-filter-env.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-s7x.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-swing.it") };
        yield return new object[] { Path.Combine(fixtureDir, "it-pingpong.it") };
    }

    [Theory]
    [MemberData(nameof(ModuleFiles))]
    public void TruncatedFilesFailCleanly(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        var cuts = new List<int> { 0, 1, 2, 4, 8, 16, 24, 32, 64, 96, 128, 256, 512, 1080, 1084 };
        cuts.Add(data.Length / 4);
        cuts.Add(data.Length / 2);
        cuts.Add(data.Length - 1);

        foreach (int cut in cuts.Where(c => c >= 0 && c < data.Length).Distinct())
        {
            byte[] prefix = data.AsSpan(0, cut).ToArray();
            AssertLoadsOrRejects(prefix, $"{Path.GetFileName(path)} cut at {cut}");
        }
    }

    [Theory]
    [MemberData(nameof(ModuleFiles))]
    public void CorruptedBytesFailCleanly(string path)
    {
        byte[] data = File.ReadAllBytes(path);

        for (int step = 1; step <= 24; step++)
        {
            int offset = (int)((long)data.Length * step / 25);
            byte[] copy = (byte[])data.Clone();
            copy[offset] ^= 0xFF;
            AssertLoadsOrRejects(copy, $"{Path.GetFileName(path)} byte {offset} flipped");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(64)]
    [InlineData(1024)]
    public void RandomBodiesAreRejected(int length)
    {
        var random = new Random(1234 + length);
        var data = new byte[length];
        random.NextBytes(data);

        Assert.Throws<UnsupportedModuleException>(() => TrackerLoader.Load(data));
        Assert.Equal("unknown", TrackerLoader.DetectFormat(data));
    }

    private static void AssertLoadsOrRejects(byte[] data, string label)
    {
        try
        {
            TrackerModule module = TrackerLoader.Load(data);
            // A best-effort load is acceptable for a truncated file, but the
            // result must still be a coherent module.
            Assert.True(module.ChannelCount > 0, label);
            Assert.True(module.OrderList.Count > 0, label);
        }
        catch (UnsupportedModuleException)
        {
            // Expected path for most truncations.
        }
    }
}
