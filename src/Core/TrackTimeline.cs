using System;
using System.Collections.Generic;
using Rosinante.TrackerGodot;

namespace Rosinante.Core;

/// <summary>
/// Queries over the per-instrument timeline stored on <see cref="TrackerSong"/>
/// (PLAN §12). Buckets are coarse time slices; coverage asks "for how much of the
/// track is at least one of the bound instruments playing?".
/// </summary>
public static class TrackTimeline
{
    public static float Coverage(TrackerSong song, IReadOnlyList<int> instruments)
    {
        int buckets = song.TimelineBuckets;
        if (buckets <= 0 || song.InstrumentBuckets.Length == 0) return 1f;

        int covered = 0;

        for (int bucket = 0; bucket < buckets; bucket++)
        {
            bool any = false;

            foreach (int instrument in instruments)
            {
                if (instrument <= 0) continue;

                int offset = instrument * buckets + bucket;
                if (offset < 0 || offset >= song.InstrumentBuckets.Length) continue;
                if (song.InstrumentBuckets[offset] <= 0) continue;

                any = true;
                break;
            }

            if (any) covered++;
        }

        return (float)covered / buckets;
    }

    /// <summary>Fraction of timeline buckets where one instrument has a note.</summary>
    public static float Coverage(TrackerSong song, int instrument)
    {
        int buckets = song.TimelineBuckets;
        if (buckets <= 0 || instrument <= 0 || song.InstrumentBuckets.Length < buckets)
            return 0f;

        int offset = instrument * buckets;
        if (offset + buckets > song.InstrumentBuckets.Length) return 0f;

        int covered = 0;
        for (int bucket = 0; bucket < buckets; bucket++)
            if (song.InstrumentBuckets[offset + bucket] > 0) covered++;

        return (float)covered / buckets;
    }

    /// <summary>Coverage for exactly two bound instruments (no list allocation).</summary>
    public static float Coverage(TrackerSong song, int first, int second)
    {
        int buckets = song.TimelineBuckets;
        if (buckets <= 0 || song.InstrumentBuckets.Length == 0) return 1f;

        int covered = 0;

        for (int bucket = 0; bucket < buckets; bucket++)
        {
            bool any = false;

            if (first > 0 && first < song.FirstPlaySeconds.Length)
            {
                int offset = first * buckets + bucket;
                if (offset >= 0 && offset < song.InstrumentBuckets.Length &&
                    song.InstrumentBuckets[offset] > 0) any = true;
            }

            if (!any && second > 0 && second < song.FirstPlaySeconds.Length)
            {
                int offset = second * buckets + bucket;
                if (offset >= 0 && offset < song.InstrumentBuckets.Length &&
                    song.InstrumentBuckets[offset] > 0) any = true;
            }

            if (any) covered++;
        }

        return (float)covered / buckets;
    }

    /// <summary>Notes across all instruments in one time slice (ribbon density).</summary>
    public static int Density(TrackerSong song, int bucket)
    {
        int buckets = song.TimelineBuckets;
        if (buckets <= 0) return 0;

        int total = 0;
        int stride = song.InstrumentBuckets.Length / buckets;

        for (int instrument = 1; instrument < stride; instrument++)
        {
            int offset = instrument * buckets + bucket;
            if (offset >= song.InstrumentBuckets.Length) break;
            total += song.InstrumentBuckets[offset];
        }

        return total;
    }

    /// <summary>
    /// True when the instrument has at least one note in the window
    /// <paramref name="fromSeconds"/> .. <paramref name="fromSeconds"/> +
    /// <paramref name="windowSeconds"/>. The song timeline is a first pass, so a
    /// window that crosses the end wraps to the start, matching looped playback.
    /// </summary>
    public static bool HasNotesInWindow(TrackerSong song, int instrument,
        double fromSeconds, double windowSeconds)
    {
        int buckets = song.TimelineBuckets;
        double length = song.LengthSeconds;
        if (buckets <= 0 || length <= 0.0 || windowSeconds <= 0.0 || instrument <= 0)
            return false;

        int offset = instrument * buckets;
        if (offset < 0 || offset + buckets > song.InstrumentBuckets.Length) return false;

        double start = fromSeconds % length;
        if (start < 0.0) start += length;

        int first = (int)Math.Floor(start / length * buckets);
        int last = (int)Math.Floor((start + windowSeconds) / length * buckets);
        if (last - first >= buckets) return true;

        for (int bucket = first; bucket <= last; bucket++)
        {
            int wrapped = bucket % buckets;
            if (wrapped < 0) wrapped += buckets;
            if (song.InstrumentBuckets[offset + wrapped] > 0) return true;
        }

        return false;
    }

    public static float FirstPlay(TrackerSong song, int instrument)
    {
        if (instrument <= 0 || instrument >= song.FirstPlaySeconds.Length) return -1f;
        return song.FirstPlaySeconds[instrument];
    }

    public static float MaxGap(TrackerSong song, int instrument)
    {
        if (instrument <= 0 || instrument >= song.MaxGapSeconds.Length) return 0f;
        return song.MaxGapSeconds[instrument];
    }

    public static string Clock(float seconds)
    {
        if (seconds < 0f) return "—";
        int total = (int)seconds;
        return $"{total / 60}:{total % 60:00}";
    }
}
