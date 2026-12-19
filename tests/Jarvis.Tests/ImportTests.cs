using Jarvis.Core;
using Jarvis.Core.Import;

namespace Jarvis.Tests;

public static class ImportTests
{
    public static void Run()
    {
        var vault = Directory.CreateTempSubdirectory("JarvisNotes");
        try
        {
            const string note = """
                A sentence with a **highlighted** word. - Предложение.
                - **bear** /bɛr/
                    **Meaning:**
                    1. to carry
                    2. a mammal
                    **Описание:** нести или медведь
                    **Варианты перевода:**
                    1. нести, выдерживать
                    2. медведь
                    **Словосочетания**
                    - bear fruit — приносить плоды
                    2. bear a burden
                        нести бремя
                    **Примеры предложений:**
                    - Bear in mind — it’s useful.
                        **Имей в виду** — это полезно.
                    - Bear in mind — it’s useful. — Имей в виду — это полезно.

                Another **quote**. - Другая цитата.
                - gross /ɡroʊs/
                    Перевод: противный
                    Примеры предложений:
                    - Gross!

                **band-aid** - лейкопластырь
                **reason about** - to think carefully
                - **gotta**
                    Варианты перевода:
                    1. надо
                    **gotta have** — разговорное **need to have**
                    Варианты перевода:
                    1. нужно иметь
                    Словосочетания:
                    - gotta go — надо идти
                    - gotta have time — нужно иметь время
                """;
            var file = Path.Combine(vault.FullName, "A.md");
            File.WriteAllText(file, note);
            var sub = vault.CreateSubdirectory("book");
            File.WriteAllText(Path.Combine(sub.FullName, "B.md"), """
                - **Bear** — сносить
                    Словосочетания:
                    - bear fruit — приносить плоды
                    - bear in mind — иметь в виду
                | Фразовый глагол | Перевод | Пример |
                | --- | --- | --- |
                | **take off** | снять; взлететь | **They took off.** — Они взлетели. |
                | **take off** | снять | **She took off her coat.** — Она сняла пальто. |
                - **put on** ↔ **take off** — надеть ↔ снять
                - **show up** = **appear** — появиться
                - **rain check** - перенести
                **Пример:**
                    - _Can you come?_
                    - _Rain check?_
                    → Давай в другой раз?
                """);
            File.WriteAllText(Path.Combine(sub.FullName, "ignore.txt"), "- **test** — тест");

            var result = ObsidianImporter.Read(vault.FullName);
            WordEntry Get(string key) => result.Entries.Single(e => e.Word == key);
            Check(result.FileCount == 2 && result.Entries.Count == 11, "Recognize entries across files, ignoring excerpts.");
            Check(File.ReadAllText(file) == note, "Keep source files intact.");
            var bear = Get("bear");
            Check(bear.Sources.SequenceEqual(["A.md", "book/B.md"]), "Preserve provenance.");
            Check(bear.Pronunciation == "/bɛr/" && bear.Description == new TextPair("1. to carry\n2. a mammal", "нести или медведь"),
                "Keep pronunciation and bilingual definitions.");
            Check(bear.Translation == "нести" && bear.Aliases.SequenceEqual(["выдерживать", "медведь", "сносить"]),
                "Merge all translation variants.");
            Check(bear.Phrases.Length == 3 && bear.Phrases[1] == new TextPair("bear a burden", "нести бремя"),
                "Read numbered and bulleted bilingual examples, removing duplicates.");
            Check(bear.Sentences.Single() == new TextPair("Bear in mind — it’s useful.", "Имей в виду — это полезно."),
                "Keep dashes within a sentence.");
            Check(Get("gross").Sentences.Single() == new TextPair("Gross!", "") && result.Warnings.Count == 1,
                "Retain untranslated text and report the missing translation.");
            Check(Get("band-aid").Translation == "лейкопластырь" && Get("reason about").Description.Foreign == "to think carefully",
                "Distinguish English glosses from Russian translations.");
            Check(Get("take off").Sentences.Length == 2 && Get("take off").Aliases.Single() == "взлететь",
                "Merge repeated table rows.");
            Check(Get("put on").Translation == "надеть" && Get("show up").Translation == Get("appear").Translation,
                "Keep both sides of antonym and synonym lists.");
            Check(Get("rain check").Sentences.Single() == new TextPair("Can you come?\nRain check?", "Давай в другой раз?"),
                "Preserve multi-line dialogue.");
            Check(Get("gotta").Phrases.Single().Foreign == "gotta go"
                && Get("gotta have").Phrases.Single().Foreign == "gotta have time", "Match nested expressions to examples.");
        }
        finally
        {
            vault.Delete(recursive: true);
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
