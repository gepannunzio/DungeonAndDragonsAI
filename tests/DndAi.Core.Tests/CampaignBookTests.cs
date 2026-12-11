using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Images;
using DndAi.Core.Notebook;
using DndAi.Core.Settings;
using DndAi.Core.Story;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The campaign told as a book to print: chapters by session, scenes, letters, the party and what they know.</summary>
public sealed class CampaignBookTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-book-" + Guid.NewGuid().ToString("N"));

    public CampaignBookTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static readonly DateTimeOffset Start = new(2026, 12, 4, 21, 0, 0, TimeSpan.Zero);

    private static StoredMessage Dm(string text, int minutes) =>
        new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)], Timestamp = Start.AddMinutes(minutes) };

    private static StoredMessage Player(string text, int minutes, string? note = null) =>
        StoredMessage.UserText(text, appNote: note) with { Timestamp = Start.AddMinutes(minutes) };

    private static Character Lira => CharacterTests.Bram() with { Name = "Lira", Race = "elf", Class = "wizard", Level = 3, Backstory = "" };

    /// <summary>Draws the picture a block asks for, the way the app keeps it: «key».png in the campaign's folder.</summary>
    private string Drawn(string folder, string json)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ImageBlock.Parse(json)[0].Key + ".png");
        File.WriteAllBytes(path, Png);
        return path;
    }

    [Fact]
    public void A_claude_campaign_has_a_chapter_per_session_with_its_scenes_letters_rolls_and_party()
    {
        var folder = Path.Combine(_root, "imagenes");
        const string inn = """{"kind":"scene","title":"La posada del Ciervo","prompt":"a cosy inn at night"}""";
        const string forest = """{"kind":"scene","title":"El bosque","prompt":"a dark forest"}""";
        const string face = """{"kind":"portrait","name":"Bram","prompt":"a veteran soldier"}""";
        var innPath = Drawn(folder, inn);
        var forestPath = Drawn(folder, forest);
        var facePath = Drawn(folder, face);
        var campaign = TestData.NewCampaign("La cripta");
        var bramSheet = CharacterTests.Bram() with { Backstory = "Ex sargento de la guardia.\n\nDejó la espada por una deuda." };
        campaign.Party.Add(bramSheet);
        campaign.Party.Add(Lira with { Controller = CharacterController.Claude });
        campaign.Transcript.AddRange(
        [
            StoredMessage.UserText(DndAi.Core.Dm.DungeonMaster.KickoffMessage, hidden: true) with { Timestamp = Start },
            Dm($"La lluvia golpea **la posada**.\n\n**Mara:** ¡Bienvenidos!\n\n---\n\nAfuera, un grito.\n```image\n{inn}\n```\n"
                + "```handout\n{\"title\":\"Aviso\",\"text\":\"Se busca al lobo.\"}\n```\n"
                + "```journal\n{\"places\":[{\"name\":\"Valdemar\",\"note\":\"El pueblo del valle\"}]}\n```\n"
                + "```board\n{\"map\":[\"...\"]}\n```", 1),
            Player("Me acerco a la barra.\n🎲 Percepción: 1d20+3 = 15\n🗺 Bram va a C4", 2, note: "sheets: Bram 44/44"),
            Player("Nos vamos a dormir.", 3, note: ChatViewModel.EndSessionNote),
            Dm("Fin del día.\n```notebook\n{\"session\":\"## La posada\\nLlegaron.\"}\n```", 4),
            Player("Seguimos.", 5),
            Dm($"Los árboles crujen.\n```image\n{forest}\n```\n```image\n{face}\n```", 6),
            Player("¿Qué pasó?", 600),
            Dm("Nada.", 601),
        ]);
        campaign.LevelUps.Add(new CampaignLevelUp { At = 9, Sheet = bramSheet with { Level = 6 } });

        var book = CampaignBook.Read(campaign, folder);

        Assert.Equal("La cripta", book.Title);
        Assert.Equal([1, 2, 3], book.Chapters.Select(c => c.Number));
        Assert.Equal(["La posada del Ciervo", "El bosque", null], book.Chapters.Select(c => c.Title));
        var first = book.Chapters[0].Parts;
        var narration = Assert.IsType<BookNarration>(first[0]);
        Assert.Equal(4, narration.Paragraphs.Count);
        Assert.True(Illumination.IsSpeaker(narration.Paragraphs[1], 0));
        Assert.True(Illumination.IsSceneBreak(narration.Paragraphs[2]));
        Assert.DoesNotContain(narration.Paragraphs, p => p.Spans.Any(s => s.Text.Contains("```", StringComparison.Ordinal) || s.Text.Contains("map", StringComparison.Ordinal)));
        Assert.Equal(new BookScene(innPath, "La posada del Ciervo"), first[1]);
        Assert.Equal("Se busca al lobo.", Assert.IsType<BookLetter>(first[2]).Letter.Text);
        Assert.Equal(new BookPlayerLine(null, "Me acerco a la barra."), first[3]);
        Assert.Equal(new BookRoll("🎲 Percepción: 1d20+3 = 15"), first[4]);
        Assert.Equal(new BookPlayerLine(null, "Nos vamos a dormir."), first[5]);
        Assert.Equal("Fin del día.", string.Concat(Assert.IsType<BookNarration>(first[6]).Paragraphs.SelectMany(p => p.Spans).Select(s => s.Text)));
        Assert.Equal(7, first.Count);
        // The app's notes and the move line never reach the book; the portrait goes with the party, not the story.
        Assert.DoesNotContain(book.Chapters[1].Parts, p => p is BookScene { Caption: "Retrato" });
        Assert.Contains(new BookScene(forestPath, "El bosque"), book.Chapters[1].Parts);
        Assert.Equal(innPath, book.Cover);
        Assert.Equal("Valdemar", Assert.Single(book.Journal).Name);

        Assert.Equal(["Bram", "Lira"], book.Cast.Select(c => c.Name));
        var bram = book.Cast[0];
        Assert.Equal(facePath, bram.Portrait);
        Assert.Equal("Ex sargento de la guardia.", bram.Story);
        Assert.Contains("6", bram.Subtitle);
        Assert.False(bram.Companion);
        Assert.True(book.Cast[1].Companion);
        Assert.Null(book.Cast[1].Portrait);
    }

    [Fact]
    public void With_others_at_the_table_the_lines_say_who_and_a_letter_for_one_character_stays_on_its_sheet()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.AddRange([CharacterTests.Bram(), Lira]);
        campaign.Transcript.AddRange(
        [
            Player("[Mesa: Ana se sentó como Lira]\nLira (Ana): Miro la puerta.\nLira (Ana): 🎲 Investigación: 1d20+2 = 9\nBram: La abro.", 1),
            Dm("La puerta cede.\n```handout\n{\"to\":\"Bram\",\"title\":\"Secreto\",\"text\":\"Solo para vos.\"}\n```\n"
                + "```handout\n{\"title\":\"Mapa\",\"text\":\"El camino al norte.\"}\n```", 2),
        ]);

        var parts = CampaignBook.Read(campaign, _root).Chapters.Single().Parts;

        Assert.Equal(new BookPlayerLine("Lira (Ana)", "Miro la puerta."), parts[0]);
        Assert.Equal(new BookRoll("Lira (Ana): 🎲 Investigación: 1d20+2 = 9"), parts[1]);
        Assert.Equal(new BookPlayerLine("Bram", "La abro."), parts[2]);
        Assert.Equal("Mapa", Assert.Single(parts.OfType<BookLetter>()).Letter.Title);

        // Played alone, the letters were all the player's.
        var alone = TestData.NewCampaign();
        alone.Party.AddRange([CharacterTests.Bram(), Lira]);
        alone.Transcript.AddRange([Player("Abro la puerta.", 1), campaign.Transcript[1]]);
        Assert.Equal(["Secreto", "Mapa"], CampaignBook.Read(alone, _root).Chapters.Single().Parts.OfType<BookLetter>().Select(l => l.Letter.Title));
    }

    [Fact]
    public void A_table_a_person_runs_keeps_only_what_everyone_saw()
    {
        var folder = Path.Combine(_root, "mesa");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "subido-1a2b3c4d.png"), Png);
        File.WriteAllBytes(Path.Combine(folder, "carta.png"), Png);
        var campaign = TestData.NewCampaign();
        campaign.Settings = campaign.Settings with { Dm = DmKind.Human };
        campaign.Party.AddRange([CharacterTests.Bram(), Lira]);
        TableMessage Line(string speaker, string text, int minutes, bool dm = false) =>
            new() { Speaker = speaker, Text = text, FromDm = dm, Timestamp = Start.AddMinutes(minutes) };
        campaign.Table.AddRange(
        [
            Line("DM", "Llegan al **puente**.", 1, dm: true),
            Line("DM", "Solo vos ves la trampa.", 2, dm: true) with { Channel = "Lira" },
            Line("DM", "🎲 Sigilo del goblin: 1d20+6 = 18", 3, dm: true) with { Kind = TableMessageKind.Roll, DmOnly = true },
            Line("Lira (Ana)", "Bram, cuidado.", 4) with { WhisperFrom = "Lira", WhisperTo = "Bram" },
            Line("Lira (Ana)", "Cruzo despacio.", 5),
            Line("Lira (Ana)", "🎲 Acrobacias: 1d20+4 = 16", 6) with { Kind = TableMessageKind.Roll },
            Line("DM", "🖼", 7, dm: true) with { Image = "subido-1a2b3c4d.png" },
            Line("", "Nota", 8) with { Kind = TableMessageKind.Note, Handout = new Handout("Edicto", "Prohibido cruzar.", null) { Image = "carta.png" } },
            Line("", "Nota", 9) with { Kind = TableMessageKind.Note, Handout = new Handout("Secreto", "Para Lira.", "Lira"), Channel = "Lira" },
            Line("", "Ana se unió", 10) with { Kind = TableMessageKind.Note },
            Line("DM", "Nivel 6", 11, dm: true) with { Kind = TableMessageKind.LevelUp, NewSheet = CharacterTests.Bram() with { Level = 6 } },
        ]);

        var book = CampaignBook.Read(campaign, folder);

        var parts = book.Chapters.Single().Parts;
        Assert.Equal(5, parts.Count);
        Assert.Equal("Llegan al ", Assert.IsType<BookNarration>(parts[0]).Paragraphs[0].Spans[0].Text);
        Assert.Equal(new BookPlayerLine("Lira (Ana)", "Cruzo despacio."), parts[1]);
        Assert.Equal(new BookRoll("Lira (Ana): 🎲 Acrobacias: 1d20+4 = 16"), parts[2]);
        Assert.Equal(new BookScene(Path.Combine(folder, "subido-1a2b3c4d.png"), ""), parts[3]);
        var letter = Assert.IsType<BookLetter>(parts[4]);
        Assert.Equal("Edicto", letter.Letter.Title);
        Assert.Equal(Path.Combine(folder, "carta.png"), letter.Picture);
        Assert.Empty(book.Journal);
        Assert.Contains("6", book.Cast[0].Subtitle);
    }

    [Fact]
    public void The_page_is_one_file_with_its_pictures_and_fonts_inside_and_the_text_kept_as_text()
    {
        var picture = Path.Combine(_root, "escena.png");
        var book = new CampaignBookContent(
            "La <cripta>",
            [new BookCharacter("Bram", "Humano · Guerrero 5", picture, "Ex sargento.", false)],
            [
                new BookChapter(1, "La posada", Start, [
                    new BookNarration(ChatMarkup.Parse("La lluvia <script>alert(1)</script> cae.\n\n**Mara:** ¡Hola!\n\n***")),
                    new BookPlayerLine("Lira (Ana)", "Abro \"la\" puerta & entro."),
                    new BookRoll("🎲 Percepción: 1d20+3 = 15"),
                    new BookScene(picture, "La posada"),
                    new BookLetter(new Handout("Aviso", "Se busca\nal lobo.", "Bram"), null),
                ]),
                new BookChapter(4, null, Start.AddDays(7), [new BookPlayerLine(null, "Sigo.")]),
            ],
            [new JournalEntry(JournalKind.Quest, "El lobo", "Cazarlo", QuestStatus.Done), new JournalEntry(JournalKind.Place, "Valdemar", "")],
            picture);
        var read = new List<string>();

        var html = CampaignBook.Html(book, path =>
        {
            read.Add(path);
            return Png;
        }, [new BookFont("Cinzel", 700, false, [1, 2, 3])], Start);

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("Content-Security-Policy", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("<title>La &lt;cripta&gt;</title>", html);
        Assert.Contains("Abro &quot;la&quot; puerta &amp; entro.", html);
        Assert.Contains("data:image/png;base64," + Convert.ToBase64String(Png), html);
        Assert.Contains("src: url(data:font/ttf;base64,AQID)", html);
        Assert.Contains("<p class=\"opening\">", html);
        Assert.Contains("<span class=\"speaker\">Mara:</span>", html);
        Assert.Contains("Capítulo I</h2>", html);
        Assert.Contains("Capítulo IV</h2>", html);
        Assert.Contains("href=\"#cap-4\"", html);
        Assert.Contains($"del {CampaignBook.Day(Start)} al {CampaignBook.Day(Start.AddDays(7))}", html);
        Assert.Contains("diciembre de 2026", html);
        Assert.Contains("Para Bram", html);
        Assert.Contains("(Cumplida)", html);
        Assert.Contains("Letras: Cinzel", html);
        Assert.Equal(3, read.Count(p => p == picture));
    }

    [Fact]
    public void A_campaign_not_started_yet_still_makes_a_book_that_says_so()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());

        var html = CampaignBook.Html(CampaignBook.Read(campaign, _root), _ => null);

        Assert.Contains("La historia todavía no empezó.", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("@font-face", html);
    }

    [Theory]
    [InlineData(1, "I")]
    [InlineData(4, "IV")]
    [InlineData(9, "IX")]
    [InlineData(14, "XIV")]
    [InlineData(40, "XL")]
    [InlineData(1994, "MCMXCIV")]
    public void Chapters_are_numbered_in_roman(int number, string roman) => Assert.Equal(roman, CampaignBook.Roman(number));

    [Fact]
    public async Task The_list_writes_the_book_of_a_campaign_with_its_pictures()
    {
        var store = new InMemoryCampaignStore();
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        const string scene = """{"kind":"scene","title":"El puente","prompt":"a stone bridge"}""";
        campaign.Transcript.Add(Dm($"Cruzan el puente.\n```image\n{scene}\n```", 1));
        await store.SaveAsync(campaign);
        Drawn(Path.Combine(_root, "imagenes", campaign.Id.ToString("N")), scene);
        var settings = new InMemorySettingsStore();
        var main = new MainViewModel(store, new CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under(Path.Combine(_root, "srd"))), settings,
            new ApiKeyProvider(settings, new ReverseProtector(), () => null), new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude",
            imagesRoot: Path.Combine(_root, "imagenes"), notesRoot: Path.Combine(_root, "notas"), notebooks: new NotebookStore(Path.Combine(_root, "cuadernos")));
        await main.RefreshAsync();
        var file = Path.Combine(_root, "libro.html");

        Assert.Null(await main.WriteCampaignBookAsync(main.Campaigns[0], file));

        var html = File.ReadAllText(file);
        Assert.Contains("Cruzan el puente.", html);
        Assert.Contains("El puente", html);
        Assert.Contains("data:image/png;base64,", html);
        Assert.False(File.Exists(file + ".tmp"));
        Assert.StartsWith("No pude guardar el libro", await main.WriteCampaignBookAsync(main.Campaigns[0], Path.Combine(_root, "no-existe", "libro.html")));
    }
}
