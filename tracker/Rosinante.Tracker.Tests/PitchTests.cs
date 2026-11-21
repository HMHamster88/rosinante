using Rosinante.Tracker.Tables;
using Xunit;

namespace Rosinante.Tracker.Tests;

public sealed class PitchTests
{
    [Theory]
    [InlineData(61, 0, 8287.14)]    // C-5, period 428 on the PAL clock
    [InlineData(49, 0, 4143.57)]    // C-4, period 856
    [InlineData(37, 0, 2071.78)]    // C-3, period 1712
    [InlineData(61, 1, 8345.64)]    // C-5 with finetune +1 (period 1700)
    public void ModFrequencyUsesOpenMptsPeriodTables(int note, int finetune, double expected)
    {
        Assert.Equal(expected, ProTrackerTables.ModFrequency(note, finetune), precision: 2);
    }

    [Fact]
    public void FinetuneNibbleMapsToSignedEighths()
    {
        Assert.Equal(0, ProTrackerTables.FinetuneFromNibble(0));
        Assert.Equal(7, ProTrackerTables.FinetuneFromNibble(7));
        Assert.Equal(-8, ProTrackerTables.FinetuneFromNibble(8));
        Assert.Equal(-1, ProTrackerTables.FinetuneFromNibble(15));
    }
}
