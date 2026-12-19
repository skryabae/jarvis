using System.Text.RegularExpressions;

namespace Jarvis.Core.Import;

public sealed record ImportResult(int FileCount, IReadOnlyList<WordEntry> Entries, IReadOnlyList<string> Warnings);

/// <summary>Reads English/Russian vocabulary lists and phrasal-verb tables without changing the vault.</summary>
public static class ObsidianImporter
{
    private enum Section { None, Meaning, NativeMeaning, Translations, Phrases, Sentences }

    private static readonly Regex Header = Pattern(@"^[-+*]\s+\*\*(?<word>[^*]+)\*\*(?<tail>.*)$");
    private static readonly Regex PlainHeader = Pattern(@"^-\s+(?<word>[A-Za-z'’ -]+?)\s+(?<tail>/[^/]+/.*)$");
    private static readonly Regex Gloss = Pattern(@"^(?:\*\*(?<word>[A-Za-z][^*]+)\*\*|(?<word>[a-z][a-z'’-]*(?: [a-z'’-]+){0,4}))\s+[-–—]\s+(?<meaning>.+)$");
    private static readonly Regex Relation = Pattern(@"^(?:↔|=)\s+\*\*(?<second>[^*]+)\*\*\s+[-–—]\s+(?<translation>.+)$");
    private static readonly Regex Bullet = Pattern(@"^(?:[-+*]|\d+[.)])\s+");
    private static readonly Regex Dash = Pattern(@"\s+[-–—]\s+");
    private static readonly Regex Russian = Pattern(@"[а-яА-ЯёЁ]");

    private static Regex Pattern(string regex) => new(regex, RegexOptions.NonBacktracking);

    public static ImportResult Read(string directory)
    {
        var words = new Dictionary<string, Card>();
        var warnings = new List<string>();
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*.md", SearchOption.AllDirectories)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            var source = Path.GetRelativePath(directory, file).Replace('\\', '/');
            new Note(source, words, warnings).Parse(File.ReadAllLines(file));
            count++;
        }

