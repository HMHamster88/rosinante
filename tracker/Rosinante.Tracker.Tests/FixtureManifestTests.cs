using System;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Testing.Reference;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class FixtureManifestTests
{
    private static string FixtureDir => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Modules");

    [Fact]
    public void CommittedFixturesCoverTheCatalog()
    {
        Assert.True(Directory.Exists(FixtureDir),
            $"fixture directory missing: {FixtureDir}; run tools/ReferenceGen fixtures");

        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            string module = Path.Combine(FixtureDir, fixture.FileName);
            string manifest = Path.Combine(FixtureDir, fixture.Name + ".json");

            Assert.True(File.Exists(module), $"missing fixture module {fixture.FileName}");
            Assert.True(File.Exists(manifest), $"missing fixture manifest {fixture.Name}.json");
        }
    }

    [Fact]
    public void FixtureBytesAreReproducible()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            byte[] expected = SyntheticModWriter.Build(fixture.Spec);
            byte[] actual = File.ReadAllBytes(Path.Combine(FixtureDir, fixture.FileName));
            Assert.True(expected.AsSpan().SequenceEqual(actual),
                $"{fixture.FileName} differs from the builder; regenerate with tools/ReferenceGen fixtures");
        }
    }

    [Fact]
    public void ManifestsMatchTheCatalog()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            ModFixtureManifest manifest =
                ModFixtureManifest.Read(Path.Combine(FixtureDir, fixture.Name + ".json"));

            Assert.Equal(fixture.Name, manifest.Name);
            Assert.Equal(fixture.FileName, manifest.File);
            Assert.Equal(fixture.Description, manifest.Description);
            Assert.Equal(fixture.TotalMilliseconds, manifest.TotalMilliseconds, 6);
            Assert.Equal(fixture.LoopOrder, manifest.LoopOrder);
            Assert.Equal(fixture.Segments.Count, manifest.Segments.Count);

            for (int i = 0; i < fixture.Segments.Count; i++)
            {
                TimelineSegment expected = fixture.Segments[i];
                TimelineSegment actual = manifest.Segments[i].ToSegment();
                Assert.Equal(expected, actual);
            }
        }
    }

    [Fact]
    public void ItFixturesAreReproducible()
    {
        Assert.Equal(SyntheticItWriter.BuildInstrumentFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-instrument.it")));
        Assert.Equal(SyntheticItWriter.BuildDuplicateFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-duplicate.it")));
        Assert.Equal(SyntheticItWriter.BuildEnvelopeFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-envelopes.it")));
        Assert.Equal(SyntheticItWriter.BuildPanEnvelopeFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-pan.it")));
        Assert.Equal(SyntheticItWriter.BuildPitchEnvelopeFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-pitch.it")));
        Assert.Equal(SyntheticItWriter.BuildAutoVibratoFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-autovibrato.it")));
        Assert.Equal(SyntheticItWriter.BuildCarryFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-carry.it")));
        Assert.Equal(SyntheticItWriter.BuildFrameDelayFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-delay.it")));
        Assert.Equal(SyntheticItWriter.BuildFilterFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-filter.it")));
        Assert.Equal(SyntheticItWriter.BuildFilterMacroFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-filter-zxx.it")));
        Assert.Equal(SyntheticItWriter.BuildFilterEnvelopeFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-filter-env.it")));
        Assert.Equal(SyntheticItWriter.BuildS7xFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-s7x.it")));
        Assert.Equal(SyntheticItWriter.BuildSwingFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-swing.it")));
        Assert.Equal(SyntheticItWriter.BuildPingPongFixture(),
            File.ReadAllBytes(Path.Combine(FixtureDir, "it-pingpong.it")));
    }

    [Fact]
    public void NoStrayFixtureFiles()
    {
        var expected = ModFixtureCatalog.All
            .SelectMany(fixture => new[] { fixture.FileName, fixture.Name + ".json" })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        expected.Add("it-instrument.it");
        expected.Add("it-duplicate.it");
        expected.Add("it-envelopes.it");
        expected.Add("it-pan.it");
        expected.Add("it-pitch.it");
        expected.Add("it-autovibrato.it");
        expected.Add("it-carry.it");
        expected.Add("it-delay.it");
        expected.Add("it-filter.it");
        expected.Add("it-filter-zxx.it");
        expected.Add("it-filter-env.it");
        expected.Add("it-s7x.it");
        expected.Add("it-swing.it");
        expected.Add("it-pingpong.it");

        foreach (string file in Directory.EnumerateFiles(FixtureDir))
        {
            Assert.True(expected.Contains(Path.GetFileName(file)),
                $"unexpected file in fixtures: {Path.GetFileName(file)}");
        }
    }
}
