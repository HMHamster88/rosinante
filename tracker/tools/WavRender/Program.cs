using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosinante.Tracker;
using Rosinante.Tracker.Loaders;
using Rosinante.Tracker.Modules;
using Rosinante.Tracker.Testing;

namespace Rosinante.Tools.WavRender;

/// <summary>
/// Dev-only renderer: decodes modules with the managed OpenMPT port and writes
/// 16-bit stereo WAVs so the output can be compared against openmpt123 (or any
/// other player) by ear. No native code is involved.
/// </summary>
internal static class Program
{
    private const int ChunkFrames = 4096;

    private static int Main(string[] args)
    {
        string? outputDir = null;
        string? musicDir = null;
        int sampleRate = 44100;
        double tailSeconds = 0.1;
        var files = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out" when i + 1 < args.Length:
                    outputDir = args[++i];
                    break;
                case "--music" when i + 1 < args.Length:
                    musicDir = args[++i];
                    break;
                case "--rate" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], out sampleRate))
                        return Fail("--rate expects an integer");
                    break;
                case "--tail" when i + 1 < args.Length:
                    if (!double.TryParse(args[++i], out tailSeconds))
                        return Fail("--tail expects seconds");
                    break;
                case "-h":
                case "--help":
                    PrintUsage();
                    return 0;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                        return Fail($"unknown option '{args[i]}'");
                    files.Add(args[i]);
                    break;
            }
        }

        sampleRate = Math.Clamp(sampleRate, 8000, 192000);
        tailSeconds = Math.Clamp(tailSeconds, 0.0, 10.0);

        string root = FindRepoRoot();
        if (files.Count == 0)
        {
            musicDir ??= Path.Combine(root, "assets", "music");
            if (!Directory.Exists(musicDir))
                return Fail($"music directory not found: {musicDir}");

            files.AddRange(Directory.EnumerateFiles(musicDir)
                .Where(IsModule)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
        }

        if (files.Count == 0)
            return Fail("no module files to render");

        outputDir ??= Path.Combine(root, "build", "renders", "ours");
        outputDir = Path.GetFullPath(outputDir);
        Directory.CreateDirectory(outputDir);

        Console.WriteLine($"Rosinante.Tracker WAV render");
        Console.WriteLine($"  rate   {sampleRate} Hz, 16-bit stereo");
        Console.WriteLine($"  tail   {tailSeconds:0.###} s");
        Console.WriteLine($"  out    {outputDir}");
        Console.WriteLine($"  files  {files.Count}");
        Console.WriteLine();

        var buffer = new float[ChunkFrames * 2];
        int rendered = 0;
        foreach (string file in files)
        {
            if (!File.Exists(file))
            {
                Console.Error.WriteLine($"  skip (missing): {file}");
                continue;
            }

            try
            {
                Render(file, outputDir, sampleRate, tailSeconds, buffer);
                rendered++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"  FAILED {Path.GetFileName(file)}: {ex.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"rendered {rendered}/{files.Count} track(s) into {outputDir}");
        return rendered == files.Count ? 0 : 1;
    }

    private static void Render(string file, string outputDir, int sampleRate,
        double tailSeconds, float[] buffer)
    {
        byte[] data = File.ReadAllBytes(file);
        TrackerModule module = TrackerLoader.Load(data);
        using var engine = new LibOpenMPTEngine(module, data, sampleRate);
        engine.SetRepeat(false);

        long target = (long)Math.Round((engine.DurationSeconds + tailSeconds) * sampleRate);
        if (target < 0)
            target = 0;
        if (target > int.MaxValue / 2)
            throw new InvalidOperationException($"song is too long ({engine.DurationSeconds:F1} s)");

        var pcm = new short[(int)target * 2];
        int written = 0;
        while (written < target)
        {
            int want = (int)Math.Min(ChunkFrames, target - written);
            int read = engine.Read(buffer.AsSpan(0, want * 2));
            if (read == 0)
                break;

            int sampleBase = written * 2;
            for (int i = 0; i < read * 2; i++)
            {
                float value = buffer[i];
                int quantized = (int)Math.Round(value * 32768f);
                pcm[sampleBase + i] = (short)Math.Clamp(quantized, short.MinValue, short.MaxValue);
            }
            written += read;
        }

        int peak = 0;
        double sumSquares = 0;
        for (int i = 0; i < written * 2; i++)
        {
            int magnitude = Math.Abs((int)pcm[i]);
            if (magnitude > peak) peak = magnitude;
            sumSquares += (double)pcm[i] * pcm[i];
        }
        double rms = written > 0 ? Math.Sqrt(sumSquares / (written * 2)) : 0;
        double peakDb = peak > 0 ? 20 * Math.Log10(peak / 32768.0) : double.NegativeInfinity;
        double rmsDb = rms > 0 ? 20 * Math.Log10(rms / 32768.0) : double.NegativeInfinity;

        string name = Path.GetFileName(file);
        string outPath = Path.Combine(outputDir, name + ".wav");
        WavFile.Write(outPath, sampleRate, 2, pcm.AsSpan(0, written * 2));

        Console.WriteLine($"  {name}");
        Console.WriteLine($"    {module.Info.Format,-4} {module.ChannelCount,2}ch  " +
                          $"{written / (double)sampleRate:0.000}s  {written} frames");
        Console.WriteLine($"    peak {peakDb,6:0.0} dBFS   rms {rmsDb,6:0.0} dBFS   -> {outPath}");
    }

    private static bool IsModule(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(".mod", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".s3m", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".xm", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".it", StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepoRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            string? directory = start;
            while (directory is not null)
            {
                if (Directory.Exists(Path.Combine(directory, "assets", "music"))
                    && File.Exists(Path.Combine(directory, "Rosinante.csproj")))
                {
                    return directory;
                }
                directory = Path.GetDirectoryName(directory);
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            usage:
              WavRender [--out DIR] [--music DIR] [--rate HZ] [--tail SECONDS] [module ...]

            With no module arguments, every .mod/.s3m/.xm/.it under assets/music is rendered.
            Defaults: --out build/renders/ours, --rate 44100, --tail 0.1
            """);
    }
}
