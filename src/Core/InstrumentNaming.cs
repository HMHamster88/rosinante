namespace Rosinante.Core;

/// <summary>
/// Tracker sample names are often blank or carry credits/licence text. Blank
/// names are usually real instruments; credit-looking ones are text samples and
/// should not become weapons.
/// </summary>
public static class InstrumentNaming
{
    private static readonly string[] CreditMarkers =
    {
        "composed", "records", "musicdisk", "http", "www.", "copyright",
        "(c)", "present", "greets", "greetings", "sample by", "distributed",
    };

    private static readonly string[] MusicalTokens =
    {
        "bass", "kick", "drum", "snare", "hat", "hh", "perc", "lead", "pad",
        "arp", "piano", "organ", "guitar", "string", "brass", "flute", "synth",
        "tom", "clap", "shaker", "crash", "ride", "cowbell", "vox", "voice",
        "bell", "pluck", "saw", "square", "noise", "sub",
    };

    public static bool IsCreditName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false; // unlabelled sample, still usable

        string lower = name.Trim().ToLowerInvariant();

        foreach (string marker in CreditMarkers)
            if (lower.Contains(marker, System.StringComparison.Ordinal)) return true;

        if (lower.StartsWith("by ", System.StringComparison.Ordinal) ||
            lower.StartsWith("by_", System.StringComparison.Ordinal)) return true;

        // Names made only of digits/punctuation are text samples.
        bool hasLetter = false;
        foreach (char c in lower)
            if (char.IsLetter(c)) hasLetter = true;
        if (!hasLetter) return true;

        // Multi-word names without a musical word are usually credits or speech
        // ("17491 Greifswald", "mahoney and kaktus"). Names like "bass drum" stay.
        if (lower.Contains(' '))
        {
            foreach (string token in MusicalTokens)
                if (lower.Contains(token, System.StringComparison.Ordinal)) return false;

            return true;
        }

        return false;
    }
}
