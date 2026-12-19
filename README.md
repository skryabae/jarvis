# Jarvis

Jarvis pairs a Windows command launcher with a local vocabulary library and spaced repetition. Both interfaces share one .NET 10 service and one JSON file. The shortcut works while the desktop application is running.

## Start on Windows

Run [CommandExecutor.exe](CommandExecutor/bin/Release/net10.0-windows/CommandExecutor.exe) after a Release build, or use the .NET 10 SDK from the solution directory.

```powershell
dotnet run --project CommandExecutor
```

The launcher starts the [web library](http://127.0.0.1:5186/) too. Press **Ctrl+Alt+J** from any application. **Esc** hides the launcher. Click the corgi in the notification area to bring it back, or right-click it to open the library, review cards or quit. Opening the desktop app a second time on the same port requests the existing launcher.

| Command | Result |
| --- | --- |
| `e r собака` or `e r dog` | Look up a card in English by its word or a Russian translation. |
| `e w forecast` or `e w прогноз` | Open the matching editor or start a new card with the known field filled in. |
| `e r take off` | Look up a whole phrase. No quotes are needed. |
| `fr w chien` | Write a French card. The native language remains Russian. |
| `library` or `review` | Open the web library or a review session. |
| `help` | List commands. |
| `exit` | Quit the desktop app and its local server. |

In the browser, press **Ctrl+K** to run a command. There, `exit` just closes the palette. Press **/** to search the library. Use the language menu to switch decks. `e` is an alias for `en`. Other commands use the language code shown by the editor.

### Reading and writing

Click the word, a definition, a phrase or a sentence to switch that item between languages. Click again to return to the original. The desktop card supports **Ctrl+E** to edit and **Ctrl+S** in the editor to save. The browser editor also offers deletion with confirmation.

Each learning language has its own words. Additional Russian translations are searchable. When several words share the same translation, the launcher offers a choice. A missing read leaves the library unchanged. For a new word, supply the word and its Russian translation. Definitions, pronunciations and examples are optional and are entered manually. The app does not call a translation service.

### Reviewing

Each session has up to 10 cards. Jarvis prioritizes overdue reviews and fills the remaining slots with shuffled new cards. Open any hints you want on the foreign side. Flip with the button or **Space** to see the same sections in Russian. Flip back to check the original. Grade the answer on the Russian side using the buttons or **1–4**.

| Key | Rating | First interval | Later intervals |
| --- | --- | --- | --- |
| 1 | Again | 10 minutes | 10 minutes, resets the day interval |
| 2 | Hard | 1 day | Previous days × 1.2 |
| 3 | Good | 2 days | Previous days × 2.5 |
| 4 | Easy | 4 days | Previous days × 3.5 |

The scheduler rounds intervals up to whole days, with a maximum of 3,650 days. It records grades immediately. A card becomes **Mastered** at an interval of 21 days. Open the word in the library to see the next review time. When no words are due, free practice leaves dates unchanged.

## Data, backups and import

In this checkout, [data/vocabulary.json](data/vocabulary.json) holds the cards and review state. In a published copy outside the solution, the default directory is `%LOCALAPPDATA%\Jarvis`. Set `JARVIS_DATA` or pass `--data <directory>` to share a specific folder between installations. Point the app at the directory containing the file. A brand-new library starts with the example **dog**.

The top level contains `schemaVersion` and `words`. Every card has a stable ID, revision, learning and native language codes, a headword, translation, aliases, pronunciation, a bilingual definition, arrays of bilingual phrases and sentences, relative source paths, creation time and review state. A bilingual text pair uses `foreign` and `translation`. Separate records let multiple foreign words share a Russian translation.

Writes take a file lock and replace the complete file atomically. Stale edits are rejected. The previous version is kept in `vocabulary.json.bak`. To recover it, exit Jarvis, preserve a copy of the current file, then copy the backup to `vocabulary.json`. Keep independent backups of the whole data folder. It is excluded from source control. The prototype's old `words.json` and TestConsole SQLite files are separate and untouched.

### Add more Obsidian notes

The initial library already contains the imported English notes. Import is a one-way snapshot. Jarvis never writes to Obsidian. Run this in PowerShell from the project root to preview a later import.

```powershell
$vault = Join-Path $env:USERPROFILE 'OneDrive\Документы\Obsidian Vault\English'
dotnet run --project Jarvis.Web -- --import "$vault" --definitions data/definitions.json --dry-run
```

Remove `--dry-run` to add unseen words. Existing cards keep their edits and schedules. Renaming a headword makes the old spelling eligible for import again. The English/Russian reader scans nested Markdown files, merges repeated headwords and supports the vocabulary sections, glosses and phrasal verb tables in this vault. It skips unrelated prose and reports missing example translations. Check other note formats before relying on the counts.

[definitions.json](data/definitions.json) is an optional, editable supplement for this vault. It contains Russian definitions and fills gaps in the source. It also corrects two headwords, supplies three missing Russian translations and completes two sentence translations. Warnings refer to the original notes before these additions. On another machine, copy the data folder or omit `--definitions` if no supplement exists. Cards without a Russian headword are skipped during import. Newly added notes do not receive generated definitions automatically.

## Settings and development

Use `JARVIS_HOTKEY` to change the global shortcut before launch, for example `$env:JARVIS_HOTKEY = 'Ctrl+Shift+J'`. If the combination is occupied, the tray remains available. Use `JARVIS_PORT` or `--port` to change the HTTP port. The server binds to IPv4 loopback. All front-end assets are embedded, so rebuild after changing HTML, JS, CSS or SVG files.

For the browser alone, run `dotnet run --project Jarvis.Web`. When the desktop app is running, open its existing URL or start the extra server on a different port. To build and run the automated tests, use the following commands. Stop the desktop app before rebuilding the same configuration on Windows.

```powershell
dotnet build Jarvis.slnx -c Release -m:1
dotnet run --project tests/Jarvis.Tests -c Release --no-build
```

The test runner uses temporary folders and ephemeral loopback ports. It exits with a nonzero status on failure. The existing `tools/TestConsole` EF Core experiment may need a NuGet restore for a full solution build. The library, desktop launcher, web host and tests use only .NET shared frameworks.

### Architecture

- [Jarvis.Core](Jarvis.Core) contains the vocabulary model, validation, lookup, command routing, scheduler, store interface, JSON implementation and Markdown reader.
- [Jarvis.Web](Jarvis.Web) provides the standalone CLI, shared ASP.NET Core host, HTTP endpoints and browser interface.
- [CommandExecutor](CommandExecutor) provides WPF windows, the global hotkey and a Windows notification icon. It hosts the same server in process.
- [Jarvis.Tests](tests/Jarvis.Tests) covers commands, duplicate and conflict handling, import, storage recovery, intervals, HTTP endpoints and embedded assets.

To add an unrelated command, implement [ICommandHandler](Jarvis.Core/Commands.cs). Return `null` for input the handler does not own. Return a result for the desktop or web interface to present.

```csharp
public sealed class ClockCommand : ICommandHandler
{
    public string Help => "time";
    public CommandResult? TryExecute(string input) =>
        input.Equals("time", StringComparison.OrdinalIgnoreCase)
            ? new CommandMessage(DateTimeOffset.Now.ToString("t"))
            : null;
}
```

Register it in [JarvisServer.StartAsync](Jarvis.Web/JarvisServer.cs) with `builder.Services.AddSingleton<ICommandHandler, ClockCommand>();`. Both palettes will recognize it and include it in help. Define a new command result and presentation code only when an existing result cannot represent the interaction.
