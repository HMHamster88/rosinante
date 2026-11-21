using System;
using System.IO;

namespace Rosinante.Tracker.Tests;

internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Music => Path.Combine(Root, "assets", "music");
    public static string TestMusic => Path.Combine(Root, "tests", "music");
    public static string Reference => Path.Combine(Root, "tests", "reference");
    public static string Corpus => Path.Combine(Root, "tests", "corpus");

    private static string FindRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "Rosinante.csproj"))
                && Directory.Exists(Path.Combine(directory, "assets", "music")))
                return directory;
            directory = Path.GetDirectoryName(directory);
        }

        throw new InvalidOperationException("could not locate the repository root from " + AppContext.BaseDirectory);
    }
}
