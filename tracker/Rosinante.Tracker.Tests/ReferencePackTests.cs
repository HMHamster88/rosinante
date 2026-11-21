using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Testing;
using Rosinante.Tracker.Testing.Reference;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class ReferencePackTests
{
    private static readonly string[] LibraryTracks =
    {
        "2nd_pm.s3m", "aryx.s3m", "CRONOLOG.S3M", "DEADLOCK.XM", "elw-sick.xm",
        "ELYSIUM.MOD", "external.xm", "Godown.xm", "space_debris.mod", "stardstm.mod",
        "Run.it", "Organic.it", "Uttitle.it",
        "Foregone.it",
    };

    public static IEnumerable<object[]> PackFiles() =>
        Directory.Exists(RepoPaths.Reference)
            ? Directory.EnumerateFiles(RepoPaths.Reference, "*.json")
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => new object[] { Path.GetFileName(path) })
            : Enumerable.Empty<object[]>();

    [Fact]
    public void PackExistsForEveryLibraryTrack()
    {
        Assert.True(Directory.Exists(RepoPaths.Reference),
            $"reference pack missing at {RepoPaths.Reference}");

        foreach (string track in LibraryTracks)
        {
            string json = Path.Combine(RepoPaths.Reference, track + ".json");
            Assert.True(File.Exists(RepoPaths.Music + "\\" + track), $"library module missing: {track}");
            Assert.True(File.Exists(json), $"reference missing for {track}");
        }
    }

    [Theory]
    [MemberData(nameof(PackFiles))]
    public void ReferenceDocumentIsSelfConsistent(string fileName)
    {
        ReferenceTrack track = ReferenceJson.Read(Path.Combine(RepoPaths.Reference, fileName));

        Assert.Equal(1, track.Schema);
        Assert.False(string.IsNullOrWhiteSpace(track.File));
        Assert.Equal(fileName, track.File + ".json");
        Assert.Contains(track.Format, new[] { "MOD", "S3M", "XM", "IT" });
        Assert.True(track.DurationSeconds > 1, $"{track.File}: suspicious duration");
        Assert.True(track.Orders > 0, $"{track.File}: no orders");
        Assert.True(track.Channels > 0, $"{track.File}: no channels");
        Assert.Equal(track.DurationSamples / (double)track.SampleRate, track.DurationSeconds, 3);

        Assert.Equal(44100, track.SampleRate);
        Assert.Equal(EnvelopeBuilder.DefaultBucketSeconds, track.Envelope.BucketSeconds, 3);
        Assert.NotEmpty(track.Envelope.Rms);
        Assert.Equal(track.Envelope.Rms.Length, track.Envelope.Peak.Length);

        int expectedBuckets = (int)Math.Ceiling(track.DurationSeconds / track.Envelope.BucketSeconds);
        Assert.InRange(track.Envelope.Rms.Length, expectedBuckets - 1, expectedBuckets + 1);
    }

    [Theory]
    [MemberData(nameof(PackFiles))]
    public void ExcerptsMatchTheirEnvelopeSlice(string fileName)
    {
        ReferenceTrack track = ReferenceJson.Read(Path.Combine(RepoPaths.Reference, fileName));

        double fullPeak = track.Envelope.Peak.Length == 0 ? 0 : track.Envelope.Peak.Max();
        if (fullPeak <= 0)
        {
            // Timing-only fixtures are silent by design; they carry no excerpts.
            Assert.Empty(track.Excerpts);
            return;
        }

        Assert.NotEmpty(track.Excerpts);

        foreach (ReferenceExcerpt excerpt in track.Excerpts)
        {
            string path = Path.Combine(RepoPaths.Reference, excerpt.File);
            Assert.True(File.Exists(path), $"{track.File}: missing excerpt {excerpt.File}");

            WavData wav = WavFile.Read(path);
            Assert.Equal(44100, wav.SampleRate);
            Assert.Equal(2, wav.Channels);
            Assert.InRange(wav.DurationSeconds, 0.9, 1.05);
            Assert.Equal(excerpt.SampleRate, wav.SampleRate);
            Assert.Equal(excerpt.Channels, wav.Channels);
            Assert.InRange(excerpt.StartSeconds, 0, track.DurationSeconds - 0.5);

            EnvelopeData local = EnvelopeBuilder.Build(wav.Samples, wav.Channels, wav.SampleRate);
            double excerptMean = local.Rms.Length == 0 ? 0 : local.Rms.Average();
            double sliceMean = SliceMean(track.Envelope, excerpt.StartSeconds, excerpt.Seconds);

            if (sliceMean >= 10)
            {
                Assert.InRange(excerptMean, sliceMean * 0.5, sliceMean * 1.5 + 8);
                Assert.True(local.Peak.Max() <= fullPeak + 1);
            }
        }
    }

    [Fact]
    public void NoRenderedWavFilesBesideModules()
    {
        foreach (string directory in new[] { RepoPaths.Music, RepoPaths.TestMusic })
        {
            foreach (string wav in Directory.EnumerateFiles(directory, "*.wav", SearchOption.TopDirectoryOnly))
                Assert.Fail($"stray render beside modules: {wav} (openmpt123 writes next to the input)");
        }
    }

    [Fact]
    public void UpstreamCorpusIsPresent()
    {
        foreach (string name in new[] { "test.mod", "test.s3m", "test.xm" })
        {
            string path = Path.Combine(RepoPaths.Corpus, name);
            Assert.True(File.Exists(path), $"missing upstream fixture {name}");
            Assert.True(new FileInfo(path).Length > 512, $"{name} looks truncated");
        }
    }

    private static double SliceMean(EnvelopeData envelope, double startSeconds, double seconds)
    {
        int first = Math.Max(0, (int)Math.Floor(startSeconds / envelope.BucketSeconds));
        int count = Math.Max(1, (int)Math.Round(seconds / envelope.BucketSeconds));
        int last = Math.Min(envelope.Rms.Length, first + count);
        if (last <= first) return 0;
        return envelope.Rms[first..last].Average();
    }
}
