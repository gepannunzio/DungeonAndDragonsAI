using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Images;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Story;

/// <summary>A piece of a chapter, in the order the story told it.</summary>
public abstract record BookPart;

/// <summary>What the DM narrated, paragraph by paragraph (speakers, scene breaks and all).</summary>
public sealed record BookNarration(IReadOnlyList<MarkupParagraph> Paragraphs) : BookPart;

/// <summary>What a player said or did; <see cref="Speaker"/> when the table said who.</summary>
public sealed record BookPlayerLine(string? Speaker, string Text) : BookPart;

/// <summary>A roll, as the table saw it («🎲 Ataque: d20+5 = 17»).</summary>
public sealed record BookRoll(string Text) : BookPart;

/// <summary>A drawn scene, or a picture shown to everyone.</summary>
public sealed record BookScene(string Path, string Caption) : BookPart;

/// <summary>Something written the DM gave out (a letter, an inscription), with its picture when it had one.</summary>
public sealed record BookLetter(Handout Letter, string? Picture) : BookPart;

/// <summary>One sitting of the game: its number (the same as the sheets' history), the first scene's title, and the day.</summary>
public sealed record BookChapter(int Number, string? Title, DateTimeOffset Day, IReadOnlyList<BookPart> Parts);

/// <summary>Someone of the party, as the last sheet the app knows has them, with their portrait.</summary>
public sealed record BookCharacter(string Name, string Subtitle, string? Portrait, string Story, bool Companion);

/// <summary>Everything the book tells, read from a campaign; <see cref="CampaignBook.Html"/> lays it out.</summary>
public sealed record CampaignBookContent(
    string Title,
    IReadOnlyList<BookCharacter> Cast,
    IReadOnlyList<BookChapter> Chapters,
    IReadOnlyList<JournalEntry> Journal,
    string? Cover);

/// <summary>An OFL font the app ships, embedded in the book so it looks the same on any PC (unmodified, as the license allows).</summary>
public sealed record BookFont(string Family, int Weight, bool Italic, byte[] Data);

/// <summary>
/// The campaign told as a book to print or keep: a cover, the party, one chapter per session (the narration, what the
/// players said and rolled, the scenes and the letters, in order), and what the party knows. Only what everyone at the
/// table saw: at a table a person runs, private channels, whispers and hidden rolls stay out; at a Claude table where others
/// joined, a letter for one character stays on that sheet; the DM's notebook never goes in.
/// One HTML file with the pictures and fonts inside, for the browser to print or save as PDF.
/// </summary>
public static partial class CampaignBook
{
    /// <summary>Longest part of a character's story the cast page shows.</summary>
    public const int MaxStory = 600;

    [GeneratedRegex(@"```[^\n]*\n.*?(```|$)", RegexOptions.Singleline)]
    private static partial Regex AnyFence();

    /// <summary>Reads the story of a campaign whose pictures are in <paramref name="imageFolder"/>.</summary>
    public static CampaignBookContent Read(Campaign campaign, string imageFolder) =>
        campaign.Settings.Dm == DmKind.Human ? ReadTable(campaign, imageFolder) : ReadTranscript(campaign, imageFolder);

