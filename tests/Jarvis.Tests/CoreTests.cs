using Jarvis.Core;
using static Jarvis.Tests.Assert;

namespace Jarvis.Tests;

internal static class CoreTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2030, 3, 31, 23, 55, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class PingCommand : ICommandHandler
    {
        public string Help => "ping <name>";
        public CommandResult? TryExecute(string input) =>
            input.StartsWith("ping ", StringComparison.Ordinal) ? new CommandMessage($"Hello {input[5..]}") : null;
    }

    public static void Scheduling()
    {
        var now = new Clock().Now;
        var state = new ReviewState();
        Check(state.DueAt is null && state.Reviews == 0);
        Check(ReviewScheduler.Interval(0, Rating.Hard) == TimeSpan.FromDays(1));
        Check(ReviewScheduler.Interval(0, Rating.Easy) == TimeSpan.FromDays(4));
        var first = ReviewScheduler.Advance(state, Rating.Good, now);
        Check(first.IntervalDays == 2 && first.DueAt == now.AddDays(2));
        Check(first.Reviews == 1 && first.Lapses == 0 && first.LastReviewedAt == now);

        var next = ReviewScheduler.Advance(first, Rating.Good, now.AddDays(3));
        Check(next.IntervalDays == 5 && next.DueAt == now.AddDays(8));
        var missed = ReviewScheduler.Advance(next, Rating.Again, now.AddDays(8));
        Check(missed.IntervalDays == 0 && missed.DueAt == now.AddDays(8).AddMinutes(10));
        Check(missed.Reviews == 3 && missed.Lapses == 1);
        Check(ReviewScheduler.Interval(3650, Rating.Easy) == TimeSpan.FromDays(3650));
        Throws<VocabularyException>(() => ReviewScheduler.Advance(first, (Rating)99, now));
    }

    public static void Commands()
    {
        using var data = new TemporaryData();
        var service = new VocabularyService(new JsonVocabularyStore(data.DirectoryPath), new Clock());
        var dog = service.Save(new WordEntry { Word = "dog", Translation = "собака", Aliases = ["пёс", "пёсик (ласк.)"] });
        service.Save(new WordEntry { Word = "get   up", Translation = "вставать", Aliases = ["подниматься / подняться"] });
        service.Save(new WordEntry { Language = "fr", Word = "chien", Translation = "собака" });
        var commands = new CommandRouter([new NavigationCommands(), new VocabularyCommands(service), new PingCommand()]);

        foreach (var term in new[] { "DOG", "Собака", "пес", "ПЁСИК" })
            Check(commands.Execute($"  E\tR  {term} ") is ReadWord read && read.Entry.Id == dog.Id);
        Check(commands.Execute("en w пёс") is EditWord edit && edit.Entry.Id == dog.Id);
        Check(commands.Execute("fr r собака") is ReadWord { Entry.Word: "chien" });
        Check(commands.Execute("e r get  up") is ReadWord { Entry.Word: "get up" });
        Check(commands.Execute("e r подняться") is ReadWord { Entry.Word: "get up" });
        Check(commands.Execute("e w медведь") is EditWord { Entry: { Word: "", Translation: "медведь" } });
        Check(commands.Execute("fr w un chat") is EditWord { Entry: { Word: "un chat", Translation: "", Language: "fr" } });
        Check(commands.Execute("e r missing") is CommandMessage);
        Check(commands.Execute("e w") is CommandMessage);
        Check(service.All().Count == 3);

        service.Save(new WordEntry { Word = "hound", Translation = "гончая", Aliases = ["собака"] });
        Check(commands.Execute("e r собака") is ChooseWord { Matches.Length: 2, Edit: false });
        Check(commands.Execute("e w собака") is ChooseWord { Matches.Length: 2, Edit: true });
        Check(commands.Execute("library") == new OpenPage("/"));
        Check(commands.Execute("review") == new OpenPage("/#review"));
        Check(commands.Execute("exit") is ExitJarvis);
        Check(commands.Execute("ping world") == new CommandMessage("Hello world"));
        Check(commands.Execute("?") is CommandMessage help && help.Message.Contains("ping <name>"));
    }

    public static void Persistence()
    {
        using var data = new TemporaryData();
        var clock = new Clock();
        VocabularyService Open() => new(new JsonVocabularyStore(data.DirectoryPath), clock);
        var desktop = Open();
        var saved = desktop.Save(new WordEntry
        {
            Word = "  star ", Translation = "звезда", Aliases = ["светило", "Светило", " "],
            Pronunciation = "/stɑːr/", Description = new("A ball of gas.", "Газовый шар."),
            Phrases = [new("bright star", "яркая звезда"), new("", "")],
            Sentences = [new("Is that a star?\nYes.", "Это звезда?\nДа.")]
        });
        Check(saved.Revision == 1 && saved.CreatedAt == clock.Now && saved.Review.DueAt is null);
        var web = Open();
        var loaded = web.Find("en", "звезда").Single();
        Check(loaded.Id == saved.Id && loaded.Word == "star" && loaded.Aliases is ["светило"]);
        Check(loaded.Pronunciation == saved.Pronunciation && loaded.Description == saved.Description);
        Check(loaded.Phrases is [{ Translation: "яркая звезда" }] && loaded.Sentences.Single() == saved.Sentences.Single());

        clock.Now = clock.Now.AddHours(1);
        var graded = web.Review(loaded.Id, loaded.Revision, Rating.Easy);
        Check(graded.Review.DueAt == clock.Now.AddDays(4) && graded.Revision == 2);
        Throws<RevisionException>(() => desktop.Save(saved));
        Throws<RevisionException>(() => desktop.Review(saved.Id, saved.Revision, Rating.Again));
        Throws<RevisionException>(() => desktop.Delete(saved.Id, saved.Revision));
        var edited = desktop.Save(graded with { Word = "Star", Review = new(), CreatedAt = default });
        Check(edited.Review == graded.Review && edited.CreatedAt == saved.CreatedAt && edited.Revision == 3);
        Check(File.Exists(data.VocabularyPath + ".bak"));
        web.Delete(edited.Id, edited.Revision);
        Check(Open().All().Count == 0);
        Throws<RevisionException>(() => desktop.Save(edited));
    }

    public static void Validation()
    {
        using var data = new TemporaryData();
        var service = new VocabularyService(new JsonVocabularyStore(data.DirectoryPath), new Clock());
        var word = new WordEntry { Word = "chat", Translation = "беседа", Sources = ["book.md"] };
        Check(service.Import([word, word with { Word = "CHAT" }]) == 1);
        Check(service.Import([word with { Translation = "разговор" }]) == 0);
        Check(service.Import([word with { Language = "fr" }], onlyWhenEmpty: true) == 0);
        var original = service.All().Single();
        var edited = service.Save(original with { Sources = [], Pronunciation = "/tʃæt/" });
        Check(edited.Translation == "беседа" && edited.Sources is ["book.md"]);
        service.Save(new WordEntry { Word = "chat", Language = "fr", Translation = "кот" });
        Check(service.Find("fr", "chat").Single().Translation == "кот");
        Throws<VocabularyException>(() => service.Save(word with { Word = " CHAT " }));
        Throws<VocabularyException>(() => service.Save(word with { Language = "ru" }));
        Throws<VocabularyException>(() => service.Save(word with { Word = "  " }));
        Throws<VocabularyException>(() => service.Save(word with { Word = "cat", Translation = "" }));
        Throws<VocabularyException>(() => service.Save(word with { Word = "cat", Phrases = [new("", "котик")] }));
        Throws<VocabularyException>(() => service.Import([word with { Word = "talk" }, new WordEntry()]));
        Check(service.All().Count == 2);
    }

    public static void MalformedData()
    {
        using var data = new TemporaryData();
        var service = new VocabularyService(new JsonVocabularyStore(data.DirectoryPath), new Clock());
        string[] invalid =
        [
            "{",
            """{"schemaVersion":42,"words":[]}""",
            """{"schemaVersion":1,"words":[null]}""",
            """{"schemaVersion":1,"words":[{"revision":1,"word":"cat","translation":"кот"}]}"""
        ];
        foreach (string json in invalid)
        {
            File.WriteAllText(data.VocabularyPath, json);
            Throws<InvalidDataException>(() => service.All());
            Throws<InvalidDataException>(() => service.Save(new WordEntry { Word = "dog", Translation = "собака" }));
            Check(File.ReadAllText(data.VocabularyPath) == json);
        }
    }
}
