using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class EngineSelectionTests
{
    [Fact]
    public void DefaultIsSharpMod()
    {
        Reset();
        Assert.Equal(TrackerEngineKind.SharpMod, TrackerEngineSelection.Kind);
    }

    [Fact]
    public void PortIsNotAvailableYet()
    {
        Assert.False(TrackerEngineSelection.IsAvailable(TrackerEngineKind.Port));
    }

    [Fact]
    public void RequestingPortWarnsAndKeepsSharpMod()
    {
        Reset();
        string? warning = TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=port" });

        Assert.NotNull(warning);
        Assert.Contains("not available", warning!);
        Assert.Equal(TrackerEngineKind.SharpMod, TrackerEngineSelection.Kind);
    }

    [Fact]
    public void SharpModSelectionIsSilent()
    {
        Reset();
        Assert.Null(TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=sharpmod" }));
        Assert.Equal(TrackerEngineKind.SharpMod, TrackerEngineSelection.Kind);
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
    public void SharpModAliasesParse(string value)
    {
        Assert.True(TrackerEngineSelection.TryParse(value, out TrackerEngineKind kind));
        Assert.Equal(TrackerEngineKind.SharpMod, kind);
    }

    private static void Reset() =>
        TrackerEngineSelection.ApplyCommandLine(new[] { "--engine=sharpmod" });
}