    private static CampaignBookContent ReadTranscript(Campaign campaign, string folder)
    {
        var chapters = new Chapters();
        var journal = new Journal();
        var portraits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var names = campaign.Party.Select(c => c.Name).ToList();
        // Played alone, every letter was the player's; with others at the table, one for a single character stays on its sheet.
        var shared = campaign.Transcript.Any(m => m.Role == MessageRole.User && !m.Hidden && OthersPlayed(m.DisplayText, names));
        var ending = false;
        foreach (var message in campaign.Transcript)
        {
            // Every line counts the sessions, hidden ones too, so the chapters match the sheets' history.
            var session = chapters.Clock.Tick(message.Timestamp);
            if (message.Hidden)
                continue;
            if (message.Role == MessageRole.User)
            {
                foreach (var part in PlayerParts(message.DisplayText, names))
                    chapters.Add(session, message.Timestamp, part);
                ending = message.ModelText.Contains(ChatViewModel.EndSessionNote, StringComparison.Ordinal);
                continue;
            }
            var text = message.DisplayText;
            var (withoutImages, requests) = ImageBlock.Extract(text);
            var (withoutLetters, handouts) = HandoutBlock.Extract(withoutImages);
            var (withoutJournal, entries) = JournalBlock.Extract(withoutLetters);
            journal.Apply(entries);
            var narration = AnyFence().Replace(withoutJournal, "").Trim();
            if (narration.Length > 0)
                chapters.Add(session, message.Timestamp, new BookNarration(ChatMarkup.Parse(narration)));
            foreach (var request in requests)
            {
                var path = Path.Combine(folder, request.Key + ".png");
                if (!File.Exists(path))
                    continue;
                if (request.Kind == ImageKind.Portrait && request.Name is { Length: > 0 } name)
                    portraits[name.Trim()] = path;
                else if (request.Kind == ImageKind.Scene)
                    chapters.Add(session, message.Timestamp, new BookScene(path, request.Caption), request.Title);
            }
            foreach (var handout in handouts.Where(h => h.IsForEveryone || !shared))
                chapters.Add(session, message.Timestamp, new BookLetter(handout, null));
            if (ending && text.Length > 0)
            {
                chapters.Clock.Close();
                ending = false;
            }
        }
        // The sheets as the level ups left them.
        var latest = Sheets(campaign.Party);
        foreach (var levelUp in campaign.LevelUps)
            latest[levelUp.Sheet.Name] = levelUp.Sheet;
        return new CampaignBookContent(campaign.Settings.Name, Cast(campaign.Party, latest, folder, portraits), chapters.All, journal.Entries,
            chapters.FirstScene);
    }

    private static CampaignBookContent ReadTable(Campaign campaign, string folder)
    {
        var chapters = new Chapters();
        var latest = Sheets(campaign.Party);
        foreach (var message in campaign.Table)
        {
            var session = chapters.Clock.Tick(message.Timestamp);
            if (message is { Kind: TableMessageKind.LevelUp, NewSheet: { } sheet })
                latest[sheet.Name] = sheet;
            // Only what the whole table saw.
            if (message.DmOnly || message.Channel is not null || message.IsWhisper)
                continue;
            var picture = message.Image is { } image && ImageFiles.FileName().IsMatch(image) && File.Exists(Path.Combine(folder, image))
                ? Path.Combine(folder, image)
                : null;
            switch (message.Kind)
            {
                case TableMessageKind.Say when message.FromDm:
                    var text = message.Text.Trim();
                    if (text.Length > 0 && text != "🖼")
                        chapters.Add(session, message.Timestamp, new BookNarration(ChatMarkup.Parse(text)));
                    if (picture is not null)
                        chapters.Add(session, message.Timestamp, new BookScene(picture, ""));
                    break;
                case TableMessageKind.Say:
                    if (message.Text.Trim() is { Length: > 0 } said && said != "🖼")
                        chapters.Add(session, message.Timestamp, new BookPlayerLine(message.Speaker, said));
                    if (picture is not null)
                        chapters.Add(session, message.Timestamp, new BookScene(picture, ""));
                    break;
                case TableMessageKind.Roll:
                    // The line says what was rolled; the table shows who beside it.
                    chapters.Add(session, message.Timestamp,
                        new BookRoll(message.Speaker is { Length: > 0 } roller && !message.Text.StartsWith(roller + ":", StringComparison.Ordinal)
                            ? $"{roller}: {message.Text}"
                            : message.Text));
                    break;
                // A public line: for everyone, or for a companion the DM plays.
                case TableMessageKind.Note when message.Handout is { } handout:
                    var drawn = handout.Image is { } file && ImageFiles.FileName().IsMatch(file) && File.Exists(Path.Combine(folder, file))
                        ? Path.Combine(folder, file)
                        : null;
                    chapters.Add(session, message.Timestamp, new BookLetter(handout, drawn));
                    break;
            }
        }
        return new CampaignBookContent(campaign.Settings.Name, Cast(campaign.Party, latest, folder, new Dictionary<string, string>()), chapters.All, [], chapters.FirstScene);
    }

