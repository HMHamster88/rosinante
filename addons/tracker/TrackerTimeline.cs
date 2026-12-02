using System;
using Rosinante.Tracker;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Playback;

namespace Rosinante.TrackerGodot;

/// <summary>
/// Offline scan of a module's first pass into a per-sample timeline. Runs once
/// per module (at import or first load) and is stored on <see cref="TrackerSong"/>.
///
/// Row times come from <see cref="SongLength.Rows"/>, the same walk that computes
/// the song duration, so tempo changes, pattern breaks and pattern loops line up
/// with what the player actually does. Pattern jumps past the first pass are not
/// included, matching OpenMPT's "song length" definition.
/// </summary>
public static class TrackerTimeline
{
    public const int BucketCount = 1024;

    public static void Fill(TrackerSong song, TrackerModule module)
    {
        System.Collections.Generic.IReadOnlyList<RowTiming> rows = SongLength.Rows(module);

        int samples = module.Samples.Count + 1;
        var first = new float[samples];
        var last = new float[samples];
        var maxGap = new float[samples];
        var buckets = new int[samples * BucketCount];

        var rowStart = new float[rows.Count];
        var rowOrder = new int[rows.Count];
        var rowRow = new int[rows.Count];

        var orderStart = new float[module.OrderList.Count];
        for (int i = 0; i < orderStart.Length; i++) orderStart[i] = -1f;
        var orderPatterns = new int[module.OrderList.Count];
        for (int i = 0; i < orderPatterns.Length; i++) orderPatterns[i] = module.OrderList[i];

        for (int i = 0; i < samples; i++)
        {
            first[i] = -1f;
            last[i] = -1f;
        }

        int channels = Math.Max(1, module.ChannelCount);
        var channelInstrument = new int[channels];

        double seconds = song.LengthSeconds;
        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            RowTiming timing = rows[rowIndex];
            rowStart[rowIndex] = (float)timing.StartSeconds;
            rowOrder[rowIndex] = timing.Order;
            rowRow[rowIndex] = timing.Row;

            if (timing.Order >= 0 && timing.Order < orderStart.Length
                && orderStart[timing.Order] < 0f)
            {
                orderStart[timing.Order] = (float)timing.StartSeconds;
            }

            if (timing.Pattern < 0 || timing.Pattern >= module.Patterns.Count)
                continue;

            TrackerPattern pattern = module.Patterns[timing.Pattern];
            for (int channel = 0; channel < channels; channel++)
            {
                if (channel < module.ChannelMuted.Count && module.ChannelMuted[channel])
                    continue;
                if (!pattern.TryGetCell(timing.Row, channel, out TrackerCell cell))
                    continue;

                if (cell.HasInstrument)
                    channelInstrument[channel] = cell.Instrument;

                if (!cell.HasNote || cell.Note >= TrackerCell.NoteCut)
                    continue;

                int instrument = cell.HasInstrument ? cell.Instrument : channelInstrument[channel];
                int sample = TrackerNoteMap.ResolveSample(module, instrument, cell.Note);
                if (sample <= 0 || sample >= samples) continue;

                double time = timing.StartSeconds;

                if (first[sample] < 0f)
                {
                    first[sample] = (float)time;
                    // Leading silence is itself the first gap.
                    if (time > maxGap[sample]) maxGap[sample] = (float)time;
                }
                else if (last[sample] >= 0f)
                {
                    float gap = (float)time - last[sample];
                    if (gap > maxGap[sample]) maxGap[sample] = gap;
                }

                last[sample] = (float)time;

                int bucket = seconds > 0
                    ? Math.Clamp((int)(time / seconds * BucketCount), 0, BucketCount - 1)
                    : 0;
                buckets[sample * BucketCount + bucket]++;
            }
        }

        song.TimelineBuckets = BucketCount;
        song.TimelineTotalRows = rows.Count;
        song.TimelineRowSeconds = (float)(seconds > 0 && rows.Count > 0
            ? seconds / rows.Count
            : 0.125);
        song.FirstPlaySeconds = first;
        song.MaxGapSeconds = maxGap;
        song.InstrumentBuckets = buckets;
        song.RowStartSeconds = rowStart;
        song.RowOrder = rowOrder;
        song.RowRow = rowRow;
        song.OrderStartSeconds = orderStart;
        song.OrderPatterns = orderPatterns;
    }
}
