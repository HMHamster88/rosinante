using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Tables;
using Rosinante.Tracker.Testing.Reference;
using Rosinante.Tracker.Testing.Synthetic;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class ModLoaderTests
{
    [Fact]
    public void LoadsEverySyntheticFixture()
    {
        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            byte[] bytes = SyntheticModWriter.Build(fixture.Spec);
            TrackerModule module = ModLoader.Load(bytes);

            Assert.Equal(fixture.Spec.Title, module.Info.Title);
            Assert.Equal("MOD", module.Info.Format);
            Assert.Equal(4, module.ChannelCount);
            Assert.Equal(fixture.Spec.Orders.Select(order => (int)order).ToArray(),
                module.OrderList.ToArray());
            Assert.Equal(fixture.Spec.Patterns.Count, module.Patterns.Count);
            Assert.Equal(fixture.Spec.InstrumentCount, module.Samples.Count);
            Assert.Equal(fixture.Spec.RestartOrder, module.RestartOrder);
            Assert.Equal(6, module.InitialSpeed);
            Assert.Equal(125, module.InitialTempo);

            for (int pattern = 0; pattern < fixture.Spec.Patterns.Count; pattern++)
            {
                SyntheticPattern expectedPattern = fixture.Spec.Patterns[pattern];
                for (int row = 0; row < SyntheticPattern.Rows; row++)
                {
                    for (int channel = 0; channel < SyntheticPattern.Channels; channel++)
                    {
                        ModCell expected = expectedPattern.Get(row, channel);
                        TrackerCell actual = module.Patterns[pattern][row, channel];

                        Assert.Equal(expected.Sample, actual.Instrument);
                        Assert.Equal(TrackerCell.NoVolume, actual.Volume);

                        (TrackerEffect effect, byte param) = ExpectedEffect(expected.Effect, expected.Parameter);
                        Assert.Equal(effect, actual.Effect);
                        Assert.Equal(param, actual.EffectParam);

                        if (expected.Period == 0)
                            Assert.False(actual.HasNote);
                    }
                }
            }
        }
    }

    [Fact]
    public void ConvertsPeriod428ToC5()
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == "sample-note");
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));

        TrackerCell cell = module.Patterns[0][0, 0];
        Assert.Equal(61, cell.Note);          // C-5, matching OpenMPT's table
        Assert.Equal(1, cell.Instrument);
    }

    [Fact]
    public void DecodesBreakRowsAsBcd()
    {
        TrackerModule eight = Load("break-08");
        Assert.Equal(TrackerEffect.PatternBreak, eight.Patterns[0][8, 0].Effect);
        Assert.Equal(8, eight.Patterns[0][8, 0].EffectParam);

        TrackerModule sixteen = Load("jump-and-break");
        Assert.Equal(TrackerEffect.PatternBreak, sixteen.Patterns[0][8, 1].Effect);
        Assert.Equal(16, sixteen.Patterns[0][8, 1].EffectParam); // file stores 0x16
    }

    [Fact]
    public void MapsEffectSemantics()
    {
        ModFixture fixture = EffectFixture(
            ModCell.Fx(0x00, 0x37),
            ModCell.Fx(0x09, 0x10),
            ModCell.Fx(0x0F, 0x03),
            ModCell.Fx(0x0F, 0x96),
            ModCell.Empty);

        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));

        AssertCell(module, 0, TrackerEffect.Arpeggio, 0x37);
        AssertCell(module, 1, TrackerEffect.SampleOffset, 0x10);
        AssertCell(module, 2, TrackerEffect.SetSpeed, 0x03);
        AssertCell(module, 3, TrackerEffect.SetTempo, 0x96);
        AssertCell(module, 4, TrackerEffect.None, 0);
    }

    [Fact]
    public void ConvertsSampleHeaderAndData()
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == "sample-note");
        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(fixture.Spec));
        TrackerSample sample = module.Samples[0];

        Assert.Equal("fixture", sample.Name);
        Assert.Equal(64, sample.Length);
        Assert.Equal(0, sample.LoopStart);
        Assert.Equal(64, sample.LoopLength);
        Assert.True(sample.HasLoop);
        Assert.Equal(64, sample.Volume);
        Assert.Equal(0, sample.Finetune);
        Assert.Equal(8363, sample.C5Speed);
        Assert.Equal(fixture.Spec.Sample!.Data, sample.Data);
        Assert.False(sample.Is16Bit);
    }

    [Fact]
    public void ClampsLoopsThatOverrunTheSample()
    {
        ModFixture fixture = ModFixtureCatalog.All.Single(f => f.Name == "sample-note");
        byte[] bytes = SyntheticModWriter.Build(fixture.Spec);

        // Header slot 1: loop length lives at bytes 48..49 (big-endian words).
        bytes[48] = 0x03;
        bytes[49] = 0xE8; // 1000 words = 2000 bytes, far beyond the 64-byte sample

        TrackerModule module = ModLoader.Load(bytes);
        TrackerSample sample = module.Samples[0];

        Assert.Equal(0, sample.LoopStart);
        Assert.Equal(sample.Length, sample.LoopLength);
        Assert.True(sample.HasLoop);
    }

    [Fact]
    public void HandlesFifteenInstrumentModules()
    {
        var spec = new SyntheticModSpec { InstrumentCount = 15, Signature = null };
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        pattern[0, 0] = ModCell.Note(1, 1712);
        spec.Patterns.Add(pattern);

        TrackerModule module = ModLoader.Load(SyntheticModWriter.Build(spec));

        Assert.Equal(15, module.Samples.Count);
        Assert.Equal(4, module.ChannelCount);
        Assert.Equal(37, module.Patterns[0][0, 0].Note); // 1712 = C-3
    }

    [Fact]
    public void LoadsUpstreamFixtureAgainstAnIndependentDecoder()
    {
        string path = Path.Combine(RepoPaths.Corpus, "test.mod");
        byte[] raw = File.ReadAllBytes(path);
        TrackerModule module = ModLoader.Load(raw);

        int songLength = raw[950];
        int maxOrder = 0;
        for (int i = 0; i < songLength; i++)
            maxOrder = Math.Max(maxOrder, raw[952 + i]);

        Assert.Equal(songLength, module.OrderList.Count);
        Assert.Equal(maxOrder + 1, module.Patterns.Count);
        Assert.Equal(31, module.Samples.Count);
        Assert.Equal(4, module.ChannelCount);

        const int patternBase = 1084;
        for (int pattern = 0; pattern < module.Patterns.Count; pattern++)
        {
            for (int row = 0; row < 64; row++)
            {
                for (int channel = 0; channel < 4; channel++)
                {
                    int offset = patternBase + ((pattern * 64 + row) * 4 + channel) * 4;
                    byte b0 = raw[offset];
                    byte b1 = raw[offset + 1];
                    byte b2 = raw[offset + 2];
                    byte b3 = raw[offset + 3];

                    TrackerCell cell = module.Patterns[pattern][row, channel];
                    int period = ((b0 & 0x0F) << 8) | b1;

                    Assert.Equal((b2 >> 4) | (b0 & 0x10), cell.Instrument);
                    (TrackerEffect effect, byte param) = ExpectedEffect(b2 & 0x0F, b3);
                    Assert.Equal(effect, cell.Effect);
                    Assert.Equal(param, cell.EffectParam);
                    if (period == 0)
                        Assert.False(cell.HasNote);
                }
            }
        }
    }

    [Theory]
    [InlineData("ELYSIUM.MOD")]
    [InlineData("space_debris.mod")]
    [InlineData("stardstm.mod")]
    public void LibraryModsMatchTheOpenMptReferenceMetadata(string name)
    {
        string modulePath = Path.Combine(RepoPaths.Music, name);
        ReferenceTrack reference = ReferenceJson.Read(Path.Combine(RepoPaths.Reference, name + ".json"));
        TrackerModule module = ModLoader.Load(File.ReadAllBytes(modulePath));

        Assert.Equal(reference.Orders, module.OrderList.Count);
        Assert.Equal(reference.Patterns, module.Patterns.Count);
        Assert.Equal(reference.Channels, module.ChannelCount);
        Assert.Equal(reference.Samples, module.Samples.Count);
        Assert.Equal("MOD", module.Info.Format);

        foreach (int order in module.OrderList)
        {
            Assert.True(order < module.Patterns.Count, $"{name}: order {order} has no pattern");
        }

        for (int pattern = 0; pattern < module.Patterns.Count; pattern++)
        {
            for (int row = 0; row < 64; row++)
            {
                for (int channel = 0; channel < module.ChannelCount; channel++)
                {
                    TrackerCell cell = module.Patterns[pattern][row, channel];
                    Assert.True(cell.Instrument <= module.Samples.Count,
                        $"{name}: instrument {cell.Instrument} out of range");
                    Assert.NotEqual(TrackerEffect.Invalid, cell.Effect);
                }
            }
        }
    }

    [Theory]
    [InlineData(3424, 25)]
    [InlineData(1712, 37)]
    [InlineData(856, 49)]
    [InlineData(428, 61)]
    [InlineData(214, 73)]
    [InlineData(113, 84)]
    [InlineData(1700, 37)]   // nearer to 1712 than 1616
    [InlineData(1460, 40)]   // nearer to 1440 than 1524
    [InlineData(0, 0)]
    [InlineData(0x0FFF, 0)]
    public void PeriodToNoteMatchesOpenMpt(int period, int expectedNote)
    {
        Assert.Equal(expectedNote, ProTrackerTables.PeriodToNote((ushort)period));
    }

    [Fact]
    public void RejectsShortFiles()
    {
        Assert.Throws<UnsupportedModuleException>(() => ModLoader.Load(new byte[10]));
        Assert.False(ModLoader.LooksLikeMod(new byte[10]));
    }

    [Fact]
    public void RejectsStartrekkerFlt8ForNow()
    {
        byte[] bytes = new byte[1084];
        System.Text.Encoding.ASCII.GetBytes("FLT8").CopyTo(bytes, 1080);

        Assert.Throws<UnsupportedModuleException>(() => ModLoader.Load(bytes));
        Assert.False(ModLoader.LooksLikeMod(bytes));
    }

    private static TrackerModule Load(string fixtureName) =>
        ModLoader.Load(SyntheticModWriter.Build(
            ModFixtureCatalog.All.Single(f => f.Name == fixtureName).Spec));

    private static void AssertCell(TrackerModule module, int row, TrackerEffect effect, byte param)
    {
        TrackerCell cell = module.Patterns[0][row, 0];
        Assert.Equal(effect, cell.Effect);
        Assert.Equal(param, cell.EffectParam);
    }

    private static ModFixture EffectFixture(params ModCell[] cells)
    {
        var spec = new SyntheticModSpec();
        spec.Orders.Add(0);
        var pattern = new SyntheticPattern();
        for (int i = 0; i < cells.Length; i++)
            pattern[i, 0] = cells[i];
        spec.Patterns.Add(pattern);

        return new ModFixture
        {
            Name = "effect-mapping",
            Description = "Inline effect-mapping fixture.",
            Spec = spec,
        };
    }

    /// <summary>Spec-level mapping, written independently of the loader for comparison.</summary>
    private static (TrackerEffect Effect, byte Param) ExpectedEffect(int command, byte param)
    {
        if (command == 0 && param == 0)
            return (TrackerEffect.None, 0);

        if (command == 0x0F)
            return param < 0x20
                ? (TrackerEffect.SetSpeed, param)
                : (TrackerEffect.SetTempo, param);

        TrackerEffect effect = command switch
        {
            0x00 => TrackerEffect.Arpeggio,
            0x01 => TrackerEffect.PortamentoUp,
            0x02 => TrackerEffect.PortamentoDown,
            0x03 => TrackerEffect.TonePortamento,
            0x04 => TrackerEffect.Vibrato,
            0x05 => TrackerEffect.TonePortamentoVolumeSlide,
            0x06 => TrackerEffect.VibratoVolumeSlide,
            0x07 => TrackerEffect.Tremolo,
            0x08 => TrackerEffect.Panning8,
            0x09 => TrackerEffect.SampleOffset,
            0x0A => TrackerEffect.VolumeSlide,
            0x0B => TrackerEffect.PositionJump,
            0x0C => TrackerEffect.SetVolume,
            0x0D => TrackerEffect.PatternBreak,
            0x0E => TrackerEffect.ModCommandExtended,
            _ => TrackerEffect.None,
        };

        if (effect == TrackerEffect.PatternBreak)
            param = (byte)(((param >> 4) * 10) + (param & 0x0F));

        return (effect, param);
    }
}
