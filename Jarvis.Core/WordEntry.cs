using System.Globalization;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

public sealed record TextPair(string Foreign, string Translation);

public sealed record WordEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public int Revision { get; init; }
    public string Language { get; init; } = "en";
    public string NativeLanguage { get; init; } = "ru";
    public string Word { get; init; } = "";
    public string Translation { get; init; } = "";
    public string[] Aliases { get; init; } = [];
    public string Pronunciation { get; init; } = "";
    public TextPair Description { get; init; } = new("", "");
    public TextPair[] Phrases { get; init; } = [];
    public TextPair[] Sentences { get; init; } = [];
    public string[] Sources { get; init; } = [];
    public ReviewState Review { get; init; } = new();
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class VocabularyException(string message) : Exception(message);
public sealed class RevisionException() : Exception("This card changed in another window. Reopen it to see the latest version.");

public static class Languages
{
    public const string Native = "ru";
    public static readonly IReadOnlyDictionary<string, string> Supported =
        CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(c => c.Name.Length is 2 or 3 && c.Name != Native)
            .OrderBy(c => c.EnglishName)
            .ToDictionary(c => c.Name.ToLowerInvariant(), c => c.EnglishName);

    public static string Code(string value)
    {
        var code = value.Trim().ToLowerInvariant();
        return code == "e" ? "en" : code;
    }
}

public static partial class Terms
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
    [GeneratedRegex(@"\s*\([^()]*\)")]
    private static partial Regex Parenthetical();

    public static string Clean(string? text) => Whitespace().Replace(text?.Trim() ?? "", " ").Normalize();
    public static string Key(string? text) => Clean(text).ToLowerInvariant()
        .Replace('ё', 'е').Replace('’', '\'').Replace('‑', '-');

    public static bool Matches(WordEntry entry, string key)
    {
        if (Key(entry.Word) == key) return true;
        foreach (var value in entry.Aliases.Prepend(entry.Translation))
        {
            if (Key(value) == key) return true;
            foreach (var part in value.Split([',', ';', '/']))
                if (Key(part) == key || Key(Parenthetical().Replace(part, "")) == key) return true;
        }
        return false;
    }

    public static WordEntry Draft(string language, string term) =>
        term.Any(ch => ch is >= '\u0400' and <= '\u04ff')
            ? new() { Language = language, Translation = term }
            : new() { Language = language, Word = term };
}
