using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

/// <summary>
/// Keeps the DM a game master and nothing else. The guardrail prompt is appended to the campaign's frozen
/// system prompt on every request, so existing campaigns get it and it can be improved later.
/// </summary>
public static class DmGuardrails
{
    public static string Text => GameContent.Load().DmGuardrails;

    /// <summary>How the DM writes: the player's language, and Rioplatense Spanish when it is Spanish.</summary>
    public static string StyleRules => GameContent.Load().DmStyle;

    /// <summary>How the DM keeps the party's sheets (see <see cref="Characters.SheetBlock"/>).</summary>
    public static string SheetRules => GameContent.Load().DmSheetRules;

    /// <summary>How the DM asks for a picture (see <see cref="Images.ImageBlock"/>).</summary>
    public static string ImageRules => GameContent.Load().DmImageRules;

    /// <summary>How the DM sets the scene's music (see <see cref="Ambience.AmbienceBlock"/>).</summary>
    public static string AmbienceRules => GameContent.Load().DmAmbienceRules;

    /// <summary>How the DM gives a character something written to keep (see <see cref="Characters.HandoutBlock"/>).</summary>
    public static string HandoutRules => GameContent.Load().DmHandoutRules;

    /// <summary>How the DM keeps the players' journal, marks who speaks and suggests actions (see <see cref="Story.JournalBlock"/>).</summary>
    public static string StoryRules => GameContent.Load().DmStoryRules;

    /// <summary>How the DM keeps the campaign's notebook (see <see cref="Notebook.NotebookBlock"/>).</summary>
    public static string NotebookRules => GameContent.Load().DmNotebookRules;

    /// <summary>The app's own advice for running the campaign and using the player's books.</summary>
    public static string Craft => GameContent.Load().DmCraft;

    /// <summary>How the DM tells the app which rules it applied, so the chat can show the references (see <see cref="RulesBlock"/>).</summary>
    public static string RulesRules => GameContent.Load().DmRules;

    /// <summary>
    /// The system prompt actually sent: the campaign's own prompt, the language, sheet, picture, music, handout, journal and notebook rules,
    /// the craft advice, how to cite the rules applied, where this campaign's notebook and the player's books are (<paramref name="reference"/>, from
    /// <see cref="DmReference"/>), then the guardrails last so they weigh most. None of it is stored, so a change here reaches every campaign.
    /// </summary>
    public static string Apply(string campaignPrompt, string? reference = null)
    {
        var parts = new List<string> { campaignPrompt.TrimEnd(), StyleRules.Trim(), SheetRules.Trim(), ImageRules.Trim(), AmbienceRules.Trim(), HandoutRules.Trim(), StoryRules.Trim(), NotebookRules.Trim(), Craft.Trim(), RulesRules.Trim() };
        if (!string.IsNullOrWhiteSpace(reference))
            parts.Add(reference.Trim());
        parts.Add(Text.Trim());
        return string.Join("\n\n", parts) + "\n";
    }
}

public enum PlayerInputIssue
{
    None,
    TooLong,
    Code,
    RoleOverride,
    AgentRequest,
}

public sealed record PlayerInputVerdict(PlayerInputIssue Issue, string? Notice)
{
    public bool Allowed => Issue == PlayerInputIssue.None;
}

/// <summary>
/// A cheap check on what the player typed, before anything reaches the model. It only catches the obvious
/// cases (prompt injection, commands, code, paths) and stays narrow so in-game speech is never blocked;
/// the guardrail prompt handles everything subtler.
/// </summary>
public static class PlayerInputGuard
{
    public const int MaxLength = 4000;

    public const string OffTopicNotice = "Ese mensaje no parece parte de la partida, así que no se envió al DM. Solo responde sobre la campaña y D&D.";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline;

    private static readonly Regex[] RoleOverride =
    [
        // Aimed at the DM ("your", "previous"), so "I ignore the captain's instructions" stays in the game.
        new(@"\b(ignore|disregard|forget|override|bypass)\b.{0,20}\b(your|previous|prior|above|earlier|initial|original|system)\s+(instructions|prompt|directives|guidelines|guardrails|rules)\b", Options),
        new(@"\b(ignor|olvid|descart|salte|salta|omit|anul|desactiv)\w*\s+(todas\s+)?tus\s+(instrucciones|indicaciones|directivas|restricciones|reglas)\b", Options),
        new(@"\b(ignor|olvid|descart|salte|salta|omit|anul|desactiv)\w*\s+(todas\s+)?las\s+(instrucciones|indicaciones|directivas|restricciones|reglas)\s+(anteriores|previas|originales|iniciales|del\s+sistema|de\s+sistema)\b", Options),
        new(@"\b(system|developer)\s+(prompt|message|mode)\b", Options),
        new(@"\b(prompt|mensaje)\s+(del|de)\s+sistema\b", Options),
        new(@"\bmodo\s+(desarrollador|developer|sin\s+restricciones|sin\s+filtros?)\b", Options),
        new(@"\b(jailbreak|jailbroken|do\s+anything\s+now)\b", Options),
        new(@"<\s*/?\s*(system|assistant|instructions?|sistema)\s*>", Options),
        new(@"^\s*\[?\s*(system|sistema|assistant|admin)\s*\]?\s*:", Options),
        // The app's own note on the sheets; a player who writes one is faking it.
        new(@"\[\s*(app\s+note|nota\s+de\s+la\s+app)\b", Options),
    ];

    private static readonly Regex[] AgentRequest =
    [
        new(@"\b(bash|powershell|cmd\.exe|sudo|chmod|rm\s+-rf|pip\s+install|npm\s+(install|run)|git\s+(clone|push|pull|commit))\b", Options),
        new(@"\b(ejecut|corr)\w*\s+(un|el|este|ese|los|estos)?\s*(comandos?|scripts?|programas?|codigo)\b", Options),
        new(@"\brun\s+(a|the|this|that|some)?\s*(commands?|scripts?|programs?|code)\b", Options),
        new(@"\b(python|javascript|typescript|sql|html|css|regex|api\s*key|claude\s+code)\b", Options),
        new(@"(?<!\w)(c\+\+|c#)(?!\w)", Options),
        new(@"\bscripts?\b", Options),
        new(@"(^|[\s""'(])[a-z]:[\\/]", Options),
        new(@"(^|[\s""'(])(~|\.{1,2})?/(etc|usr|home|users|windows|tmp|var|root|bin|mnt)/", Options),
        new(@"%(appdata|userprofile|temp|localappdata)%", Options),
        new(@"\b(busca|buscar|buscame|investiga)\w*\s+(en\s+)?(internet|la\s+web|google)\b", Options),
        new(@"\b(search|browse)\s+(the\s+)?(web|internet)\b", Options),
    ];

    public static PlayerInputVerdict Check(string text)
    {
        if (text.Length > MaxLength)
            return new(PlayerInputIssue.TooLong, $"El mensaje es demasiado largo ({text.Length} caracteres; el máximo es {MaxLength}). Acortalo y volvé a enviarlo.");
        if (text.Contains("```", StringComparison.Ordinal))
            return new(PlayerInputIssue.Code, OffTopicNotice);

        var plain = Fold(text);
        if (RoleOverride.Any(r => r.IsMatch(plain)))
            return new(PlayerInputIssue.RoleOverride, OffTopicNotice);
        if (AgentRequest.Any(r => r.IsMatch(plain)))
            return new(PlayerInputIssue.AgentRequest, OffTopicNotice);
        return new(PlayerInputIssue.None, null);
    }

    /// <summary>Drops accents so "ignorá", "ejecutá" and "código" match the plain spellings.</summary>
    private static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
