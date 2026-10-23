using System.Text.RegularExpressions;

namespace DndAi.Core.Combat;

/// <summary>
/// Spots a DM reply that asks the player to roll ("Tirá d20 + 5", "roll a Dexterity save: d20+2"),
/// for campaigns whose DM does not send <c>awaiting_roll</c>. The DM's own rolls in brackets do not count.
/// </summary>
public static partial class RollRequest
{
    [GeneratedRegex(@"\b(tir[aá]|tirame|tiren|tirad|lanz[aá]|hac[eé] una tirada|roll|make a)\b[^.\n?!]{0,80}?(\bd\d+|\binicia?tiva|\binitiative|\bsalvaci[oó]n|\bsaving throw|\bprueba|\bcheck|\bdaño|\bdamage|\bataque|\battack)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ask();

    [GeneratedRegex(@"\[[^\]]*\]|`[^`]*=[^`]*`")]
    private static partial Regex OwnRolls();

    public static bool IsAsking(string narration) => Ask().IsMatch(OwnRolls().Replace(narration, ""));
}
