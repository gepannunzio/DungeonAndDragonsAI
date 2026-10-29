using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>Which weapons a "any ... weapon" option of the starting equipment lets the player pick from.</summary>
public enum WeaponPick
{
    None,
    Simple,
    SimpleMelee,
    Martial,
    MartialMelee,
}

/// <summary>
/// One option of a starting equipment choice. <c>{arma}</c> in the items stands for the weapon picked. The 2024 options
/// also come with gold pieces.
/// </summary>
public sealed record GearOption(string Label, string Items, WeaponPick Pick = WeaponPick.None, int Gold = 0);

/// <summary>The SRD's starting equipment of a class: choices of two or three options, plus what everyone of the class gets.</summary>
public sealed record ClassGear(IReadOnlyList<IReadOnlyList<GearOption>> Choices, string Fixed);

/// <summary>The SRD 5.1 starting equipment by class, the equipment packs, and the armor class the equipment gives.</summary>
public static class StartingGear
{
    public const string WeaponSlot = "{arma}";

    private const string Explorer = "paquete de explorador (mochila, saco de dormir, utensilios de cocina, yesquero, 10 antorchas, 10 raciones, odre y 15 m de cuerda de cáñamo)";
    private const string Dungeoneer = "paquete de mazmorras (mochila, palanca, martillo, 10 pitones, 10 antorchas, yesquero, 10 raciones, odre y 15 m de cuerda de cáñamo)";
    private const string Diplomat = "paquete de diplomático (cofre, 2 estuches para mapas, ropa fina, tinta, pluma, lámpara, 2 frascos de aceite, 5 hojas de papel, perfume, lacre y jabón)";
    private const string Entertainer = "paquete de artista (mochila, saco de dormir, 2 disfraces, 5 velas, 5 raciones, odre y maquillaje)";
    private const string Priest = "paquete de sacerdote (mochila, manta, 10 velas, yesquero, caja de limosnas, 2 bloques de incienso, incensario, vestiduras, 2 raciones y odre)";
    private const string Burglar = "paquete de ladrón (mochila, 1000 bolitas de metal, 3 m de cordel, campanilla, 5 velas, palanca, martillo, 10 pitones, linterna sorda, 2 frascos de aceite, 5 raciones, yesquero, odre y 15 m de cuerda de cáñamo)";
    private const string Scholar = "paquete de erudito (mochila, libro de saber, tinta, pluma, 10 hojas de pergamino, bolsita de arena y cuchillito)";

    private static GearOption O(string label, string items, WeaponPick pick = WeaponPick.None) => new(label, items, pick);

    private static readonly GearOption ExplorerPack = O("Paquete de explorador", Explorer);
    private static readonly GearOption DungeoneerPack = O("Paquete de mazmorras", Dungeoneer);
    private static readonly GearOption CrossbowAndBolts = O("Ballesta ligera y 20 virotes", "ballesta ligera y 20 virotes");
    private static readonly GearOption AnySimple = O("Un arma simple", WeaponSlot, WeaponPick.Simple);
    private static readonly GearOption ComponentPouch = O("Bolsa de componentes", "bolsa de componentes");
    private static readonly GearOption ArcaneFocus = O("Canalizador arcano", "canalizador arcano (una vara)");

