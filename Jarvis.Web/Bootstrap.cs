using System.Text.Json;
using Jarvis.Core;
using Jarvis.Core.Import;

namespace Jarvis.Web;

internal static class Bootstrap
{
    public static string? Option(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        if (i < 0) return null;
        return i + 1 < args.Length && !args[i + 1].StartsWith("--")
            ? args[i + 1] : throw new ArgumentException($"Provide a value for {name}.");
    }

    private static string DataDirectory(string[] args)
    {
        var custom = Option(args, "--data") ?? Environment.GetEnvironmentVariable("JARVIS_DATA");
        if (!string.IsNullOrWhiteSpace(custom)) return Path.GetFullPath(custom);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Jarvis.slnx")))
                return Path.Combine(dir.FullName, "data");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jarvis");
    }

    public static VocabularyService Open(string[] args)
    {
        var path = DataDirectory(args);
        var vocabulary = new VocabularyService(new JsonVocabularyStore(path), TimeProvider.System);
        if (!File.Exists(Path.Combine(path, "vocabulary.json")))
            vocabulary.Import([Dog], onlyWhenEmpty: true);
        return vocabulary;
    }

    private sealed record Supplement(string? Word, string? Native, string? Foreign, string? Translation,
        Dictionary<string, string>? Sentences);

    public static int Import(string[] args)
    {
        var source = Option(args, "--import")!;
        var definitions = Option(args, "--definitions");
        var extras = definitions == null ? [] :
            JsonSerializer.Deserialize<Dictionary<string, Supplement>>(
                File.ReadAllText(definitions), JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("Expected a dictionary of definitions.");
        var report = ObsidianImporter.Read(source);
        foreach (var warning in report.Warnings) Console.WriteLine($"Source warning: {warning}");
        var entries = new List<WordEntry>();
        foreach (var original in report.Entries)
        {
            var entry = original;
            if (extras.TryGetValue(original.Word, out var extra))
            {
                entry = original with
                {
                    Word = extra.Word ?? original.Word,
                    Translation = extra.Native ?? original.Translation,
                    Description = new TextPair(
                        original.Description.Foreign.Length > 0 ? original.Description.Foreign : extra.Foreign ?? "",
                        original.Description.Translation.Length > 0 ? original.Description.Translation : extra.Translation ?? ""),
                    Sentences = original.Sentences.Select(pair =>
                        extra.Sentences?.TryGetValue(pair.Foreign, out var translation) == true
                            ? pair with { Translation = translation } : pair).ToArray()
                };
            }
            if (entry.Translation.Length > 0) entries.Add(entry);
            else Console.WriteLine($"Skipped '{entry.Word}' without a Russian translation.");
        }
        Console.WriteLine($"Read {report.FileCount} notes, found {report.Entries.Count} entries, " +
            $"{entries.Sum(w => w.Phrases.Length)} phrases and {entries.Sum(w => w.Sentences.Length)} sentences.");
        if (args.Contains("--dry-run")) return 0;
        var added = Open(args).Import(entries);
        Console.WriteLine($"Added {added} cards, kept {entries.Count - added} existing cards in {DataDirectory(args)}.");
        return 0;
    }

    private static readonly WordEntry Dog = new()
    {
        Word = "dog", Translation = "собака", Pronunciation = "/dɒɡ/",
        Aliases = ["пёс"],
        Description = new("A domesticated carnivorous mammal descended from wolves.",
            "Домашнее хищное млекопитающее, произошедшее от волков."),
        Phrases = [new("walk the dog", "выгуливать собаку"), new("guide dog", "собака-поводырь"),
            new("rescue dog", "собака-спасатель")],
        Sentences = [new("Our dog loves to swim in the lake.", "Наша собака обожает плавать в озере."),
            new("I walk the dog before breakfast.", "Я выгуливаю собаку перед завтраком.")]
    };
}
