namespace Jarvis.Core;

public sealed class VocabularyService(IVocabularyStore store, TimeProvider clock)
{
    public IReadOnlyList<WordEntry> All() => store.Read();

    public WordEntry[] Find(string language, string term)
    {
        string key = Terms.Key(term);
        return key.Length == 0 ? [] : All()
            .Where(w => w.Language == Languages.Code(language) && Terms.Matches(w, key))
            .OrderByDescending(w => Terms.Key(w.Word) == key)
            .ThenBy(w => w.Word, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public WordEntry Save(WordEntry draft) => store.Update(words =>
    {
        var entry = Normalize(draft);
        int index = words.FindIndex(w => w.Id == entry.Id);
        var current = index < 0 ? null : words[index];
        if ((current?.Revision ?? 0) != entry.Revision) throw new RevisionException();
        if (words.Any(w => w.Id != entry.Id && Identity(w) == Identity(entry)))
            throw new VocabularyException("This word already exists. Open it to edit the existing card.");

        var saved = entry with
        {
            Revision = entry.Revision + 1,
            Review = current?.Review ?? new(),
            CreatedAt = current?.CreatedAt ?? clock.GetUtcNow(),
            Sources = current?.Sources ?? []
        };
        if (index < 0) words.Add(saved);
        else words[index] = saved;
        return saved;
    });

    public WordEntry Review(Guid id, int revision, Rating rating) => store.Update(words =>
    {
        int index = Index(words, id, revision);
        var current = words[index];
        return words[index] = current with
        {
            Review = ReviewScheduler.Advance(current.Review, rating, clock.GetUtcNow()),
            Revision = current.Revision + 1
        };
    });

    public void Delete(Guid id, int revision) => store.Update(words =>
    {
        words.RemoveAt(Index(words, id, revision));
        return true;
    });

    public int Import(IEnumerable<WordEntry> entries, bool onlyWhenEmpty = false) => store.Update(words =>
    {
        if (onlyWhenEmpty && words.Count > 0) return 0;
        var keys = words.Select(Identity).ToHashSet();
        var count = 0;
        var now = clock.GetUtcNow();
        foreach (var candidate in entries)
        {
            var entry = Normalize(candidate);
            if (!keys.Add(Identity(entry))) continue;
            words.Add(entry with { Id = Guid.NewGuid(), Revision = 1, CreatedAt = now, Review = new() });
            count++;
        }
        return count;
    });

    private static (string, string) Identity(WordEntry w) => (w.Language, Terms.Key(w.Word));

    private static int Index(List<WordEntry> words, Guid id, int revision)
    {
        var i = words.FindIndex(w => w.Id == id);
        return i < 0 || words[i].Revision != revision ? throw new RevisionException() : i;
    }

    private static WordEntry Normalize(WordEntry entry)
    {
        var language = Languages.Code(entry.Language ?? "");
        if (!Languages.Supported.ContainsKey(language) || entry.NativeLanguage != Languages.Native)
            throw new VocabularyException("Choose a supported learning language. The native language is Russian.");
        if (entry.Id == Guid.Empty || entry.Revision < 0)
            throw new VocabularyException("Invalid card identity.");
        var word = Terms.Clean(entry.Word);
        var translation = Terms.Clean(entry.Translation);
        if (word.Length == 0 || translation.Length == 0)
            throw new VocabularyException("Enter both the word and its Russian translation.");
        if (word.Length > 300 || translation.Length > 500)
            throw new VocabularyException("Shorten the headword or translation and use the description for details.");
        return entry with
        {
            Language = language, Word = word, Translation = translation,
            Pronunciation = Terms.Clean(entry.Pronunciation),
            Aliases = (entry.Aliases ?? []).Select(Terms.Clean).Where(a => a.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Description = Pair(entry.Description),
            Phrases = Pairs(entry.Phrases),
            Sentences = Pairs(entry.Sentences),
            Sources = entry.Sources ?? []
        };
    }

    private static TextPair Pair(TextPair? pair) => new(pair?.Foreign?.Trim() ?? "", pair?.Translation?.Trim() ?? "");

    private static TextPair[] Pairs(TextPair[]? pairs)
    {
        var items = (pairs ?? []).Select(Pair).Where(p => p.Foreign != "" || p.Translation != "").ToArray();
        if (items.Any(p => p.Foreign == "")) throw new VocabularyException("Add the original text for each translation.");
        return items.Distinct().ToArray();
    }
}
