using System;
using SharpMod;

namespace SharpModGodot;

/// <summary>
/// Offline scan of a module's patterns into a per-instrument timeline. Runs once
/// per module (at import or first load) and is stored on <see cref="SharpModSong"/>.
///
/// The addon exposes no pattern API, so this uses the read-only cell view added to
/// the vendored engine. Like the addon's play counts, pattern jumps (Bxx) and
/// breaks (Dxx) are not simulated: the scan walks the linear order list.
/// </summary>
public static class SharpModTimeline
{
    public const int BucketCount = 64;

    public static void Fill(SharpModSong song, SoundFile file)
    {
        int[] orderPatterns = file.GetPlayablePatterns();
        int patterns = file.PatternCount;
        int orders = orderPatterns.Length;
        if(orders <= 0) orders = 1;

        int totalRows = orders * 64;
        double seconds = file.Length > 0 ? file.Length : 0;
        double rowSeconds = seconds > 0 && totalRows > 0 ? seconds / totalRows : 0.125;

        int instruments = Math.Max(1, file.Instruments.Length);
        var first = new float[instruments];
        var last = new float[instruments];
        var maxGap = new float[instruments];
        var buckets = new int[instruments * BucketCount];

        for(int i = 0; i < instruments; i++) {
            first[i] = -1f;
            last[i] = -1f;
        }

        int channels = Math.Max(1, (int)file.ActiveChannels);
        var channelInstrument = new int[channels];

        int globalRow = 0;
        for(int orderIndex = 0; orderIndex < orders; orderIndex++) {
            int pattern = orderIndex < orderPatterns.Length ? orderPatterns[orderIndex] : -1;
            if(pattern < 0 || pattern >= patterns) break;

            for(int row = 0; row < 64; row++) {
                for(int channel = 0; channel < channels; channel++) {
                    if(!file.TryReadCell(pattern, row, channel, out int instrument, out bool hasNote)) break;
                    if(!hasNote) continue;

                    if(instrument > 0 && instrument < instruments) channelInstrument[channel] = instrument;
                    int used = instrument > 0 ? instrument : channelInstrument[channel];
                    if(used <= 0 || used >= instruments) continue;

                    double time = (globalRow + row) * rowSeconds;

                    if(first[used] < 0f) {
                        first[used] = (float)time;
                        // Leading silence is itself the first gap.
                        if(time > maxGap[used]) maxGap[used] = (float)time;
                    } else if(last[used] >= 0f) {
                        float gap = (float)time - last[used];
                        if(gap > maxGap[used]) maxGap[used] = gap;
                    }

                    last[used] = (float)time;

                    int bucket = seconds > 0
                        ? Math.Clamp((int)(time / seconds * BucketCount), 0, BucketCount - 1)
                        : 0;
                    buckets[used * BucketCount + bucket]++;
                }
            }

            globalRow += 64;
        }

        song.TimelineBuckets = BucketCount;
        song.TimelineTotalRows = totalRows;
        song.TimelineRowSeconds = (float)rowSeconds;
        song.FirstPlaySeconds = first;
        song.MaxGapSeconds = maxGap;
        song.InstrumentBuckets = buckets;
    }
}