    /// <summary>A player's message: what each one said (a table names them: «Lira (Ana): …»), and their rolls.</summary>
    private static IEnumerable<BookPart> PlayerParts(string text, IReadOnlyList<string> party)
    {
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (TableOnly(line))
                continue;
            var who = Speaker(line, party);
            var said = who is null ? line : line[(who.Length + 2)..].Trim();
            if (TableOnly(said))
                continue;
            if (said.StartsWith("🎲", StringComparison.Ordinal))
                yield return new BookRoll(who is null ? said : $"{who}: {said}");
            else
                yield return new BookPlayerLine(who, said);
        }
    }

    /// <summary>The table's own notes, moves and measures are for the DM, not the story.</summary>
    private static bool TableOnly(string line) =>
        line.Length == 0 || line.StartsWith("[Mesa:", StringComparison.Ordinal) || line.StartsWith("🗺", StringComparison.Ordinal)
        || line.StartsWith("📐", StringComparison.Ordinal);

    /// <summary>"Lira (Ana)" or "Bram" when the line starts with a party member's name and a colon, as a table's lines do.</summary>
    private static string? Speaker(string line, IReadOnlyList<string> party)
    {
        var colon = line.IndexOf(": ", StringComparison.Ordinal);
        if (colon <= 0)
            return null;
        var who = line[..colon];
        return party.Any(name => who.Equals(name, StringComparison.OrdinalIgnoreCase) || who.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase))
            ? who
            : null;
    }

    /// <summary>Whether someone else played at the table: a table note, or a line said by «Lira (Ana)».</summary>
    private static bool OthersPlayed(string text, IReadOnlyList<string> party) =>
        text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Any(line =>
            line.StartsWith("[Mesa:", StringComparison.Ordinal) || Speaker(line, party) is { } who && who.Contains(" (", StringComparison.Ordinal));

    /// <summary>Each member's sheet by name (the first of two with the same name).</summary>
    private static Dictionary<string, Character> Sheets(IEnumerable<Character> party)
    {
        var sheets = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var member in party)
            sheets.TryAdd(member.Name, member);
        return sheets;
    }

    private static List<BookCharacter> Cast(IReadOnlyList<Character> party, IReadOnlyDictionary<string, Character> latest, string folder,
        IReadOnlyDictionary<string, string> portraits) =>
        party.Select(c =>
        {
            var sheet = latest.TryGetValue(c.Name, out var last) ? last : c;
            var portrait = ImageFiles.FindOwnPortrait(folder, c.Name) ?? (portraits.TryGetValue(c.Name, out var drawn) ? drawn : null);
            var story = sheet.Backstory.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
            if (story.Length > MaxStory)
                story = story[..MaxStory].TrimEnd() + "…";
            return new BookCharacter(c.Name, new CharacterSheetViewModel(sheet).Subtitle, portrait, story, c.Controller == CharacterController.Claude);
        }).ToList();

    /// <summary>The chapters as the story goes: a new one with each session.</summary>
    private sealed class Chapters
    {
        public SessionClock Clock { get; } = new();

        private readonly List<(int Number, string? Title, DateTimeOffset Day, List<BookPart> Parts)> _chapters = [];

        public string? FirstScene { get; private set; }

        public void Add(int session, DateTimeOffset at, BookPart part, string? title = null)
        {
            if (_chapters.Count == 0 || _chapters[^1].Number != session)
                _chapters.Add((session, null, at, []));
            var chapter = _chapters[^1];
            chapter.Parts.Add(part);
            if (part is BookScene scene)
            {
                FirstScene ??= scene.Path;
                // The first scene's title names the chapter.
                if (chapter.Title is null && title is { Length: > 0 })
                    _chapters[^1] = chapter with { Title = title.Trim() };
            }
        }

        public IReadOnlyList<BookChapter> All => _chapters.Select(c => new BookChapter(c.Number, c.Title, c.Day, c.Parts)).ToList();
    }

    // --- The page ---------------------------------------------------------------------------------------------------------

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Text made safe for the page: the five characters HTML reads, nothing else.</summary>
    public static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    /// <summary>«12 de diciembre de 2026», in the PC's time.</summary>
    public static string Day(DateTimeOffset at) => at.ToLocalTime().ToString("d 'de' MMMM 'de' yyyy", Spanish);

    /// <summary>I, II, III…: how the chapters are numbered.</summary>
    public static string Roman(int number)
    {
        if (number is <= 0 or >= 4000)
            return number.ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        foreach (var (value, letters) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
        {
            while (number >= value)
            {
                sb.Append(letters);
                number -= value;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// The book as one HTML page. <paramref name="picture"/> reads a picture for the page (made smaller when big; null leaves
    /// it out); <paramref name="fonts"/> go inside, or the browser uses a book face of its own.
    /// </summary>
    public static string Html(CampaignBookContent book, Func<string, byte[]?> picture, IReadOnlyList<BookFont>? fonts = null, DateTimeOffset? made = null)
    {
        var html = new StringBuilder();
        static string E(string text) => Escape(text);
        string? Src(string? path)
        {
            if (path is null || picture(path) is not { Length: > 0 } bytes || ImageFiles.ExtensionOf(bytes) is not { } extension)
                return null;
            return $"data:image/{(extension == ".png" ? "png" : "jpeg")};base64,{Convert.ToBase64String(bytes)}";
        }

        html.Append("<!DOCTYPE html>\n<html lang=\"es\">\n<head>\n<meta charset=\"utf-8\">\n");
        html.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'\">\n");
        html.Append("<title>").Append(E(book.Title)).Append("</title>\n<style>\n");
        foreach (var font in fonts ?? [])
            html.Append("@font-face { font-family: \"").Append(font.Family).Append("\"; font-weight: ").Append(font.Weight)
                .Append("; font-style: ").Append(font.Italic ? "italic" : "normal")
                .Append("; src: url(data:font/ttf;base64,").Append(Convert.ToBase64String(font.Data)).Append(") format(\"truetype\"); }\n");
        html.Append(Style);
        html.Append("</style>\n</head>\n<body>\n");

        // The cover.
        html.Append("<section class=\"cover\">\n<div class=\"kicker\">Crónica de la campaña</div>\n<h1>").Append(E(book.Title)).Append("</h1>\n");
        if (book.Chapters.Count > 0)
        {
            var first = book.Chapters[0].Day;
            var last = book.Chapters[^1].Day;
            html.Append("<div class=\"when\">").Append(Day(first) == Day(last) ? E(Day(first)) : $"del {E(Day(first))} al {E(Day(last))}").Append("</div>\n");
        }
        if (Src(book.Cover) is { } cover)
            html.Append("<img class=\"frontispiece\" src=\"").Append(cover).Append("\" alt=\"\">\n");
        if (book.Cast.Count > 0)
            html.Append("<div class=\"party\">").Append(E(string.Join(" · ", book.Cast.Select(c => c.Name)))).Append("</div>\n");
        html.Append("<div class=\"fleuron\">❦</div>\n</section>\n");

        // The party.
        if (book.Cast.Count > 0)
        {
            html.Append("<section class=\"cast\">\n<h2>Los protagonistas</h2>\n");
            foreach (var member in book.Cast)
            {
                html.Append("<div class=\"member\">");
                if (Src(member.Portrait) is { } face)
                    html.Append("<img src=\"").Append(face).Append("\" alt=\"\">");
                html.Append("<div><h3>").Append(E(member.Name)).Append("</h3><div class=\"what\">").Append(E(member.Subtitle))
                    .Append(member.Companion ? " · compañero del grupo" : "").Append("</div>");
                if (member.Story.Length > 0)
                    html.Append("<p>").Append(E(member.Story)).Append("</p>");
                html.Append("</div></div>\n");
            }
            html.Append("</section>\n");
        }

        // The contents.
        if (book.Chapters.Count > 1)
        {
            html.Append("<section class=\"contents\">\n<h2>Índice</h2>\n<ol>\n");
            foreach (var chapter in book.Chapters)
                html.Append("<li><a href=\"#cap-").Append(chapter.Number).Append("\">Capítulo ").Append(Roman(chapter.Number)).Append("</a>")
                    .Append(chapter.Title is { } t ? $" · <i>{E(t)}</i>" : "").Append(" <span>").Append(E(Day(chapter.Day))).Append("</span></li>\n");
            html.Append("</ol>\n</section>\n");
        }

        if (book.Chapters.Count == 0)
            html.Append("<section class=\"chapter\"><p class=\"empty\">La historia todavía no empezó.</p></section>\n");
        foreach (var chapter in book.Chapters)
        {
            html.Append("<section class=\"chapter\" id=\"cap-").Append(chapter.Number).Append("\">\n<h2>Capítulo ").Append(Roman(chapter.Number)).Append("</h2>\n");
            if (chapter.Title is { } title)
                html.Append("<h3>").Append(E(title)).Append("</h3>\n");
            html.Append("<div class=\"day\">").Append(E(Day(chapter.Day))).Append("</div>\n");
            var opened = false;
            foreach (var part in chapter.Parts)
            {
                switch (part)
                {
                    case BookNarration narration:
                        foreach (var paragraph in narration.Paragraphs)
                        {
                            if (Illumination.IsSceneBreak(paragraph))
                            {
                                html.Append("<div class=\"fleuron\">❦</div>\n");
                                continue;
                            }
                            // The chapter opens with an illuminated letter.
                            var opening = !opened && !Illumination.IsSpeaker(paragraph, 0);
                            opened = true;
                            html.Append(opening ? "<p class=\"opening\">" : "<p>");
                            for (var i = 0; i < paragraph.Spans.Count; i++)
                            {
                                var span = paragraph.Spans[i];
                                if (ReferenceEquals(span, MarkupSpan.LineBreak))
                                {
                                    html.Append("<br>");
                                    continue;
                                }
                                var body = E(span.Text);
                                if (Illumination.IsSpeaker(paragraph, i))
                                    html.Append("<span class=\"speaker\">").Append(body).Append("</span>");
                                else if (span.Bold && span.Italic)
                                    html.Append("<b><i>").Append(body).Append("</i></b>");
                                else if (span.Bold)
                                    html.Append("<b>").Append(body).Append("</b>");
                                else if (span.Italic)
                                    html.Append("<i>").Append(body).Append("</i>");
                                else
                                    html.Append(body);
                            }
                            html.Append("</p>\n");
                        }
                        break;
                    case BookPlayerLine line:
                        html.Append("<p class=\"player\">");
                        if (line.Speaker is { } speaker)
                            html.Append("<span class=\"who\">").Append(E(speaker)).Append(":</span> ");
                        html.Append("—").Append(E(line.Text)).Append("</p>\n");
                        break;
                    case BookRoll roll:
                        html.Append("<p class=\"roll\">").Append(E(roll.Text)).Append("</p>\n");
                        break;
                    case BookScene scene when Src(scene.Path) is { } src:
                        html.Append("<figure><img src=\"").Append(src).Append("\" alt=\"\">");
                        if (scene.Caption.Length > 0)
                            html.Append("<figcaption>").Append(E(scene.Caption)).Append("</figcaption>");
                        html.Append("</figure>\n");
                        break;
                    case BookLetter letter:
                        html.Append("<div class=\"letter\"><h4>").Append(E(letter.Letter.Title)).Append("</h4>");
                        if (letter.Letter.To is { } to)
                            html.Append("<div class=\"to\">Para ").Append(E(to)).Append("</div>");
                        if (Src(letter.Picture) is { } drawn)
                            html.Append("<img src=\"").Append(drawn).Append("\" alt=\"\">");
                        html.Append("<div class=\"text\">").Append(E(letter.Letter.Text)).Append("</div></div>\n");
                        break;
                }
            }
            html.Append("<div class=\"fleuron end\">❦</div>\n</section>\n");
        }

        // What the party knows.
        if (book.Journal.Count > 0)
        {
            html.Append("<section class=\"journal\">\n<h2>Lo que el grupo sabe</h2>\n");
            foreach (var (label, kind) in new[] { ("Misiones", JournalKind.Quest), ("Personas", JournalKind.Person), ("Lugares", JournalKind.Place) })
            {
                var entries = book.Journal.Where(e => e.Kind == kind).OrderBy(e => kind == JournalKind.Quest && e.Status != QuestStatus.Open ? 1 : 0).ToList();
                if (entries.Count == 0)
                    continue;
                html.Append("<h3>").Append(label).Append("</h3>\n");
                foreach (var entry in entries)
                    html.Append("<p><b>").Append(E(entry.Name)).Append("</b>").Append(entry.IsQuest ? $" <span class=\"status\">({E(entry.StatusText)})</span>" : "")
                        .Append(entry.Note.Length > 0 ? " — " + E(entry.Note) : "").Append("</p>\n");
            }
            html.Append("</section>\n");
        }

        html.Append("<section class=\"colophon\"><div class=\"fleuron\">❦</div><p>Contada por el DM y los jugadores; reunida por DndAi el ")
            .Append(E(Day(made ?? DateTimeOffset.Now))).Append(".</p>");
        if (fonts is { Count: > 0 })
            html.Append("<p class=\"fonts\">Letras: ").Append(E(string.Join(", ", fonts.Select(f => f.Family).Distinct())))
                .Append(", bajo la licencia SIL Open Font License 1.1.</p>");
        html.Append("<p class=\"print\">Para imprimirlo o guardarlo en PDF: Ctrl+P en el navegador.</p></section>\n");
        html.Append("</body>\n</html>\n");
        return html.ToString();
    }

    private const string Style = """
        @page { size: A4; margin: 20mm 18mm; }
        :root { --ink: #2b1d0e; --red: #8e2a1b; --gold: #a87b22; --muted: #6b5a44; --paper: #f4ead3; --rule: #b9a98c; }
        html { background: #d9cbb0; }
        body { margin: 0; padding: 24px 0; color: var(--ink); font: 17px/1.6 "EB Garamond", "Palatino Linotype", "Book Antiqua", Palatino, Georgia, serif; }
        section { max-width: 720px; margin: 0 auto 24px; padding: 56px 64px; background: var(--paper); box-shadow: 0 2px 14px rgba(40, 25, 10, .28); }
        h1, h2 { font-family: "Cinzel", "Palatino Linotype", Georgia, serif; font-weight: 700; text-align: center; letter-spacing: .06em; }
        h1 { font-size: 44px; line-height: 1.15; margin: 12px 0 10px; color: var(--red); }
        h2 { font-size: 26px; color: var(--red); margin: 0 0 6px; }
        h3 { font-weight: 400; font-style: italic; text-align: center; font-size: 24px; margin: 0 0 4px; }
        .cover { text-align: center; padding-top: 90px; padding-bottom: 90px; }
        .kicker { font-family: "Cinzel", Georgia, serif; letter-spacing: .3em; text-transform: uppercase; font-size: 13px; color: var(--muted); }
        .when, .day { color: var(--muted); font-style: italic; text-align: center; }
        .day { margin-bottom: 26px; }
        .party { margin-top: 18px; font-variant: small-caps; letter-spacing: .08em; font-size: 19px; }
        .frontispiece { display: block; max-width: 100%; max-height: 420px; margin: 28px auto 0; border: 1px solid var(--rule); padding: 4px; background: #fff8e6; }
        .fleuron { text-align: center; color: var(--red); font-size: 26px; margin: 18px 0; }
        .fleuron.end { margin-top: 30px; }
        p { margin: 0 0 .75em; text-align: justify; hyphens: auto; }
        p.opening::first-letter { float: left; font-family: "Cinzel", Georgia, serif; font-weight: 700; font-size: 3.9em; line-height: .82;
          padding: .06em .1em 0 0; color: var(--red); text-shadow: 1px 1px 0 var(--gold); }
        .speaker { color: var(--red); font-variant: small-caps; font-weight: 600; letter-spacing: .03em; }
        .player { font-style: italic; color: #4a3a26; margin-left: 28px; text-align: left; }
        .player .who { font-style: normal; font-variant: small-caps; color: var(--ink); letter-spacing: .03em; }
        .roll { color: var(--muted); font-size: 14px; margin-left: 28px; text-align: left; }
        figure { margin: 24px 0; text-align: center; break-inside: avoid; }
        figure img { max-width: 100%; max-height: 460px; border: 1px solid var(--rule); padding: 4px; background: #fff8e6; }
        figcaption { font-style: italic; color: var(--muted); font-size: 15px; margin-top: 6px; }
        .letter { margin: 24px 30px; padding: 26px 30px; background: #efe2c4; border: 1px solid var(--rule); break-inside: avoid;
          font-family: "IM FELL English", "Palatino Linotype", Georgia, serif; box-shadow: 2px 3px 0 rgba(120, 90, 50, .18); }
        .letter h4 { margin: 0 0 4px; font-style: italic; font-weight: 400; font-size: 23px; }
        .letter .to { color: var(--muted); font-size: 14px; margin-bottom: 10px; }
        .letter img { display: block; max-width: 100%; max-height: 320px; margin: 8px auto 12px; }
        .letter .text { white-space: pre-wrap; font-size: 18px; line-height: 1.55; }
        .cast .member { display: flex; gap: 22px; align-items: flex-start; margin: 26px 0 0; break-inside: avoid; }
        .cast .member img { width: 120px; height: 120px; object-fit: cover; border-radius: 50%; border: 3px solid var(--gold); flex: none; }
        .cast .member h3 { text-align: left; font-style: normal; font-family: "Cinzel", Georgia, serif; font-size: 21px; }
        .cast .what { color: var(--muted); font-style: italic; margin-bottom: 6px; }
        .contents ol { list-style: none; padding: 0; margin: 18px 0 0; }
        .contents li { padding: 6px 0; border-bottom: 1px dotted var(--rule); }
        .contents a { color: var(--red); text-decoration: none; font-variant: small-caps; letter-spacing: .04em; }
        .contents span { float: right; color: var(--muted); font-size: 15px; }
        .journal h3 { text-align: left; font-family: "Cinzel", Georgia, serif; font-style: normal; font-size: 19px; margin-top: 22px; color: var(--red); }
        .journal .status { color: var(--muted); font-style: italic; }
        .empty { text-align: center; font-style: italic; color: var(--muted); }
        .colophon { text-align: center; color: var(--muted); font-size: 15px; }
        .colophon p { text-align: center; }
        @media print {
          html { background: none; }
          body { padding: 0; font-size: 12pt; }
          section { max-width: none; margin: 0; padding: 0; background: none; box-shadow: none; break-after: page; }
          .cover { padding-top: 40mm; }
          .print { display: none; }
          a { color: inherit; }
        }
        """;
}