    private static readonly IReadOnlyDictionary<string, ClassGear> ByClass = new Dictionary<string, ClassGear>
    {
        ["barbarian"] = new(
        [
            [O("Gran hacha", "gran hacha"), O("Un arma marcial cuerpo a cuerpo", WeaponSlot, WeaponPick.MartialMelee)],
            [O("Dos hachas de mano", "2 hachas de mano"), AnySimple],
        ], $"{Explorer}, 4 jabalinas"),
        ["bard"] = new(
        [
            [O("Estoque", "estoque"), O("Espada larga", "espada larga"), AnySimple],
            [O("Paquete de diplomático", Diplomat), O("Paquete de artista", Entertainer)],
            [O("Laúd", "laúd"), O("Otro instrumento", "flauta")],
        ], "armadura de cuero, daga"),
        ["cleric"] = new(
        [
            [O("Maza", "maza"), O("Martillo de guerra (si tenés competencia)", "martillo de guerra")],
            [O("Cota de escamas", "cota de escamas"), O("Armadura de cuero", "armadura de cuero"), O("Cota de mallas (si tenés competencia)", "cota de mallas")],
            [CrossbowAndBolts, AnySimple],
            [O("Paquete de sacerdote", Priest), ExplorerPack],
        ], "escudo, símbolo sagrado"),
        ["druid"] = new(
        [
            [O("Escudo de madera", "escudo de madera"), AnySimple],
            [O("Cimitarra", "cimitarra"), O("Un arma simple cuerpo a cuerpo", WeaponSlot, WeaponPick.SimpleMelee)],
        ], $"armadura de cuero, {Explorer}, canalizador druídico"),
        ["fighter"] = new(
        [
            [O("Cota de mallas", "cota de mallas"), O("Armadura de cuero, arco largo y 20 flechas", "armadura de cuero, arco largo y 20 flechas")],
            [O("Un arma marcial y escudo", $"{WeaponSlot}, escudo", WeaponPick.Martial), O("Dos armas marciales", $"2 × {WeaponSlot}", WeaponPick.Martial)],
            [CrossbowAndBolts, O("Dos hachas de mano", "2 hachas de mano")],
            [DungeoneerPack, ExplorerPack],
        ], ""),
        ["monk"] = new(
        [
            [O("Espada corta", "espada corta"), AnySimple],
            [DungeoneerPack, ExplorerPack],
        ], "10 dardos"),
        ["paladin"] = new(
        [
            [O("Un arma marcial y escudo", $"{WeaponSlot}, escudo", WeaponPick.Martial), O("Dos armas marciales", $"2 × {WeaponSlot}", WeaponPick.Martial)],
            [O("Cinco jabalinas", "5 jabalinas"), O("Un arma simple cuerpo a cuerpo", WeaponSlot, WeaponPick.SimpleMelee)],
            [O("Paquete de sacerdote", Priest), ExplorerPack],
        ], "cota de mallas, símbolo sagrado"),
        ["ranger"] = new(
        [
            [O("Cota de escamas", "cota de escamas"), O("Armadura de cuero", "armadura de cuero")],
            [O("Dos espadas cortas", "2 espadas cortas"), O("Dos armas simples cuerpo a cuerpo", $"2 × {WeaponSlot}", WeaponPick.SimpleMelee)],
            [DungeoneerPack, ExplorerPack],
        ], "arco largo y carcaj con 20 flechas"),
        ["rogue"] = new(
        [
            [O("Estoque", "estoque"), O("Espada corta", "espada corta")],
            [O("Arco corto y 20 flechas", "arco corto y carcaj con 20 flechas"), O("Espada corta", "espada corta")],
            [O("Paquete de ladrón", Burglar), DungeoneerPack, ExplorerPack],
        ], "armadura de cuero, 2 dagas, herramientas de ladrón"),
        ["sorcerer"] = new(
        [
            [CrossbowAndBolts, AnySimple],
            [ComponentPouch, ArcaneFocus],
            [DungeoneerPack, ExplorerPack],
        ], "2 dagas"),
        ["warlock"] = new(
        [
            [CrossbowAndBolts, AnySimple],
            [ComponentPouch, ArcaneFocus],
            [O("Paquete de erudito", Scholar), DungeoneerPack],
        ], "armadura de cuero, un arma simple a elección, 2 dagas"),
        ["wizard"] = new(
        [
            [O("Bastón", "bastón"), O("Daga", "daga")],
            [ComponentPouch, ArcaneFocus],
            [O("Paquete de erudito", Scholar), ExplorerPack],
        ], "libro de conjuros"),
    };

    public static ClassGear? ForClass(string classId, RulesEdition edition = RulesEdition.Classic2014) =>
        (edition == RulesEdition.Revised2024 ? Rules2024.ClassGear : ByClass).GetValueOrDefault(classId);

    /// <summary>The weapons an option lets the player pick, trained ones of the class only.</summary>
    public static IReadOnlyList<Weapons.WeaponInfo> WeaponsFor(WeaponPick pick, string classId) => pick switch
    {
        WeaponPick.None => [],
        _ => Weapons.All.Where(w =>
                (pick is WeaponPick.Martial or WeaponPick.MartialMelee) == w.Martial
                && (pick is WeaponPick.Simple or WeaponPick.Martial || !w.Properties.HasFlag(WeaponProperty.Ranged))
                && Weapons.IsClassTrained(classId, w))
            .ToList(),
    };

