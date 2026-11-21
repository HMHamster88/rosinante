using System;
using System.IO;
using Rosinante.Tracker.IO;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Xunit;

namespace Rosinante.Tracker.Tests;

/// <summary>
/// The loader must never throw anything except the two documented exceptions,
/// no matter how broken the input is. These tests are cheap and catch the
/// bounds bugs that fuzzing a 4-month port would otherwise find much later.
/// </summary>
public sealed class ModLoaderRobustnessTests
{
    [Fact]
    public void TruncatedFilesOnlyThrowDocumentedExceptions()
    {
        byte[] full = File.ReadAllBytes(Path.Combine(RepoPaths.Corpus, "test.mod"));

        for (int length = 0; length <= full.Length; length += 37)
        {
            var slice = full.AsSpan(0, length);
            try
            {
                ModLoader.Load(slice);
            }
            catch (UnsupportedModuleException) { }
            catch (BinaryFormatException) { }
        }
    }

    [Fact]
    public void RandomisedHeadersOnlyThrowDocumentedExceptions()
    {
        var random = new Random(1234567);
        var buffer = new byte[1084 + 1024 * 4];

        for (int iteration = 0; iteration < 40; iteration++)
        {
            random.NextBytes(buffer);
            System.Text.Encoding.ASCII.GetBytes("M.K.").CopyTo(buffer, 1080);
            buffer[950] = (byte)random.Next(1, 129);   // song length
            buffer[951] = (byte)random.Next(0, 128);   // restart

            for (int i = 0; i < 128; i++)
                buffer[952 + i] = (byte)random.Next(0, 4); // keep pattern indices small

            try
            {
                ModLoader.Load(buffer);
            }
            catch (UnsupportedModuleException) { }
            catch (BinaryFormatException) { }
        }
    }

    [Fact]
    public void LoadingIsRepeatable()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Music, "stardstm.mod"));

        TrackerModule first = ModLoader.Load(bytes);
        TrackerModule second = ModLoader.Load(bytes);

        Assert.Equal(first.OrderList.Count, second.OrderList.Count);
        Assert.Equal(first.Patterns.Count, second.Patterns.Count);
        Assert.Equal(first.Samples.Count, second.Samples.Count);

        TrackerCell a = first.Patterns[0][0, 0];
        TrackerCell b = second.Patterns[0][0, 0];
        Assert.Equal(a.Note, b.Note);
        Assert.Equal(a.Instrument, b.Instrument);
        Assert.Equal(a.Effect, b.Effect);
        Assert.Equal(a.EffectParam, b.EffectParam);
    }
}
