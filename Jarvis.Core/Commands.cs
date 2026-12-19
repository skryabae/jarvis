using System.Text.Json.Serialization;

namespace Jarvis.Core;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ReadWord), "read")]
[JsonDerivedType(typeof(EditWord), "edit")]
[JsonDerivedType(typeof(ChooseWord), "choose")]
[JsonDerivedType(typeof(OpenPage), "open")]
[JsonDerivedType(typeof(CommandMessage), "message")]
[JsonDerivedType(typeof(ExitJarvis), "exit")]
public abstract record CommandResult;
public sealed record ReadWord(WordEntry Entry) : CommandResult;
public sealed record EditWord(WordEntry Entry) : CommandResult;
public sealed record ChooseWord(WordEntry[] Matches, bool Edit) : CommandResult;
public sealed record OpenPage(string Path) : CommandResult;
public sealed record CommandMessage(string Message) : CommandResult;
public sealed record ExitJarvis : CommandResult;

public interface ICommandHandler
{
    string Help { get; }
    CommandResult? TryExecute(string input);
}

public sealed class CommandRouter(IEnumerable<ICommandHandler> handlers)
{
    private readonly ICommandHandler[] _handlers = [.. handlers];

    public CommandResult Execute(string input)
    {
        var line = Terms.Clean(input);
        if (line.ToLowerInvariant() is "help" or "?" or "")
            return new CommandMessage(string.Join(Environment.NewLine, _handlers.Select(h => h.Help)));
        foreach (var handler in _handlers)
            if (handler.TryExecute(line) is { } result) return result;
        return new CommandMessage("Unknown command. Type help for a list of commands.");
    }
}

public sealed class NavigationCommands : ICommandHandler
{
    public string Help => "library  ·  review  ·  exit";
    public CommandResult? TryExecute(string input) => input.ToLowerInvariant() switch
    {
        "library" => new OpenPage("/"),
        "review" => new OpenPage("/#review"),
        "exit" => new ExitJarvis(),
        _ => null
    };
}

public sealed class VocabularyCommands(VocabularyService vocabulary) : ICommandHandler
{
    public string Help => "e r <word>  ·  e w <word>   (read / write)\nUse a language code, e.g. fr r bonjour.";

    public CommandResult? TryExecute(string input)
    {
        var parts = input.Split(' ', 3);
        var language = Languages.Code(parts[0]);
        if (!Languages.Supported.ContainsKey(language)) return null;
        if (parts.Length < 3 || parts[1].ToLowerInvariant() is not ("r" or "w"))
            return new CommandMessage(Help);
        var term = parts[2];
        bool edit = parts[1].Equals("w", StringComparison.OrdinalIgnoreCase);
        var matches = vocabulary.Find(language, term);
        if (matches.Length > 1) return new ChooseWord(matches, edit);
        if (matches.Length == 1) return edit ? new EditWord(matches[0]) : new ReadWord(matches[0]);
        if (edit) return new EditWord(Terms.Draft(language, term));
        return new CommandMessage($"No match for “{term}”. Add it with {parts[0]} w {term}.");
    }
}
