using System.Net;
using System.Text.Json.Serialization;
using Jarvis.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jarvis.Web;

public sealed class JarvisServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    public string Url => _app.Urls.Single().TrimEnd('/');
    public VocabularyService Vocabulary { get; }
    public CommandRouter Commands { get; }

    private JarvisServer(WebApplication app)
    {
        _app = app;
        Vocabulary = app.Services.GetRequiredService<VocabularyService>();
        Commands = app.Services.GetRequiredService<CommandRouter>();
    }

    public static int GetPort(string[] args)
    {
        var input = Bootstrap.Option(args, "--port") ?? Environment.GetEnvironmentVariable("JARVIS_PORT") ?? "5186";
        return int.TryParse(input, out var port) && port is >= 0 and <= 65535
            ? port : throw new ArgumentException("Set the Jarvis port to a number from 0 to 65535.");
    }

    public static async Task<JarvisServer> StartAsync(string[] args)
    {
        var port = GetPort(args);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(JarvisServer).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = 1024 * 1024;
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.RespectRequiredConstructorParameters = true;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<Rating>(allowIntegerValues: false));
        });
        builder.Services.AddSingleton(Bootstrap.Open(args));
        builder.Services.AddSingleton<ICommandHandler, NavigationCommands>();
        builder.Services.AddSingleton<ICommandHandler, VocabularyCommands>();
        builder.Services.AddSingleton<CommandRouter>();
        var app = builder.Build();
        try
        {
            app.Use(LocalRequests);
            MapAssets(app);
            MapApi(app);
            await app.StartAsync().ConfigureAwait(false);
            return new JarvisServer(app);
        }
        catch
        {
            await app.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task LocalRequests(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        var host = request.Host.Host;
        var origin = request.Headers.Origin.ToString();
        if (host is not ("127.0.0.1" or "localhost") ||
            (origin != "" && origin != $"http://{request.Host}") ||
            (request.Method != "GET" && !request.HasJsonContentType()))
        {
            context.Response.StatusCode = 403;
            return;
        }

        var headers = context.Response.Headers;
        headers.CacheControl = "no-store";
        headers.ContentSecurityPolicy = "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        headers.XContentTypeOptions = "nosniff";
        try { await next(context); }
        catch (VocabularyException e) { await Error(400, e.Message); }
        catch (RevisionException e) { await Error(409, e.Message); }
        catch (InvalidDataException e) { await Error(500, e.Message); }
        catch (IOException) { await Error(503, "Could not access the vocabulary file. Check the data folder and retry."); }

        async Task Error(int code, string error)
        {
            context.Response.StatusCode = code;
            await context.Response.WriteAsJsonAsync(new { error });
        }
    }

    private static void MapAssets(WebApplication app)
    {
        var assembly = typeof(JarvisServer).Assembly;
        const string prefix = "Jarvis.Web.wwwroot.";
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix)))
        {
            var file = name[prefix.Length..];
            var mime = Path.GetExtension(file) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".svg" => "image/svg+xml",
                _ => null
            };
            if (mime == null) continue;
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var data = buffer.ToArray();
            app.MapGet(file == "index.html" ? "/" : "/" + file, () => Results.Bytes(data, mime));
        }
    }

    private sealed record CommandInput(string Input);
    private sealed record Grade(int Revision, Rating Rating);
    private sealed record Remove(int Revision);

    private static void MapApi(WebApplication app)
    {
        app.MapGet("/api/library", (VocabularyService service) =>
        {
            var words = service.All();
            var intervals = words.Select(w => w.Review.IntervalDays).Distinct().ToDictionary(days => days,
                days => Enum.GetValues<Rating>().ToDictionary(rating => rating.ToString(),
                    rating => ReviewScheduler.Interval(days, rating).TotalMinutes));
            return new { words, languages = Languages.Supported, intervals };
        });
        app.MapPost("/api/words", (WordEntry entry, VocabularyService service) => service.Save(entry));
        app.MapPost("/api/words/{id:guid}/review", (Guid id, Grade grade, VocabularyService service) =>
            service.Review(id, grade.Revision, grade.Rating));
        app.MapPost("/api/words/{id:guid}/delete", (Guid id, Remove input, VocabularyService service) =>
        {
            service.Delete(id, input.Revision);
            return Results.NoContent();
        });
        app.MapPost("/api/commands", (CommandInput command, CommandRouter router) =>
            Results.Json<CommandResult>(router.Execute(command.Input)));
    }

    public Task WaitForShutdownAsync() => _app.WaitForShutdownAsync();
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }
}
