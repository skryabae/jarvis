using Jarvis.Web;

if (Array.IndexOf(args, "--import") >= 0)
{
    return Bootstrap.Import(args);
}

await using var server = await JarvisServer.StartAsync(args);
Console.WriteLine($"Jarvis is listening at {server.Url}");
await server.WaitForShutdownAsync();
return 0;
