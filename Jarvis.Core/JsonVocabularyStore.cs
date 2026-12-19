using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace Jarvis.Core;

public interface IVocabularyStore
{
    IReadOnlyList<WordEntry> Read();
    T Update<T>(Func<List<WordEntry>, T> change);
}

public sealed class JsonVocabularyStore : IVocabularyStore
{
    private readonly string _file;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(info =>
        {
            // Drafts may use defaults, but persisted records must be complete.
            if (info.Type == typeof(WordEntry) || info.Type == typeof(ReviewState))
                foreach (var property in info.Properties) property.IsRequired = true;
        })
    };

    private sealed record Document(int SchemaVersion, List<WordEntry> Words);

    public JsonVocabularyStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _file = Path.Combine(directory, "vocabulary.json");
    }

    public IReadOnlyList<WordEntry> Read() => Load();

    // Readers always open either the complete old file or the complete new file.
    private List<WordEntry> Load()
    {
        try
        {
            using var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var data = JsonSerializer.Deserialize<Document>(stream, Options);
            if (data is not { SchemaVersion: 1, Words: not null } ||
                !data.Words.All(IsComplete) ||
                data.Words.Select(w => w.Id).Distinct().Count() != data.Words.Count ||
                data.Words.Select(w => (w.Language, Terms.Key(w.Word))).Distinct().Count() != data.Words.Count)
                throw new InvalidDataException("Invalid vocabulary file or unknown schema. Check the file and backup before continuing.");
            return data.Words;
        }
        catch (FileNotFoundException) { return []; }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Unable to read vocabulary.json. The file has been left untouched.", ex);
        }
    }

    private static bool IsComplete(WordEntry? w)
    {
        static bool ValidPair(TextPair? pair) => pair is { Foreign: not null, Translation: not null };
        return w is { Revision: > 0, Review: { IntervalDays: >= 0, Reviews: >= 0, Lapses: >= 0 },
                Word: { Length: > 0 }, Translation: { Length: > 0 }, Pronunciation: not null,
                Language: not null, NativeLanguage: Languages.Native, Aliases: not null,
                Phrases: not null, Sentences: not null, Sources: not null } &&
            w.Id != Guid.Empty && Languages.Supported.ContainsKey(w.Language) &&
            ValidPair(w.Description) && w.Phrases.All(ValidPair) && w.Sentences.All(ValidPair) &&
            !w.Aliases.Contains(null) && !w.Sources.Contains(null);
    }

    // Desktop, standalone web, and an offline import can share this directory.
    private FileStream AcquireWriter()
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return new FileStream(_file + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException) when (attempt < 80) { Thread.Sleep(25); }
        }
    }

    public T Update<T>(Func<List<WordEntry>, T> change)
    {
        using var writer = AcquireWriter();
        var words = Load();
        var result = change(words);
        string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, new Document(1, words), Options);
                output.Flush(flushToDisk: true);
            }
            if (File.Exists(_file)) File.Replace(temp, _file, _file + ".bak");
            else File.Move(temp, _file);
        }
        finally { File.Delete(temp); }
        return result;
    }
}
