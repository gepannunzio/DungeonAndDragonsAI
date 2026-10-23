using System.Text.RegularExpressions;

namespace DndAi.Core.Speech;

/// <summary>
/// Spells out what a voice would read badly: dice ("2d6+3"), game abbreviations ("CA 15", "12 PG", "50 po") and numbers,
/// in Spanish words. The chat keeps the original text; this is only what gets spoken.
/// </summary>
public static partial class SpokenText
{
    [GeneratedRegex(@"(?<![\p{L}\d])(\d*)[dD](\d+)(?:\s*([+\-−])\s*(\d+))?(?![\p{L}\d])")]
    private static partial Regex Dice();

    [GeneratedRegex(@"(\d+)\s*(po|pp|pc|pe|pl)(?![\p{L}\d])")]
    private static partial Regex Coins();

    [GeneratedRegex(@"(?<![\p{L}\d])(CA|PG|PX|CD|DC|PNJ|NPC)(?![\p{L}\d])")]
    private static partial Regex Abbreviation();

    [GeneratedRegex(@"(?<![\p{L}\d.,])([+\-−])(\d+)")]
    private static partial Regex Signed();

    [GeneratedRegex(@"(?<![\d.])(\d{1,3}(?:\.\d{3})+)(?![\d.]*\d)")]
    private static partial Regex Thousands();

    [GeneratedRegex(@"(\d+)\s*%")]
    private static partial Regex Percent();

    [GeneratedRegex(@"(?<![\p{L}\d.,])(\d{1,9})(?![\d,.]\d)(\s*)(?=(\p{L}+)?)")]
    private static partial Regex Number();

    private static readonly HashSet<string> NotNouns = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "al", "ante", "con", "contra", "de", "del", "en", "entre", "hasta", "para", "por", "sobre", "y", "e", "o", "u", "más", "menos",
    };

    private static readonly Dictionary<string, string> Abbreviations = new()
    {
        ["CA"] = "clase de armadura",
        ["PG"] = "puntos de golpe",
        ["PX"] = "puntos de experiencia",
        ["CD"] = "clase de dificultad",
        ["DC"] = "clase de dificultad",
        ["PNJ"] = "personaje no jugador",
        ["NPC"] = "personaje no jugador",
    };

    private static readonly Dictionary<string, string> CoinNames = new()
    {
        ["po"] = "monedas de oro",
        ["pp"] = "monedas de plata",
        ["pc"] = "monedas de cobre",
        ["pe"] = "monedas de electro",
        ["pl"] = "monedas de platino",
    };

    public static string Spanish(string text)
    {
        text = text.Replace("\r\n", "\n");
        text = Dice().Replace(text, m =>
        {
            var count = m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value);
            var spoken = count == 1 ? "un dado" : $"{count} dados";
            spoken += " de " + m.Groups[2].Value;
            if (m.Groups[3].Success)
                spoken += (m.Groups[3].Value == "+" ? " más " : " menos ") + m.Groups[4].Value;
            return spoken;
        });
        text = Coins().Replace(text, m => $"{m.Groups[1].Value} {CoinNames[m.Groups[2].Value]}");
        text = Abbreviation().Replace(text, m => Abbreviations[m.Value]);
        text = Percent().Replace(text, m => m.Groups[1].Value + " por ciento");
        text = Signed().Replace(text, m => (m.Groups[1].Value == "+" ? "más " : "menos ") + m.Groups[2].Value);
        text = Thousands().Replace(text, m => m.Value.Replace(".", ""));
        return Number().Replace(text, m =>
        {
            // "1 flecha" is "un"; the number alone, or before "de" or "a", is "uno".
            var beforeWord = m.Groups[3].Success && !NotNouns.Contains(m.Groups[3].Value);
            return Words(long.Parse(m.Groups[1].Value), beforeWord) + m.Groups[2].Value;
        });
    }

    private static readonly string[] Small =
    [
        "cero", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez",
        "once", "doce", "trece", "catorce", "quince", "dieciséis", "diecisiete", "dieciocho", "diecinueve", "veinte",
        "veintiuno", "veintidós", "veintitrés", "veinticuatro", "veinticinco", "veintiséis", "veintisiete", "veintiocho", "veintinueve",
    ];

    private static readonly string[] Tens = ["", "", "", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];

    private static readonly string[] Hundreds =
        ["", "ciento", "doscientos", "trescientos", "cuatrocientos", "quinientos", "seiscientos", "setecientos", "ochocientos", "novecientos"];

    /// <summary>A whole number in Spanish words, up to the hundreds of millions.</summary>
    /// <param name="apocope">True before a noun: "un", "veintiún", "treinta y un".</param>
    public static string Words(long n, bool apocope = false)
    {
        if (n == 0)
            return "cero";
        var parts = new List<string>();
        var millions = n / 1_000_000;
        var thousands = n / 1000 % 1000;
        var rest = n % 1000;
        if (millions > 0)
            parts.Add(millions == 1 ? "un millón" : Below1000(millions, true) + " millones");
        if (thousands > 0)
            parts.Add(thousands == 1 ? "mil" : Below1000(thousands, true) + " mil");
        if (rest > 0)
            parts.Add(Below1000(rest, apocope));
        return string.Join(" ", parts);
    }

    private static string Below1000(long n, bool apocope)
    {
        if (n == 100)
            return "cien";
        var hundreds = Hundreds[n / 100];
        var below = n % 100;
        if (below == 0)
            return hundreds;
        string words;
        if (below < 30)
            words = Small[below];
        else
            words = Tens[below / 10] + (below % 10 > 0 ? " y " + Small[below % 10] : "");
        if (apocope && below % 10 == 1 && below != 11)
            words = below == 21 ? "veintiún" : words[..^1];
        return hundreds.Length > 0 ? hundreds + " " + words : words;
    }
}
