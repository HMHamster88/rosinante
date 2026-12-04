using System;
using System.Collections.Generic;
using Rosinante.Tracker.Modules;

namespace Rosinante.Tracker.Playback;

/// <summary>
/// One row visited by the song-length walk, with its exact start time and the
/// speed/tempo that are in effect when the row starts (before the row's own
/// speed/tempo effects run).
/// </summary>
public readonly record struct RowTiming(
    int Order,
    int Pattern,
    int Row,
    double StartSeconds,
    double DurationSeconds,
    int Speed,
    int Tempo);

/// <summary>
/// First-pass song length, in seconds. Walks the order list exactly like the
/// player (speed, tempo, breaks, jumps, pattern loops, pattern delay) and stops
/// at the first backward jump, matching OpenMPT's "song length" semantics.
/// </summary>
public static class SongLength
{
    private const int MaxTicks = 1_000_000;

    public static double Seconds(TrackerModule module, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);

        double end = 0;
        Walk(module, sampleRate, static (int _, int _, int _, double start, double duration, int _, int _, ref double state) =>
            state = Math.Max(state, start + duration), ref end);
        return end;
    }

    /// <summary>
    /// Every row visited by the first pass, in playback order, with its exact
    /// start time. The loadout timeline scans this instead of assuming a
    /// constant row length, so tempo changes, pattern breaks and loops line up
    /// with what the player actually does.
    /// </summary>
    public static IReadOnlyList<RowTiming> Rows(TrackerModule module, int sampleRate = 44100)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);

        var rows = new List<RowTiming>();
        Walk(module, sampleRate, (int order, int pattern, int row, double start, double duration,
            int speed, int tempo, ref List<RowTiming> state) =>
            state.Add(new RowTiming(order, pattern, row, start, duration, speed, tempo)), ref rows);
        return rows;
    }

    private delegate void RowVisitor<TState>(
        int order, int pattern, int row, double start, double duration,
        int speed, int tempo, ref TState state);

    private static void Walk<TState>(TrackerModule module, int sampleRate,
        RowVisitor<TState> visit, ref TState state)
    {
        int order = 0;
        int row = 0;
        int nextOrder = 1;
        int speed = module.InitialSpeed;
        int tempo = module.InitialTempo;

        Span<int> loopStart = stackalloc int[32];
        Span<int> loopCount = stackalloc int[32];
        loopStart.Fill(-1);

        int patternDelay = 0;
        int frameDelay = 0;
        double seconds = 0;
        int ticks = 0;

        while (ResolveOrder(module, ref order, out int pattern))
        {
            int patternRows = module.Patterns[pattern].RowCount;
            if (row >= patternRows)
                row = patternRows - 1;
            nextOrder = order + 1;

            int jumpOrder = -1;
            int jumpRow = 0;
            bool hasJump = false;
            int loopJumpRow = -1;

            int oldSpeed = speed;
            int oldTempo = tempo;

            for (int channel = 0; channel < module.ChannelCount; channel++)
            {
                if (!module.Patterns[pattern].TryGetCell(row, channel, out TrackerCell cell))
                    continue;

                switch (cell.Effect)
                {
                    case TrackerEffect.SetSpeed:
                        if (cell.EffectParam > 0)
                            speed = cell.EffectParam;
                        break;

                    case TrackerEffect.SetTempo:
                        if (cell.EffectParam >= 0x20)
                            tempo = cell.EffectParam;
                        break;

                    case TrackerEffect.PatternBreak:
                        hasJump = true;
                        if (jumpOrder < 0)
                            jumpOrder = nextOrder;
                        jumpRow = cell.EffectParam & 0x3F;
                        break;

                    case TrackerEffect.PositionJump:
                        hasJump = true;
                        jumpOrder = cell.EffectParam & 0x7F;
                        jumpRow = 0;
                        break;

                    case TrackerEffect.ModCommandExtended:
                        ApplyModExtended(cell.EffectParam, row, channel,
                            loopStart, loopCount, ref patternDelay, ref loopJumpRow);
                        break;

                    case TrackerEffect.S3MCommandExtended:
                        ApplyS3MExtended(cell.EffectParam, row, channel,
                            loopStart, loopCount, ref patternDelay, ref frameDelay, ref loopJumpRow);
                        break;
                }
            }

            int rowTicks = (speed + frameDelay) * (patternDelay + 1);
            if (rowTicks <= 0)
                rowTicks = 1;

            // ProTracker applies a tempo change after the row's first tick.
            // OpenMPT computes each tick in whole samples with muldiv(rate, 5, bpm*2).
            long firstTick = TickSamples(sampleRate, oldTempo);
            long tick = TickSamples(sampleRate, tempo);
            double rowDuration = (firstTick + (rowTicks - 1) * tick) / (double)sampleRate;

            visit(order, pattern, row, seconds, rowDuration, oldSpeed, oldTempo, ref state);
            seconds += rowDuration;

            patternDelay = 0;
            frameDelay = 0;
            ticks += rowTicks;
            if (ticks > MaxTicks)
                break;

            // Advance exactly as the player does.
            if (loopJumpRow >= 0)
            {
                row = loopJumpRow;
            }
            else if (hasJump)
            {
                if (jumpOrder <= order)
                    break; // first pass ends at the loop point
                order = jumpOrder;
                row = jumpRow;
            }
            else
            {
                row++;
                if (row >= patternRows)
                {
                    order = nextOrder;
                    row = 0;
                }
            }
        }
    }

    /// <summary>OpenMPT's classic tempo: muldiv(rate, 5, bpm * 2), which truncates.</summary>
    private static long TickSamples(int sampleRate, int tempo) =>
        ((long)sampleRate * 5) / (tempo * 2L);

    private static bool ResolveOrder(TrackerModule module, ref int order, out int pattern)
    {
        while (order >= 0 && order < module.OrderList.Count)
        {
            pattern = module.OrderList[order];
            if (pattern == 0xFE)
            {
                order++;
                continue;
            }

            if (pattern >= module.Patterns.Count)
                break;

            return true;
        }

        pattern = 0;
        return false;
    }

    private static void ApplyModExtended(
        byte param, int row, int channel,
        Span<int> loopStart, Span<int> loopCount,
        ref int patternDelay, ref int loopJumpRow)
    {
        switch (param >> 4)
        {
            case 0x6:
                ApplyPatternLoop(param & 0x0F, row, channel, loopStart, loopCount, ref loopJumpRow);
                break;
            case 0xE:
                patternDelay = Math.Max(patternDelay, param & 0x0F);
                break;
        }
    }

    private static void ApplyS3MExtended(
        byte param, int row, int channel,
        Span<int> loopStart, Span<int> loopCount,
        ref int patternDelay, ref int frameDelay, ref int loopJumpRow)
    {
        switch (param >> 4)
        {
            case 0x6:
                frameDelay += param & 0x0F;
                break;
            case 0xB:
                ApplyPatternLoop(param & 0x0F, row, channel, loopStart, loopCount, ref loopJumpRow);
                break;
            case 0xE:
                patternDelay = Math.Max(patternDelay, param & 0x0F);
                break;
        }
    }

    /// <summary>OpenMPT's PatternLoop(): first pass sets the count and jumps.</summary>
    private static void ApplyPatternLoop(
        int repeat, int row, int channel,
        Span<int> loopStart, Span<int> loopCount, ref int loopJumpRow)
    {
        if (repeat == 0)
        {
            loopStart[channel] = row;
            return;
        }

        if (loopCount[channel] != 0)
        {
            loopCount[channel]--;
            if (loopCount[channel] == 0)
                return; // loop finished on this row
        }
        else
        {
            loopCount[channel] = repeat;
        }

        if (loopStart[channel] >= 0)
            loopJumpRow = loopStart[channel];
    }
}
