using System;
using System.IO;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class TrackerLoaderTests
{
    [Fact]
    public void DispatchesModFiles()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.mod"));
        TrackerModule module = TrackerLoader.Load(bytes);
        Assert.Equal("MOD", module.Info.Format);
    }

    [Fact]
    public void DetectsKnownContainers()
    {
        Assert.Equal("MOD", TrackerLoader.DetectFormat(File.ReadAllBytes(
            Path.Combine(RepoPaths.Corpus, "test.mod"))));
        Assert.Equal("S3M", TrackerLoader.DetectFormat(File.ReadAllBytes(
            Path.Combine(RepoPaths.Corpus, "test.s3m"))));
        Assert.Equal("XM", TrackerLoader.DetectFormat(File.ReadAllBytes(
            Path.Combine(RepoPaths.Corpus, "test.xm"))));
        Assert.Equal("IT", TrackerLoader.DetectFormat(File.ReadAllBytes(
            Path.Combine(RepoPaths.Music, "Organic.it"))));
    }

    [Fact]
    public void LoadsS3MFiles()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.s3m"));
        TrackerModule module = TrackerLoader.Load(bytes);
        Assert.Equal("S3M", module.Info.Format);
    }

    [Fact]
    public void LoadsXmFiles()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.xm"));
        TrackerModule module = TrackerLoader.Load(bytes);
        Assert.Equal("XM", module.Info.Format);
    }

    [Fact]
    public void ImpulseTrackerIsRecognisedUntilM8()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "Organic.it"));
        UnsupportedModuleException error =
            Assert.Throws<UnsupportedModuleException>(() => TrackerLoader.Load(bytes));
        Assert.Contains("M8", error.Message);
    }

    [Fact]
    public void UnknownContainerIsRejected()
    {
        Assert.Equal("unknown", TrackerLoader.DetectFormat(new byte[1024]));
        Assert.Throws<UnsupportedModuleException>(() => TrackerLoader.Load(new byte[1024]));
    }
}