        var entries = new List<WordEntry>();
        foreach (var card in words.Values)
        {
            if (card.HasContent)
                entries.Add(card.Build());
            else
                warnings.Add($"{card.Sources[0]}: skipped empty entry '{card.Word}'.");
        }
        return new ImportResult(count, entries, warnings);
    }

    private sealed class Note(string source, Dictionary<string, Card> cards, List<string> warnings)
    {
        private Card? current;
        private Card? parent;
        private Section section;

        private Card GetCard(string word)
        {
            var key = Terms.Key(word);
            if (!cards.TryGetValue(key, out var card))
                cards[key] = card = new Card(Terms.Clean(word));
            if (!card.Sources.Contains(source)) card.Sources.Add(source);
            return card;
        }

        public void Parse(string[] lines)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                var raw = lines[i].TrimEnd();
                var line = raw.TrimStart();
                if (line.Length == 0) continue;
                if (line.StartsWith('|'))
                {
                    current = null;
                    TableRow(line);
                    continue;
                }
                if (TryStartCard(raw, line) || current is null) continue;

                var plain = Clean(line);
                var parts = plain.Split(':', 2, StringSplitOptions.TrimEntries);
                var next = SectionFor(parts[0]);
                if (next != Section.None)
                {
                    section = next;
                    var text = parts.Length == 2 ? parts[1] : "";
                    if (text.Length == 0 || (text.StartsWith('(') && section == Section.Translations)) continue;
                    plain = text;
                }
                else if (line == raw && !Bullet.IsMatch(line))
                {
                    // Excerpts, separators and comments between cards are not example translations.
                    current = null;
                    continue;
                }
                var item = Clean(Bullet.Replace(plain, ""));
                switch (section)
                {
                    case Section.Meaning: current.Meanings.Add(plain); break;
                    case Section.NativeMeaning: current.NativeMeanings.Add(plain); break;
                    case Section.Translations: current.Translate(item); break;
                    case Section.Phrases:
                    case Section.Sentences:
                        var pair = Example(item, lines, ref i);
                        // An indented expression can share examples with the parent word.
                        var owner = parent != null && !pair.Foreign.Contains(current.Word, StringComparison.OrdinalIgnoreCase)
                            && pair.Foreign.Contains(parent.Word, StringComparison.OrdinalIgnoreCase) ? parent : current;
                        (section == Section.Phrases ? owner.Phrases : owner.Sentences).Add(pair);
                        break;
                }
            }
        }

        private void TableRow(string line)
        {
            var cells = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length < 2 || !cells[0].StartsWith("**") || !Russian.IsMatch(cells[1])) return;
            var row = GetCard(Clean(cells[0]));
            row.Translate(Clean(cells[1]));
            if (cells.Length > 2 && cells[2].Length > 0) row.Sentences.Add(Pair(Clean(cells[2])));
        }

        private bool TryStartCard(string raw, string line)
        {
            // Only top-level bullets start cards. Many phrases inside a card also use bold.
            var heading = Header.Match(raw);
            if (!heading.Success) heading = PlainHeader.Match(raw);
            if (heading.Success)
            {
                section = Section.None;
                parent = null;
                current = GetCard(heading.Groups["word"].Value);
                var tail = heading.Groups["tail"].Value.Trim();
                var relation = Relation.Match(tail);
                if (relation.Success)
                {
                    var meanings = relation.Groups["translation"].Value.Split('↔', StringSplitOptions.TrimEntries);
                    current.Translate(meanings[0]);
                    GetCard(relation.Groups["second"].Value).Translate(meanings[^1]);
                    current = null;
                }
                else if (tail.StartsWith('/'))
                    current.Pronunciation ??= tail;
                else if (tail.Length > 0)
                    current.Translate(Clean(tail.TrimStart('-', '–', '—')));
                return true;
            }

            var gloss = Gloss.Match(line);
            if (gloss.Success && (line == raw || section == Section.Translations))
            {
                parent = line == raw ? null : current;
                current = GetCard(gloss.Groups["word"].Value);
                section = Section.None;
                var meaning = Clean(gloss.Groups["meaning"].Value);
                if (meaning.StartsWith("разговорное ", StringComparison.OrdinalIgnoreCase))
                    current.Meanings.Add(meaning["разговорное ".Length..]);
                else if (Russian.IsMatch(meaning))
                    current.Translate(meaning);
                else
                    current.Meanings.Add(meaning);
                return true;
            }
            return false;
        }

        private TextPair Example(string item, string[] lines, ref int i)
        {
            var pair = Pair(item);
            if (pair.Translation.Length > 0) return pair;

            // Two dialogue turns followed by a single translated reply.
            if (i + 2 < lines.Length && lines[i + 2].TrimStart().StartsWith('→')
                && Bullet.IsMatch(lines[i + 1].TrimStart()))
                pair = pair with { Foreign = item + "\n" + Clean(Bullet.Replace(lines[++i].Trim(), "")) };
            if (i + 1 < lines.Length)
            {
                var following = lines[i + 1].Trim();
                var translation = Clean(following.TrimStart('→'));
                if (!Bullet.IsMatch(following) && !Gloss.IsMatch(following) && Russian.IsMatch(translation)
                    && SectionFor(translation.Split(':', 2)[0]) == Section.None)
                {
                    i++;
                    return pair with { Translation = translation };
                }
            }
            warnings.Add($"{source}:{i + 1}: missing translation for '{item}'.");
            return pair;
        }
    }

    private static Section SectionFor(string label) => label.ToLowerInvariant() switch
    {
        "meaning" or "definition" => Section.Meaning,
        "описание" or "значение" => Section.NativeMeaning,
        "варианты перевода" or "устойчивое выражение" or "перевод" => Section.Translations,
        "словосочетания" or "примеры словосочетаний" or "phrases" => Section.Phrases,
        "примеры предложений" or "другие примеры" or "пример" or "примеры" or "sentences" => Section.Sentences,
        _ => Section.None
    };

    private static string Clean(string value) => value.Replace("**", "").Trim().Trim('_', '*').Trim();

    // English and Russian sentences can each contain their own em dash.
    private static TextPair Pair(string item)
    {
        var russian = Russian.Match(item);
        if (!russian.Success) return new TextPair(item, "");
        var split = Dash.Matches(item).LastOrDefault(m => m.Index < russian.Index);
        return split is null
            ? new TextPair(item, "")
            : new TextPair(item[..split.Index], item[(split.Index + split.Length)..]);
    }

    private sealed class Card(string word)
    {
        private readonly List<string> translations = [];
        public string Word { get; } = word;
        public string? Pronunciation { get; set; }
        public List<string> Meanings { get; } = [];
        public List<string> NativeMeanings { get; } = [];
        public List<TextPair> Phrases { get; } = [];
        public List<TextPair> Sentences { get; } = [];
        public List<string> Sources { get; } = [];
        public bool HasContent => translations.Count + Meanings.Count + NativeMeanings.Count + Phrases.Count + Sentences.Count > 0;

        public void Translate(string text)
        {
            // Keep notes like "(в отеле, аэропорту)" attached to the preceding variant.
            int start = 0, depth = 0;
            for (var i = 0; i <= text.Length; i++)
            {
                if (i < text.Length)
                {
                    if (text[i] == '(') depth++;
                    if (text[i] == ')') depth = Math.Max(0, depth - 1);
                    if (depth > 0 || text[i] is not (',' or ';' or '/')) continue;
                    if (text[i] == '/' && i > 0 && !char.IsWhiteSpace(text[i - 1])) continue;
                }
                var variant = text[start..i].Trim();
                if (variant.Length > 0 && !translations.Contains(variant, StringComparer.OrdinalIgnoreCase))
                    translations.Add(variant);
                start = i + 1;
            }
        }

        public WordEntry Build() => new()
        {
            Word = Word,
            Translation = translations.FirstOrDefault() ?? "",
            Aliases = translations.Skip(1).ToArray(),
            Pronunciation = Pronunciation ?? "",
            Description = new TextPair(string.Join('\n', Meanings.Distinct()), string.Join('\n', NativeMeanings.Distinct())),
            Phrases = Phrases.Distinct().ToArray(),
            Sentences = Sentences.Distinct().ToArray(),
            Sources = Sources.ToArray()
        };
    }
}
