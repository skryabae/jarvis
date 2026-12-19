using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Jarvis.Core;
using Jarvis.Web;
using static Jarvis.Tests.Assert;

namespace Jarvis.Tests;

internal static class WebTests
{
    private static HttpClient Connect(JarvisServer server)
    {
        var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(server.Url) };
        client.DefaultRequestHeaders.Add("Origin", server.Url);
        return client;
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(path, body);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException($"Empty body from {path}");
    }

    private static async Task Expect(HttpStatusCode status, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        if (response.StatusCode != status)
            throw new InvalidOperationException($"Expected {status} from {response.RequestMessage?.RequestUri}, got {response.StatusCode}.");
    }

    public static async Task Library()
    {
        using var data = new TemporaryData();
        await using var server = await JarvisServer.StartAsync(["--data", data.DirectoryPath, "--port", "0"]);
        using var client = Connect(server);
        string index = await client.GetStringAsync("/");
        Check(index.Contains("/app.js") && index.Contains("/style.css"));
        foreach (var asset in new[] { "app.js", "cards.js", "review.js", "ui.js", "jarvis.svg", "study.svg", "style.css" })
            Check((await client.GetStringAsync("/" + asset)).Length > 100);
        using var response = await client.GetAsync("/api/library");
        response.EnsureSuccessStatusCode();
        Check(response.Headers.CacheControl?.NoStore == true);
        var library = await response.Content.ReadFromJsonAsync<JsonElement>();
        Check(library.GetProperty("words")[0].GetProperty("word").GetString() == "dog");
        Check(library.GetProperty("languages").TryGetProperty("en", out _));
        Check(library.GetProperty("intervals").GetProperty("0").GetProperty("Again").GetDouble() == 10);

        Task<CommandResult> Command(string input) => Post<CommandResult>(client, "/api/commands", new { input });
        Check(await Command("e r собака") is ReadWord { Entry.Word: "dog" });
        var draft = (EditWord)await Command("e w bird");
        var saved = await Post<WordEntry>(client, "/api/words", draft.Entry with { Translation = "птица" });
        Check(saved.Word == "bird" && saved.Revision == 1);
        Check(server.Vocabulary.Find("en", "птица").Single().Id == saved.Id);
        var edit = server.Vocabulary.Save(saved with { Aliases = ["птичка"] });
        Check(await Command("e w птичка") is EditWord { Entry.Word: "bird" });
        await Expect(HttpStatusCode.Conflict, client.PostAsJsonAsync("/api/words", saved));
        var path = $"/api/words/{saved.Id}";
        var review = await Post<WordEntry>(client, path + "/review", new { edit.Revision, rating = "Good" });
        Check(review.Review.Reviews == 1 && review.Review.DueAt == review.Review.LastReviewedAt?.AddDays(2));
        await Expect(HttpStatusCode.Conflict, client.PostAsJsonAsync(path + "/delete", new { edit.Revision }));
        await Expect(HttpStatusCode.NoContent, client.PostAsJsonAsync(path + "/delete", new { review.Revision }));
        Check(server.Vocabulary.Find("en", "bird").Length == 0);
    }

    public static async Task Guards()
    {
        using var data = new TemporaryData();
        await using var server = await JarvisServer.StartAsync(["--data", data.DirectoryPath, "--port", "0"]);
        using var client = Connect(server);
        var initial = server.Vocabulary.All().Single();
        var review = $"/api/words/{initial.Id}/review";
        var validGrade = new { initial.Revision, rating = "Good" };
        var before = File.ReadAllText(data.VocabularyPath);

        await Expect(HttpStatusCode.BadRequest, client.PostAsJsonAsync("/api/words", new WordEntry()));
        using var incomplete = new StringContent("{", Encoding.UTF8, "application/json");
        await Expect(HttpStatusCode.BadRequest, client.PostAsync("/api/words", incomplete));
        await Expect(HttpStatusCode.BadRequest, client.PostAsJsonAsync(review, new { initial.Revision, rating = "Unknown" }));
        await Expect(HttpStatusCode.BadRequest, client.PostAsJsonAsync(review, new { initial.Revision, rating = 3 }));
        await Expect(HttpStatusCode.BadRequest, client.PostAsJsonAsync(review, new { initial.Revision }));
        using var plainText = new StringContent(JsonSerializer.Serialize(validGrade));
        await Expect(HttpStatusCode.Forbidden, client.PostAsync(review, plainText));

        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://example.invalid");
        await Expect(HttpStatusCode.Forbidden, client.PostAsJsonAsync(review, validGrade));
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Host = "example.invalid";
        await Expect(HttpStatusCode.Forbidden, client.GetAsync("/api/library"));
        Check(File.ReadAllText(data.VocabularyPath) == before);
    }
}