    /// <summary>The equipment text for the chosen options (weapon slots filled in) and the class's fixed items.</summary>
    public static string Compose(string classId, IReadOnlyList<(GearOption Option, Weapons.WeaponInfo? Weapon)> chosen,
        RulesEdition edition = RulesEdition.Classic2014)
    {
        var parts = chosen.Select(c => c.Option.Items.Replace(WeaponSlot, (c.Weapon ?? WeaponsFor(c.Option.Pick, classId).FirstOrDefault())?.Name.ToLowerInvariant() ?? "un arma"))
            .ToList();
        if (ForClass(classId, edition) is { Fixed.Length: > 0 } gear)
            parts.Add(gear.Fixed);
        var text = string.Join(", ", parts.Where(p => p.Length > 0));
        return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>The gold pieces the chosen options come with (the 2024 packages).</summary>
    public static int Gold(IEnumerable<GearOption> chosen) => chosen.Sum(o => o.Gold);

    public sealed record ArmorInfo(string Name, int BaseClass, int? DexterityCap, string[] Names);

    /// <summary>The SRD armors, by the names a player or Claude may write (Spanish first, then English); each word also matches its plural.</summary>
    public static readonly IReadOnlyList<ArmorInfo> Armors =
    [
        new("Armadura acolchada", 11, null, ["armadura acolchada", "acolchada", "padded armor"]),
        new("Armadura de cuero", 11, null, ["armadura de cuero", "leather armor"]),
        new("Cuero tachonado", 12, null, ["armadura de cuero tachonado", "cuero tachonado", "studded leather"]),
        new("Armadura de pieles", 12, 2, ["armadura de piel", "hide armor"]),
        new("Camisote de mallas", 13, 2, ["camisote de malla", "camisa de malla", "chain shirt"]),
        new("Cota de escamas", 14, 2, ["cota de escama", "armadura de escama", "scale mail"]),
        new("Coraza", 14, 2, ["coraza", "peto", "breastplate"]),
        new("Semiplacas", 15, 2, ["semiplaca", "media armadura", "half plate"]),
        new("Cota de anillas", 14, 0, ["cota de anilla", "ring mail"]),
        new("Cota de mallas", 16, 0, ["cota de malla", "chain mail"]),
        new("Armadura de bandas", 17, 0, ["armadura de banda", "cota de banda", "splint armor", "splint mail"]),
        new("Armadura de placas", 18, 0, ["armadura de placa", "armadura completa", "placa completa", "plate armor", "plate mail"]),
    ];

    private static Regex Words(string name) =>
        new(@"\b" + string.Join(@"\s+", Weapons.Normalize(name).Split(' ').Select(word => Regex.Escape(word) + "(?:e?s)?")) + @"\b", RegexOptions.CultureInvariant);

    private static readonly (ArmorInfo Armor, Regex Pattern)[] ArmorPatterns = Armors
        .SelectMany(a => a.Names.Select(n => (Armor: a, Name: n)))
        .OrderByDescending(x => x.Name.Length)
        .Select(x => (x.Armor, Words(x.Name)))
        .ToArray();

    private static readonly Regex ShieldPattern = new(@"\b(escudo|shield)\b(?!\s+de\s+armas)", RegexOptions.CultureInvariant);

    /// <summary>The best armor named in the equipment, if any, and whether it has a shield.</summary>
    public static (ArmorInfo? Armor, bool Shield) FindArmor(string? equipment)
    {
        var text = new StringBuilder(Weapons.Normalize(equipment ?? ""));
        ArmorInfo? best = null;
        foreach (var (armor, pattern) in ArmorPatterns)
        {
            foreach (Match match in pattern.Matches(text.ToString()))
            {
                if (best is null || armor.BaseClass > best.BaseClass)
                    best = armor;
                for (var i = match.Index; i < match.Index + match.Length; i++)
                    text[i] = '_';
            }
        }
        return (best, ShieldPattern.IsMatch(text.ToString()));
    }

    /// <summary>
    /// The armor class the equipment gives, with how it adds up ("Cota de mallas 16 + escudo 2"): worn armor and Dexterity up to
    /// its cap, or the class's unarmored defense (barbarian, monk, the SRD's draconic sorcerer), plus a shield.
    /// </summary>
    public static (int ArmorClass, string Explanation) ArmorClass(string classId, string? subclass, int level, AbilityScores abilities, string? equipment,
        RulesEdition edition = RulesEdition.Classic2014)
    {
        var dex = abilities.ModifierOf(Ability.Dexterity);
        var (armor, shield) = FindArmor(equipment);
        static string Signed(int n) => n >= 0 ? $"+ {n}" : $"− {-n}";
        int total;
        string why;
        if (armor is not null)
        {
            // Heavy armor (cap 0) ignores Dexterity, even a penalty.
            var bonus = armor.DexterityCap switch { 0 => 0, { } cap => Math.Min(cap, dex), null => dex };
            total = armor.BaseClass + bonus;
            why = $"{armor.Name} {armor.BaseClass}" + (armor.DexterityCap == 0 ? "" : $" {Signed(bonus)} DES");
        }
        else if (classId == "barbarian")
        {
            total = 10 + dex + abilities.ModifierOf(Ability.Constitution);
            why = $"Defensa sin armadura 10 {Signed(dex)} DES {Signed(abilities.ModifierOf(Ability.Constitution))} CON";
        }
        else if (classId == "monk" && !shield)
        {
            total = 10 + dex + abilities.ModifierOf(Ability.Wisdom);
            why = $"Defensa sin armadura 10 {Signed(dex)} DES {Signed(abilities.ModifierOf(Ability.Wisdom))} SAB";
        }
        else if (classId == "sorcerer" && edition == RulesEdition.Revised2024 && ClassProgression.IsSrdSubclass(classId, subclass, edition) && level >= 3)
        {
            var cha = abilities.ModifierOf(Ability.Charisma);
            total = 10 + dex + cha;
            why = $"Resiliencia dracónica 10 {Signed(dex)} DES {Signed(cha)} CAR";
        }
        else if (classId == "sorcerer" && edition == RulesEdition.Classic2014 && ClassProgression.IsSrdSubclass(classId, subclass) && level >= 1)
        {
            total = 13 + dex;
            why = $"Resistencia dracónica 13 {Signed(dex)} DES";
        }
        else
        {
            total = 10 + dex;
            why = $"Sin armadura 10 {Signed(dex)} DES";
        }
        if (shield)
        {
            total += 2;
            why += " + escudo 2";
        }
        return (total, why);
    }
}
