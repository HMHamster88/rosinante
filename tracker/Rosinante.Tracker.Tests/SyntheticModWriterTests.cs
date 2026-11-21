using System;
using System.Linq;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class SyntheticModWriterTests
{
    private const int HeaderSize = 20 + 31 * 30;      // 950 for a 31-instrument MOD
    private const int PatternSize = 64 * 4 * 4;       // 1024

    private static ModFixture Fixture(string name) =>
        ModFixtureCatalog.All.Single(fixture => fixture.Name == name);

    [Fact]
    public void WritesHeaderOrdersAndSignature()
    {
        byte[] bytes = SyntheticModWriter.Build(Fixture("timing-baseline").Spec);

        Assert.True(bytes.Length >= HeaderSize + 2 + 128 + 4 + PatternSize);
        Assert.Equal((byte)1, bytes[950]);            // song length
        Assert.Equal((byte)0, bytes[951]);            // restart
        Assert.Equal((byte)0, bytes[952]);            // order 0
        Assert.Equal("M.K.", System.Text.Encoding.ASCII.GetString(bytes, 1080, 4));
    }

    [Fact]
    public void WritesEffectCellInThePatternData()
    {
        byte[] bytes = SyntheticModWriter.Build(Fixture("speed-03").Spec);
        int cell = 1084; // header + song length/restart + order table + signature

        Assert.Equal(0x00, bytes[cell]);   // no sample, no period
        Assert.Equal(0x00, bytes[cell + 1]);
        Assert.Equal(0x0F, bytes[cell + 2]); // effect F
        Assert.Equal(0x03, bytes[cell + 3]); // parameter 03
    }

    [Fact]
    public void WritesNoteCellAndSampleHeader()
    {
        SyntheticModSpec spec = Fixture("sample-note").Spec;
        byte[] bytes = SyntheticModWriter.Build(spec);
        int cell = 1084;

        Assert.Equal(0x01, bytes[cell]);     // period 428 = 0x01AC
        Assert.Equal(0xAC, bytes[cell + 1]);
        Assert.Equal(0x10, bytes[cell + 2]); // sample 1 in the low nibble
        Assert.Equal(0x00, bytes[cell + 3]);

        // First sample header: length in words, big-endian, at 20 + 22.
        int words = (bytes[42] << 8) | bytes[43];
        Assert.Equal(spec.Sample!.Data.Length / 2, words);
        Assert.Equal(64, spec.Sample.Volume);
    }

    [Fact]
    public void PatternDataPrecedesSampleData()
    {
        SyntheticModSpec spec = Fixture("sample-note").Spec;
        byte[] bytes = SyntheticModWriter.Build(spec);
        int sampleOffset = 1084 + PatternSize;

        Assert.Equal(spec.Sample!.Data.Length, bytes.Length - sampleOffset);
        Assert.Equal(spec.Sample.Data[0], bytes[sampleOffset]);
    }

    [Fact]
    public void BuildIsDeterministic()
    {
        SyntheticModSpec spec = Fixture("loop-nested").Spec;
        Assert.Equal(SyntheticModWriter.Build(spec), SyntheticModWriter.Build(spec));
    }

    [Fact]
    public void SupportsFifteenInstrumentModules()
    {
        var spec = new SyntheticModSpec
        {
            InstrumentCount = 15,
            Signature = null,
        };
        spec.Orders.Add(0);
        spec.Patterns.Add(new SyntheticPattern());

        byte[] bytes = SyntheticModWriter.Build(spec);

        Assert.Equal(20 + 15 * 30 + 2 + 128 + PatternSize, bytes.Length);
    }

    [Fact]
    public void RejectsOrdersWithoutPatterns()
    {
        var spec = new SyntheticModSpec();
        spec.Orders.Add(3);
        spec.Patterns.Add(new SyntheticPattern());

        Assert.Throws<ArgumentException>(() => SyntheticModWriter.Build(spec));
    }

    [Fact]
    public void RejectsSignatureMismatch()
    {
        var spec = new SyntheticModSpec { InstrumentCount = 15, Signature = "M.K." };
        spec.Orders.Add(0);
        spec.Patterns.Add(new SyntheticPattern());

        Assert.Throws<ArgumentException>(() => SyntheticModWriter.Build(spec));
    }

    [Fact]
    public void EveryCatalogFixtureBuilds()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            byte[] bytes = SyntheticModWriter.Build(fixture.Spec);
            Assert.True(bytes.Length > HeaderSize, fixture.Name);
        }
    }

    [Fact]
    public void CatalogNamesAndFilesAreUnique()
    {
        Assert.Equal(ModFixtureCatalog.All.Count,
            ModFixtureCatalog.All.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(ModFixtureCatalog.All.Count,
            ModFixtureCatalog.All.Select(f => f.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
