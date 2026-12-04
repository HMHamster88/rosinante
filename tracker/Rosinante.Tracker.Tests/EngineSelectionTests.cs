using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class EngineSelectionTests
{
    [Fact]
    public void DefaultIsPort()
    {
        Reset();
        Assert.Equal(TrackerEngineKind.Port, TrackerEngineSelection.Kind);
    }

    [Fact]
    public void PortIsAvailable()
    {
        Assert.True(TrackerEngineSelection.IsAvailable(TrackerEngineKind.Port));
    }

    [Fact]
    public void SharpModWasRemoved()
    {
        Assert.False(TrackerEngineSelection.IsAvailable(TrackerEngineKind.SharpMod));
    }

    [Fact]
    public void RequestingSharpModWarnsAndKeepsPort()
    {
        Reset();
        string? warning = TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=sharpmod" });

        Assert.NotNull(warning);
        Assert.Contains("removed", warning!);
        Assert.Equal(TrackerEngineKind.Port, TrackerEngineSelection.Kind);
    }

    [Fact]
    public void PortSelectionIsSilent()
    {
        Reset();
        Assert.Null(TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=port" }));
        Assert.Equal(TrackerEngineKind.Port, TrackerEngineSelection.Kind);
    }

    [Fact]
    public void UnknownValueWarns()
    {
        Reset();
        string? warning = TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=modplug" });
        Assert.NotNull(warning);
        Assert.Contains("unknown", warning!);
    }

    [Fact]
    public void IgnoresUnrelatedArguments()
    {
        Reset();
        Assert.Null(TrackerEngineSelection.ApplyCommandLine(new[] { "--smoke", "--autoquit=5" }));
    }

    [Theory]
    [InlineData("port")]
    [InlineData("tracker")]
    [InlineData("csharp")]
    [InlineData("managed")]
    public void PortAliasesParse(string value)
    {
        Assert.True(TrackerEngineSelection.TryParse(value, out TrackerEngineKind kind));
        Assert.Equal(TrackerEngineKind.Port, kind);
    }

    [Theory]
    [InlineData("sharpmod")]
    [InlineData("classic")]
    [InlineData("legacy")]
    public void SharpModAliasesStillParse(string value)
    {
        Assert.True(TrackerEngineSelection.TryParse(value, out TrackerEngineKind kind));
        Assert.Equal(TrackerEngineKind.SharpMod, kind);
    }

    [Theory]
    [InlineData("libopenmpt")]
    [InlineData("openmpt")]
    [InlineData("libopenmptsharp")]
    public void LibOpenMPTAliasesParse(string value)
    {
        Assert.True(TrackerEngineSelection.TryParse(value, out TrackerEngineKind kind));
        Assert.Equal(TrackerEngineKind.LibOpenMPT, kind);
    }

    private static void Reset() =>
        TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=port" });
}
