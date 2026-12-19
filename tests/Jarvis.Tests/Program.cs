using System.Runtime.CompilerServices;

namespace Jarvis.Tests;

internal static class Program
{
    public static async Task<int> Main()
    {
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("Obsidian import", () => Run(ImportTests.Run)),
            ("Review intervals", () => Run(CoreTests.Scheduling)),
            ("Bilingual commands", () => Run(CoreTests.Commands)),
            ("Persistence and revisions", () => Run(CoreTests.Persistence)),
            ("Import and validation", () => Run(CoreTests.Validation)),
            ("Malformed data", () => Run(CoreTests.MalformedData)),
            ("Web API", WebTests.Library),
            ("Request validation", WebTests.Guards)
        };

        int failures = 0;
        foreach (var (name, run) in tests)
        {
            try
            {
                await run();
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine($"FAIL  {name}{Environment.NewLine}{ex}");
            }
        }
        Console.WriteLine($"{tests.Length - failures}/{tests.Length} test groups passed.");
        return failures == 0 ? 0 : 1;

        static Task Run(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}

internal static class Assert
{
    public static void Check(bool success, [CallerArgumentExpression(nameof(success))] string? expression = null)
    {
        if (!success) throw new InvalidOperationException($"Expected {expression}");
    }

    public static void Throws<T>(Action action, [CallerArgumentExpression(nameof(action))] string? expression = null)
        where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name} from {expression}");
    }
}

internal sealed class TemporaryData : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("JarvisTests-");
    public string DirectoryPath => _directory.FullName;
    public string VocabularyPath => Path.Combine(DirectoryPath, "vocabulary.json");
    public void Dispose() => _directory.Delete(recursive: true);
}
