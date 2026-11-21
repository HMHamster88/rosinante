using System;

namespace Rosinante.Tracker.Modules;

/// <summary>
/// One pattern, normalised to <see cref="TrackerCell"/> values. Rows are
/// row-major so the mixer and the row-event pipeline can walk a row
/// sequentially.
/// </summary>
public sealed class TrackerPattern
{
    private readonly TrackerCell[] _cells;

    public TrackerPattern(int rowCount, int channelCount, TrackerCell[] cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channelCount);
        ArgumentNullException.ThrowIfNull(cells);

        if (cells.Length != rowCount * channelCount)
            throw new ArgumentException("cell buffer does not match the pattern dimensions", nameof(cells));

        RowCount = rowCount;
        ChannelCount = channelCount;
        _cells = cells;
    }

    public int RowCount { get; }
    public int ChannelCount { get; }

    public TrackerCell this[int row, int channel] => _cells[row * ChannelCount + channel];

    public bool TryGetCell(int row, int channel, out TrackerCell cell)
    {
        if ((uint)row >= (uint)RowCount || (uint)channel >= (uint)ChannelCount)
        {
            cell = TrackerCell.Empty;
            return false;
        }

        cell = _cells[row * ChannelCount + channel];
        return true;
    }
}
