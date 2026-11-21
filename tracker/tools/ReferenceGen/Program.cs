using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Rosinante.Tracker.Testing;
using Rosinante.Tracker.Testing.Reference;
using Rosinante.Tracker.Testing.Synthetic;

namespace Rosinante.Tools.ReferenceGen;

/// <summary>
/// Dev-only driver for the two committed data sets:
///
///   fixtures   writes the synthetic MOD fixtures + manifests
///   references renders the shipped library with openmpt123 and stores
///              duration, loudness envelope and short PCM excerpts
///
/// Nothing here ships or runs in CI. openmpt123 is only a source of ground
/// truth while generating a pack; the runtime and the test suite stay pure
/// managed code.
/// </summary>
internal static class Program
{
    private const int ReferenceSampleRate = 44100;
    private const int ReferenceChannels = 2;
    private const double ExcerptSeconds = 1.0;

    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 2;
        }

        try
        {
            switch (args[0])
            {
                case "fixtures":
                    return GenerateFixtures(ParseOptions(args.Skip(1)));
                case "references":
                    return GenerateReferences(ParseOptions(args.Skip(1)));
                default:
                    PrintUsage();
                    return 2;
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("error: " + exception.Message);
            return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            usage:
              ReferenceGen fixtures --out <dir>
              ReferenceGen references --openmpt <openmpt123.exe> --out <dir> --music <dir> [--music <dir> ...]
              ReferenceGen references --openmpt <openmpt123.exe> --out <dir> --file <module> [--file <module> ...]
            """);
    }

    private static Dictionary<string, List<string>> ParseOptions(IEnumerable<string> args)
    {
        var options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string? current = null;

        foreach (string arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                current = arg[2..];
                if (!options.ContainsKey(current))
                    options[current] = new List<string>();
            }
            else if (current is not null)
            {
                options[current].Add(arg);
            }
            else
            {
                throw new ArgumentException($"unexpected argument '{arg}'");
            }
        }

        return options;
    }

    private static string RequireSingle(Dictionary<string, List<string>> options, string key)
    {
        if (!options.TryGetValue(key, out List<string>? values) || values.Count != 1)
            throw new ArgumentException($"--{key} requires exactly one value");
        return values[0];
    }

    private static List<string> RequireMany(Dictionary<string, List<string>> options, string key)
    {
        if (!options.TryGetValue(key, out List<string>? values) || values.Count == 0)
            throw new ArgumentException($"--{key} requires at least one value");
        return values;
    }

    private static int GenerateFixtures(Dictionary<string, List<string>> options)
    {
        string outDir = Path.GetFullPath(RequireSingle(options, "out"));
        Directory.CreateDirectory(outDir);

        foreach (ModFixture fixture in ModFixtureCatalog.All)
        {
            byte[] bytes = SyntheticModWriter.Build(fixture.Spec);
            File.WriteAllBytes(Path.Combine(outDir, fixture.FileName), bytes);
            ModFixtureManifest.Write(Path.Combine(outDir, fixture.Name + ".json"), ModFixtureManifest.From(fixture));
            Console.WriteLine($"fixture {fixture.Name}  {bytes.Length} bytes  {fixture.TotalMilliseconds:F1} ms");
        }

        byte[] instrumentFixture = SyntheticItWriter.BuildInstrumentFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-instrument.it"), instrumentFixture);
        Console.WriteLine($"fixture it-instrument  {instrumentFixture.Length} bytes");

        byte[] duplicateFixture = SyntheticItWriter.BuildDuplicateFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-duplicate.it"), duplicateFixture);
        Console.WriteLine($"fixture it-duplicate  {duplicateFixture.Length} bytes");

        byte[] envelopeFixture = SyntheticItWriter.BuildEnvelopeFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-envelopes.it"), envelopeFixture);
        Console.WriteLine($"fixture it-envelopes  {envelopeFixture.Length} bytes");

        byte[] panFixture = SyntheticItWriter.BuildPanEnvelopeFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-pan.it"), panFixture);
        Console.WriteLine($"fixture it-pan  {panFixture.Length} bytes");

        byte[] pitchFixture = SyntheticItWriter.BuildPitchEnvelopeFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-pitch.it"), pitchFixture);
        Console.WriteLine($"fixture it-pitch  {pitchFixture.Length} bytes");

        byte[] autoVibratoFixture = SyntheticItWriter.BuildAutoVibratoFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-autovibrato.it"), autoVibratoFixture);
        Console.WriteLine($"fixture it-autovibrato  {autoVibratoFixture.Length} bytes");

        byte[] carryFixture = SyntheticItWriter.BuildCarryFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-carry.it"), carryFixture);
        Console.WriteLine($"fixture it-carry  {carryFixture.Length} bytes");

        byte[] delayFixture = SyntheticItWriter.BuildFrameDelayFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-delay.it"), delayFixture);
        Console.WriteLine($"fixture it-delay  {delayFixture.Length} bytes");

        byte[] filterFixture = SyntheticItWriter.BuildFilterFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-filter.it"), filterFixture);
        Console.WriteLine($"fixture it-filter  {filterFixture.Length} bytes");

        byte[] filterMacroFixture = SyntheticItWriter.BuildFilterMacroFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-filter-zxx.it"), filterMacroFixture);
        Console.WriteLine($"fixture it-filter-zxx  {filterMacroFixture.Length} bytes");

        byte[] filterEnvelopeFixture = SyntheticItWriter.BuildFilterEnvelopeFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-filter-env.it"), filterEnvelopeFixture);
        Console.WriteLine($"fixture it-filter-env  {filterEnvelopeFixture.Length} bytes");

        byte[] s7xFixture = SyntheticItWriter.BuildS7xFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-s7x.it"), s7xFixture);
        Console.WriteLine($"fixture it-s7x  {s7xFixture.Length} bytes");

        byte[] swingFixture = SyntheticItWriter.BuildSwingFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-swing.it"), swingFixture);
        Console.WriteLine($"fixture it-swing  {swingFixture.Length} bytes");

        byte[] pingPongFixture = SyntheticItWriter.BuildPingPongFixture();
        File.WriteAllBytes(Path.Combine(outDir, "it-pingpong.it"), pingPongFixture);
        Console.WriteLine($"fixture it-pingpong  {pingPongFixture.Length} bytes");

        return 0;
    }

    private static int GenerateReferences(Dictionary<string, List<string>> options)
    {
        string openmpt = Path.GetFullPath(RequireSingle(options, "openmpt"));
        string outDir = Path.GetFullPath(RequireSingle(options, "out"));
        List<string> musicDirs = options.TryGetValue("music", out List<string>? dirs)
            ? dirs.Select(Path.GetFullPath).ToList()
            : new List<string>();

        if (!File.Exists(openmpt))
            throw new FileNotFoundException("openmpt123 executable not found", openmpt);

        Directory.CreateDirectory(outDir);

        string[] extensions = { ".mod", ".s3m", ".xm", ".it" };
        var modules = new List<string>();
        if (options.TryGetValue("file", out List<string>? explicitFiles))
            modules.AddRange(explicitFiles.Select(Path.GetFullPath));
        else
        {
            modules.AddRange(musicDirs
                .SelectMany(dir => Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase));
        }

        Console.WriteLine($"rendering {modules.Count} modules with {openmpt}");

        foreach (string module in modules)
        {
            string name = Path.GetFileName(module);
            Console.WriteLine($"  {name}");
            ReferenceTrack reference = BuildReference(openmpt, module, outDir);
            ReferenceJson.Write(Path.Combine(outDir, name + ".json"), reference);
            Console.WriteLine($"    {reference.DurationSeconds:F3}s  {reference.Format}  " +
                              $"{reference.Envelope.Rms.Length} envelopes");
        }

        return 0;
    }

    private static ReferenceTrack BuildReference(string openmpt, string module, string outDir)
    {
        string name = Path.GetFileName(module);
        string work = Path.Combine(Path.GetTempPath(), "rosinante-ref-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);

        try
        {
            string copy = Path.Combine(work, name);
            File.Copy(module, copy, overwrite: true);

            string rendered = copy + ".wav";
            (int renderCode, string renderOut, string renderErr) = Run(openmpt, new[]
            {
                "--render", "--output-type", "wav",
                "--samplerate", ReferenceSampleRate.ToString(CultureInfo.InvariantCulture),
                "--channels", ReferenceChannels.ToString(CultureInfo.InvariantCulture),
                "--no-float", "--dither", "0", "--filter", "8",
                "--banner", "0", "--no-progress", "--no-meters",
                copy,
            }, work);

            if (renderCode != 0 || !File.Exists(rendered))
            {
                throw new InvalidOperationException(
                    $"openmpt123 failed for {name} (exit {renderCode}): {renderOut}{renderErr}");
            }

            WavData wav = WavFile.Read(rendered);
            (int infoCode, string info, string infoErr) = Run(openmpt, new[]
            {
                "--info", "--banner", "0", "--no-progress", "--no-meters", module,
            }, work);

            if (infoCode != 0)
                throw new InvalidOperationException($"openmpt123 --info failed for {name}: {infoErr}");

            Dictionary<string, string> fields = ParseInfo(info);
            double reported = ParseDuration(fields.GetValueOrDefault("Duration") ?? "");
            double measured = wav.DurationSeconds;
            if (reported > 0 && Math.Abs(reported - measured) > 0.5)
            {
                Console.Error.WriteLine(
                    $"    warning: info duration {reported:F3}s vs rendered {measured:F3}s");
            }

            string type = fields.GetValueOrDefault("Type") ?? "";
            int paren = type.IndexOf('(');
            string format = (paren > 0 ? type[..paren] : type).Trim().ToUpperInvariant();

            var reference = new ReferenceTrack
            {
                File = name,
                Format = format,
                Tracker = fields.GetValueOrDefault("Tracker") ?? "",
                Channels = ParseInt(fields.GetValueOrDefault("Channels")),
                Orders = ParseInt(fields.GetValueOrDefault("Orders")),
                Patterns = ParseInt(fields.GetValueOrDefault("Patterns")),
                Instruments = ParseInt(fields.GetValueOrDefault("Instruments")),
                Samples = ParseInt(fields.GetValueOrDefault("Samples")),
                Subsongs = ParseInt(fields.GetValueOrDefault("Subsongs")),
                SampleRate = wav.SampleRate,
                DurationSamples = wav.Frames,
                DurationSeconds = measured,
                Envelope = EnvelopeBuilder.Build(wav.Samples, wav.Channels, wav.SampleRate),
            };

            foreach ((string label, double start) in ExcerptPositions(measured))
            {
                int firstFrame = (int)Math.Round(start * wav.SampleRate);
                int frames = (int)Math.Round(Math.Min(ExcerptSeconds, measured - start) * wav.SampleRate);
                if (frames <= 0) continue;

                int sampleCount = frames * wav.Channels;
                int offset = firstFrame * wav.Channels;
                var slice = new short[sampleCount];
                Array.Copy(wav.Samples, offset, slice, 0, sampleCount);

                // Silent fixtures (timing-only modules) would otherwise add megabytes
                // of zero PCM; their reference stays envelope-only.
                int peak = 0;
                foreach (short sample in slice)
                    peak = Math.Max(peak, Math.Abs((int)sample));
                if (peak == 0)
                    continue;

                string excerptFile = $"{name}.{label}.wav";
                WavFile.Write(Path.Combine(outDir, excerptFile), wav.SampleRate, wav.Channels, slice);
                reference.Excerpts.Add(new ReferenceExcerpt
                {
                    File = excerptFile,
                    StartSeconds = start,
                    Seconds = frames / (double)wav.SampleRate,
                    SampleRate = wav.SampleRate,
                    Channels = wav.Channels,
                });
            }

            return reference;
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch { /* best effort */ }
        }
    }

    private static IEnumerable<(string Label, double Start)> ExcerptPositions(double duration)
    {
        double head = 0;
        double mid = Math.Max(0, duration * 0.45);
        double tail = Math.Max(0, duration - ExcerptSeconds - 0.5);
        yield return ("head", head);
        yield return ("mid", mid);
        yield return ("tail", tail);
    }

    private static Dictionary<string, string> ParseInfo(string text)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in text.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;

            string key = line[..colon].Trim().TrimEnd('.');
            string value = line[(colon + 1)..].Trim();
            if (key.Length > 0)
                fields[key] = value;
        }
        return fields;
    }

    private static int ParseInt(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

    private static double ParseDuration(string value)
    {
        Match match = Regex.Match(value, @"^(?:(\d+):)?(\d+):(\d+)\.(\d+)$");
        if (!match.Success) return 0;

        double hours = match.Groups[1].Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        double minutes = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        double seconds = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        double fraction = double.Parse("0." + match.Groups[4].Value, CultureInfo.InvariantCulture);
        return hours * 3600 + minutes * 60 + seconds + fraction;
    }

    private static (int Code, string StdOut, string StdErr) Run(
        string executable, IEnumerable<string> arguments, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"could not start {executable}");

        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result, stderr.Result);
    }
}
