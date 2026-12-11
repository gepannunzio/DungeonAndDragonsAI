using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Characters;

/// <summary>
/// What one DM reply changes on a party member's sheet. Every value is the new total; a null leaves it as it was.
/// Items are the exception: they are added to or taken from the equipment text.
/// </summary>
public sealed partial record SheetChange(string Name)
{
    public int? HitPoints { get; init; }

    public int? TemporaryHitPoints { get; init; }

    public int? HitDiceUsed { get; init; }

    public int? DeathSaveSuccesses { get; init; }

    public int? DeathSaveFailures { get; init; }

    public bool? Inspiration { get; init; }

    /// <summary>
    /// Spell slots spent since the last rest, for the spell levels it names (the others keep theirs); 0 for every level is a
    /// long rest. <see cref="SpellSlots.PactKey"/> names a warlock's pact slots.
    /// </summary>
    public IReadOnlyDictionary<int, int>? SpellSlotsUsed { get; init; }

    public int? Experience { get; init; }

    public int? Copper { get; init; }

    public int? Silver { get; init; }

    public int? Electrum { get; init; }

    public int? Gold { get; init; }

    public int? Platinum { get; init; }

    public IReadOnlyList<string> AddItems { get; init; } = [];

    public IReadOnlyList<string> RemoveItems { get; init; } = [];

    /// <summary>Magic items the DM gives: an SRD item by name (English or Spanish) comes with its kind, rarity and text.</summary>
    public IReadOnlyList<MagicItem> AddMagicItems { get; init; } = [];

    /// <summary>Magic items taken away, by name (the sheet's Spanish one, or the SRD's English one).</summary>
    public IReadOnlyList<string> RemoveMagicItems { get; init; } = [];

    /// <summary>Items the character attunes to (only items that need it, three at most) or stops being attuned to.</summary>
    public IReadOnlyList<string> Attune { get; init; } = [];

    public IReadOnlyList<string> Unattune { get; init; } = [];

    /// <summary>A magic weapon's bonus on the attacks table (0 takes it off).</summary>
    public IReadOnlyList<WeaponBonus> WeaponBonuses { get; init; } = [];

    /// <summary>The DM grants a level (a milestone): the player levels up in the app, which applies it and tells the DM.</summary>
    public bool LevelUp { get; init; }

    public const int MaxWhy = 120;

    /// <summary>
    /// What caused it, in a few words ("mordida del lobo", "vendió la gema"), for the sheet's history: the DM's block says it,
    /// and at a table a person runs the DM or the player who asks for the change may write it.
    /// </summary>
    public string? Why { get; init; }

    /// <summary>The reason as the history shows it: one line, cut to <see cref="MaxWhy"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string WhyText => Why is { } why ? Cut(why.Replace('\n', ' '), MaxWhy) : "";

    // The rest of the sheet, changed by hand at a table a person runs (the DM's sheet block never sends these).

    public const int MaxText = 4000;
    public const int MaxShortText = 80;

    public int? Level { get; init; }

    /// <summary>A race or species id the app knows; another is ignored.</summary>
    public string? Race { get; init; }

    /// <summary>A class id the app knows; another is ignored.</summary>
    public string? Class { get; init; }

    public string? Subclass { get; init; }

    public string? Background { get; init; }

    public string? Alignment { get; init; }

    public AbilityScores? Abilities { get; init; }

    public int? MaxHitPoints { get; init; }

    public int? ArmorClass { get; init; }

    public int? Speed { get; init; }

    /// <summary>The whole list of skill ids the character is proficient in.</summary>
    public IReadOnlyList<string>? SkillProficiencies { get; init; }

    /// <summary>The whole list of skill ids with expertise (only proficient ones count).</summary>
    public IReadOnlyList<string>? Expertise { get; init; }

    /// <summary>Armor, weapons, tools and languages, one per line.</summary>
    public string? Proficiencies { get; init; }

    /// <summary>The whole list of spells (SRD English names, or the name as written).</summary>
    public IReadOnlyList<string>? Spells { get; init; }

    /// <summary>The whole equipment text; items to add or take out apply after it.</summary>
    public string? Equipment { get; init; }

    public string? Features { get; init; }

    public string? PersonalityTraits { get; init; }

    public string? Ideals { get; init; }

    public string? Bonds { get; init; }

    public string? Flaws { get; init; }

    public string? Backstory { get; init; }

    /// <summary>The whole list of magic items, when it changed.</summary>
    public IReadOnlyList<MagicItem>? MagicItems { get; init; }

    /// <summary>The whole list of hand-made changes to the attacks table, when it changed.</summary>
    public IReadOnlyList<AttackEdit>? AttackEdits { get; init; }

    /// <summary>Every text this change carries, for the input guard.</summary>
    public IEnumerable<string> Texts() =>
        new[] { Race, Class, Subclass, Background, Alignment, Equipment, Features, Proficiencies, PersonalityTraits, Ideals, Bonds, Flaws, Backstory, Why }
            .OfType<string>().Concat(SkillProficiencies ?? []).Concat(Expertise ?? []).Concat(Spells ?? []).Concat(AddItems).Concat(RemoveItems)
            .Concat((MagicItems ?? []).SelectMany(i => new[] { i.Name, i.Kind, i.Rarity, i.Description }))
            .Concat((AttackEdits ?? []).SelectMany(e => new[] { e.Of, e.Name, e.Damage, e.DamageType, e.Notes }).OfType<string>());

    private static string Cut(string text, int max)
    {
        var t = text.Replace("\r\n", "\n").Trim();
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>The character after this change, kept inside what the rules allow (no more hit points than the maximum, three death saves...).</summary>
    public Character ApplyTo(Character character)
    {
        character = ApplyFields(character);
        var hp = HitPoints is { } h ? Math.Clamp(h, 0, character.MaxHitPoints) : character.HitPoints;
        // Death saves only count at 0 hit points; regaining any brings a dying character back and they start over.
        var revived = hp > 0;
        var coins = character.Coins;
        var equipment = Equipment is { } all ? Cut(all, MaxText) : character.Equipment;
        foreach (var item in RemoveItems)
            equipment = Items.Remove(equipment, item);
        foreach (var item in AddItems)
            equipment = Items.Add(equipment, item);
        var magic = MagicItemsAfter(character.MagicItems);
        var attacks = WeaponBonuses.Count == 0 ? character.AttackEdits : CleanEdits(WithBonuses(character, character.AttackEdits));
        return character with
        {
            MagicItems = magic,
            AttackEdits = attacks,
            SpellSlotsUsed = SpellSlotsUsed is { Count: > 0 } slots ? SpellSlots.WithUsed(character, slots) : character.SpellSlotsUsed,
            CurrentHitPoints = hp == character.MaxHitPoints ? null : hp,
            TemporaryHitPoints = Math.Max(0, TemporaryHitPoints ?? character.TemporaryHitPoints),
            HitDiceUsed = Math.Clamp(HitDiceUsed ?? character.HitDiceUsed, 0, character.Level),
            DeathSaveSuccesses = revived ? 0 : Math.Clamp(DeathSaveSuccesses ?? character.DeathSaveSuccesses, 0, 3),
            DeathSaveFailures = revived ? 0 : Math.Clamp(DeathSaveFailures ?? character.DeathSaveFailures, 0, 3),
            Inspiration = Inspiration ?? character.Inspiration,
            Experience = Math.Max(0, Experience ?? character.Experience),
            Coins = new Coins(
                Math.Max(0, Copper ?? coins.Copper),
                Math.Max(0, Silver ?? coins.Silver),
                Math.Max(0, Electrum ?? coins.Electrum),
                Math.Max(0, Gold ?? coins.Gold),
                Math.Max(0, Platinum ?? coins.Platinum)),
            Equipment = equipment,
        };
    }

    /// <summary>The rest of the sheet: what the app knows stays inside the rules' ranges; unknown races or classes are ignored.</summary>
    private Character ApplyFields(Character c)
    {
        static int Clamp(int? value, int was, int min, int max) => value is { } v ? Math.Clamp(v, min, max) : was;
        var maxHp = Clamp(MaxHitPoints, c.MaxHitPoints, 1, 999);
        // A character at full health stays at full health with a new maximum.
        int? current = c.CurrentHitPoints is { } now ? Math.Min(now, maxHp) : null;
        var abilities = Abilities is { } a
            ? new AbilityScores(Math.Clamp(a.Strength, 1, 30), Math.Clamp(a.Dexterity, 1, 30), Math.Clamp(a.Constitution, 1, 30),
                Math.Clamp(a.Intelligence, 1, 30), Math.Clamp(a.Wisdom, 1, 30), Math.Clamp(a.Charisma, 1, 30))
            : c.Abilities;
        return c with
        {
            Level = Clamp(Level, c.Level, 1, 20),
            Race = Race is { } race && Srd5e.RaceById(race) is not null ? race : c.Race,
            Class = Class is { } cls && Srd5e.ClassById(cls) is not null ? cls : c.Class,
            Subclass = Subclass is { } sub ? Cut(sub, MaxShortText) : c.Subclass,
            Background = Background is { } bg ? Cut(bg, MaxShortText) : c.Background,
            Alignment = Alignment is { } al ? Cut(al, MaxShortText) : c.Alignment,
            Abilities = abilities,
            MaxHitPoints = maxHp,
            CurrentHitPoints = current,
            ArmorClass = Clamp(ArmorClass, c.ArmorClass, 0, 40),
            Speed = Clamp(Speed, c.Speed, 0, 200),
            SkillProficiencies = SkillProficiencies is { } skills
                ? skills.Where(id => Srd5e.SkillById(id) is not null).Distinct().ToList()
                : c.SkillProficiencies,
            Expertise = Expertise is { } expert
                ? expert.Where(id => Srd5e.SkillById(id) is not null).Distinct().Take(Srd5e.Skills.Count).ToList()
                : c.Expertise,
            Proficiencies = Proficiencies is { } prof ? Cut(prof, MaxText) : c.Proficiencies,
            Spells = Spells is { } spells
                ? spells.Select(n => Cut(n, MaxShortText)).Where(n => n.Length > 0).Select(n => SrdSpells.Find(n)?.Name ?? n)
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList()
                : c.Spells,
            Features = Features is { } f ? Cut(f, MaxText) : c.Features,
            PersonalityTraits = PersonalityTraits is { } p ? Cut(p, MaxText) : c.PersonalityTraits,
            Ideals = Ideals is { } i ? Cut(i, MaxText) : c.Ideals,
            Bonds = Bonds is { } b ? Cut(b, MaxText) : c.Bonds,
            Flaws = Flaws is { } fl ? Cut(fl, MaxText) : c.Flaws,
            Backstory = Backstory is { } story ? Cut(story, MaxText) : c.Backstory,
            MagicItems = MagicItems is { } items ? CleanItems(items) : c.MagicItems,
            AttackEdits = AttackEdits is { } edits ? CleanEdits(edits) : c.AttackEdits,
        };
    }

    /// <summary>The magic items after the DM's additions, removals and attunements (unchanged when the block has none).</summary>
    private IReadOnlyList<MagicItem> MagicItemsAfter(IReadOnlyList<MagicItem> items)
    {
        if (AddMagicItems.Count == 0 && RemoveMagicItems.Count == 0 && Attune.Count == 0 && Unattune.Count == 0)
            return items;
        var list = items.ToList();
        foreach (var name in RemoveMagicItems)
        {
            var index = list.FindIndex(i => Characters.MagicItems.SameItem(i.Name, name));
            if (index >= 0)
                list.RemoveAt(index);
        }
        list.AddRange(AddMagicItems);
        foreach (var name in Unattune)
            list = list.Select(i => Characters.MagicItems.SameItem(i.Name, name) ? i with { Attuned = false } : i).ToList();
        foreach (var name in Attune)
        {
            var index = list.FindIndex(i => Characters.MagicItems.SameItem(i.Name, name) && i.RequiresAttunement && !i.Attuned);
            if (index >= 0 && list.Count(i => i.Attuned) < MagicItem.MaxAttuned)
                list[index] = list[index] with { Attuned = true };
        }
        // Items given most recently first lose their attunement when a block asks for more than three.
        return CleanItems(list);
    }

    /// <summary>
    /// The attacks table with the DM's magic weapons: a weapon the sheet has gets its row's bonus; one it lacks gets a row of
    /// its own, named as the DM wrote it.
    /// </summary>
    private IReadOnlyList<AttackEdit> WithBonuses(Character character, IReadOnlyList<AttackEdit> edits)
    {
        var list = edits.ToList();
        var rows = Weapons.WeaponAttacks(character).Select(a => a.Name).ToList();
        foreach (var bonus in WeaponBonuses)
        {
            var amount = Math.Clamp(bonus.Bonus, 0, 3);
            // The row the weapon names: "Longsword", "espada larga" and "Espada larga +1" all mean the sheet's "Espada larga".
            var row = rows.FirstOrDefault(r => Weapons.Normalize(r) == Weapons.Normalize(bonus.Weapon.Trim()))
                ?? (Weapons.FindIn(bonus.Weapon) is [var known] ? rows.FirstOrDefault(r => r == known.Name) : null);
            var index = list.FindIndex(e => row is not null
                ? e.Of is { } of && string.Equals(of.Trim(), row, StringComparison.OrdinalIgnoreCase)
                : e.Of is null && Weapons.Normalize(e.Name) == Weapons.Normalize((bonus.Name ?? bonus.Weapon).Trim()));
            if (index >= 0)
                // Without its bonus, a row the DM named for the magic ("Espada larga +1") goes back to the weapon's own name.
                list[index] = list[index] with
                {
                    MagicBonus = amount,
                    Name = bonus.Name is { Length: > 0 } named ? named : amount == 0 && list[index].Of is { } of ? of : list[index].Name,
                };
            else if (amount > 0)
                list.Add(new AttackEdit { Of = row, Name = bonus.Name ?? row ?? bonus.Weapon, MagicBonus = amount });
        }
        // A row that only carried a bonus the DM took off goes back to following the sheet.
        return list.Where(e => e.Of is not { } of || e.MagicBonus != 0 || (e.Name.Trim().Length > 0 && Weapons.Normalize(e.Name.Trim()) != Weapons.Normalize(of.Trim()))
            || e.AttackBonus is not null || e.Damage is not null || e.DamageType is not null || e.Notes is not null || e.Hidden).ToList();
    }

    /// <summary>Named items only, inside the length limits, known rarities, attuned only when it needs it and to three at most.</summary>
    private static List<MagicItem> CleanItems(IReadOnlyList<MagicItem> items)
    {
        var attuned = 0;
        return items.Where(i => i is not null && Cut(i.Name ?? "", MagicItem.MaxName).Length > 0).Take(30).Select(i =>
        {
            var attune = i.RequiresAttunement && i.Attuned && attuned < MagicItem.MaxAttuned;
            if (attune)
                attuned++;
            return new MagicItem
            {
                Name = Cut(i.Name, MagicItem.MaxName),
                Kind = Cut(i.Kind ?? "", MaxShortText),
                Rarity = Characters.MagicItems.Rarities.Any(r => r.Id == i.Rarity) ? i.Rarity : "",
                RequiresAttunement = i.RequiresAttunement,
                Attuned = attune,
                Description = Cut(i.Description ?? "", MagicItem.MaxDescription),
            };
        }).ToList();
    }

    /// <summary>Named rows inside sane numbers; a damage the dice roller cannot read follows the sheet.</summary>
    private static List<AttackEdit> CleanEdits(IReadOnlyList<AttackEdit> edits) =>
        edits.Where(e => e is not null && (Cut(e.Name ?? "", MaxShortText).Length > 0 || e.Hidden)).Take(AttackEdit.MaxEdits).Select(e => new AttackEdit
        {
            Of = e.Of is { } of && Cut(of, MaxShortText) is { Length: > 0 } o ? o : null,
            Name = Cut(e.Name ?? "", MaxShortText),
            MagicBonus = Math.Clamp(e.MagicBonus, -5, 10),
            AttackBonus = e.AttackBonus is { } a ? Math.Clamp(a, -10, 30) : null,
            Damage = e.Damage is { } d && Dice.DiceExpression.TryParse(d, out var dice) && dice.KeepHighest is null && dice.Count <= 20 ? ViewModels.CharacterSheetViewModel.Written(dice) : null,
            DamageType = e.DamageType is { } t ? Cut(t, 40) : null,
            Notes = e.Notes is { } n ? Cut(n, MaxShortText) : null,
            Hidden = e.Hidden,
        }).Where(e => e.Of is not null || !e.Hidden).ToList();

    /// <summary>What changed, for the table's log: "PV 12 → 8 · PX 300 → 450 · + Cuerda · − Antorcha". Empty when nothing did.</summary>
    public static string Describe(Character before, Character after)
    {
        static string Quoted(string text) => text.Trim().Length == 0 ? "—" : $"«{text.Trim()}»";
        var parts = new List<string>();
        void Compare<T>(string label, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
                parts.Add($"{label} {a} → {b}");
        }
        // Hit points, experience and coins say by how much too: "PV 12 → 8 (−4)".
        void Count(string label, int a, int b)
        {
            if (a != b)
                parts.Add($"{label} {a} → {b} ({(b > a ? "+" : "−")}{Math.Abs(b - a)})");
        }
        Compare("nivel", before.Level, after.Level);
        if (before.Race != after.Race)
            parts.Add($"raza {Srd5e.RaceName(before.Race)} → {Srd5e.RaceName(after.Race)}");
        if (before.Class != after.Class)
            parts.Add($"clase {Srd5e.ClassName(before.Class)} → {Srd5e.ClassName(after.Class)}");
        Compare("subclase", Quoted(before.Subclass), Quoted(after.Subclass));
        Compare("trasfondo", Quoted(before.Background), Quoted(after.Background));
        Compare("alineamiento", Quoted(before.Alignment), Quoted(after.Alignment));
        string[] shorts = ["FUE", "DES", "CON", "INT", "SAB", "CAR"];
        for (var i = 0; i < 6; i++)
            Compare(shorts[i], before.Abilities[(Ability)i], after.Abilities[(Ability)i]);
        Compare("PV máximos", before.MaxHitPoints, after.MaxHitPoints);
        Compare("CA", before.ArmorClass, after.ArmorClass);
        Compare("velocidad", before.Speed, after.Speed);
        parts.AddRange(after.SkillProficiencies.Except(before.SkillProficiencies).Select(id => "+ competencia en " + (Srd5e.SkillById(id)?.Name ?? id)));
        parts.AddRange(before.SkillProficiencies.Except(after.SkillProficiencies).Select(id => "− competencia en " + (Srd5e.SkillById(id)?.Name ?? id)));
        parts.AddRange(after.Expertise.Except(before.Expertise).Select(id => "+ pericia en " + (Srd5e.SkillById(id)?.Name ?? id)));
        parts.AddRange(before.Expertise.Except(after.Expertise).Select(id => "− pericia en " + (Srd5e.SkillById(id)?.Name ?? id)));
        parts.AddRange(after.Spells.Except(before.Spells, StringComparer.OrdinalIgnoreCase).Select(n => "+ conjuro " + SrdSpells.Display(n)));
        parts.AddRange(before.Spells.Except(after.Spells, StringComparer.OrdinalIgnoreCase).Select(n => "− conjuro " + SrdSpells.Display(n)));
        void Text(string label, string a, string b)
        {
            if (a.Trim() != b.Trim())
                parts.Add($"{label} reescrito");
        }
        Text("rasgos y atributos", before.Features, after.Features);
        Text("competencias e idiomas", before.Proficiencies, after.Proficiencies);
        Text("personalidad", before.PersonalityTraits, after.PersonalityTraits);
        Text("ideales", before.Ideals, after.Ideals);
        Text("vínculos", before.Bonds, after.Bonds);
        Text("defectos", before.Flaws, after.Flaws);
        Text("historia", before.Backstory, after.Backstory);
        Count("PV", before.HitPoints, after.HitPoints);
        Count("PV temporales", before.TemporaryHitPoints, after.TemporaryHitPoints);
        Compare("dados de golpe usados", before.HitDiceUsed, after.HitDiceUsed);
        Compare("éxitos de muerte", before.DeathSaveSuccesses, after.DeathSaveSuccesses);
        Compare("fallos de muerte", before.DeathSaveFailures, after.DeathSaveFailures);
        parts.AddRange(SpellSlots.Describe(before, after));
        if (before.Inspiration != after.Inspiration)
            parts.Add(after.Inspiration ? "gana inspiración" : "usa la inspiración");
        Count("PX", before.Experience, after.Experience);
        Count("pc", before.Coins.Copper, after.Coins.Copper);
        Count("pp", before.Coins.Silver, after.Coins.Silver);
        Count("pe", before.Coins.Electrum, after.Coins.Electrum);
        Count("po", before.Coins.Gold, after.Coins.Gold);
        Count("ppt", before.Coins.Platinum, after.Coins.Platinum);
        DescribeMagicItems(before, after, parts);
        if (!before.AttackEdits.SequenceEqual(after.AttackEdits))
        {
            var had = before.Attacks();
            var has = after.Attacks();
            static string Row(Attack a) => $"{(a.AttackBonus >= 0 ? "+" : "")}{a.AttackBonus}, {ViewModels.CharacterSheetViewModel.Written(a.Damage)} {a.DamageType}".TrimEnd();
            foreach (var a in has)
            {
                var old = had.FirstOrDefault(h => string.Equals(h.Name, a.Name, StringComparison.OrdinalIgnoreCase));
                if (old is null)
                    parts.Add($"+ ataque {a.Name} ({Row(a)})");
                else if (Row(old) != Row(a) || old.Notes != a.Notes)
                    parts.Add($"ataque {a.Name}: {Row(old)} → {Row(a)}");
            }
            parts.AddRange(had.Where(h => has.All(a => !string.Equals(a.Name, h.Name, StringComparison.OrdinalIgnoreCase))).Select(h => "− ataque " + h.Name));
        }
        if (before.Equipment != after.Equipment)
        {
            var had = Items.Split(before.Equipment);
            var has = Items.Split(after.Equipment);
            parts.AddRange(has.Except(had, StringComparer.OrdinalIgnoreCase).Select(i => "+ " + i));
            parts.AddRange(had.Except(has, StringComparer.OrdinalIgnoreCase).Select(i => "− " + i));
        }
        return string.Join(" · ", parts);
    }
}

public sealed partial record SheetChange
{
    private static void DescribeMagicItems(Character before, Character after, List<string> parts)
    {
        foreach (var item in after.MagicItems)
        {
            var old = before.MagicItems.FirstOrDefault(i => string.Equals(i.Name, item.Name, StringComparison.OrdinalIgnoreCase));
            if (old is null)
                parts.Add("+ objeto mágico " + item.Name);
            else if (old.Attuned != item.Attuned)
                parts.Add((item.Attuned ? "se sintoniza con " : "deja de estar sintonizado con ") + item.Name);
            else if (old != item)
                parts.Add($"objeto mágico {item.Name} cambiado");
        }
        parts.AddRange(before.MagicItems.Where(i => after.MagicItems.All(a => !string.Equals(a.Name, i.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(i => "− objeto mágico " + i.Name));
    }
}

/// <summary>
/// The DM changes the party's sheets with a fenced <c>```sheet</c> block of JSON at the end of a reply. Players cannot
/// edit their sheets, so the sheet always says what happened in the game. The block is taken out of the narration.
/// </summary>
public static partial class SheetBlock
{
    [GeneratedRegex(@"```[ \t]*sheet[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the sheet changes in it, in order.</summary>
    public static (string Narration, IReadOnlyList<SheetChange> Changes) Extract(string text)
    {
        var changes = new List<SheetChange>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            changes.AddRange(Parse(match.Groups["json"].Value));
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), changes);
    }

    /// <summary>Reads one block. A bad block gives no changes, so it never breaks the chat.</summary>
    public static IReadOnlyList<SheetChange> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            IEnumerable<JsonElement> items = root.ValueKind switch
            {
                JsonValueKind.Array => root.EnumerateArray().ToList(),
                JsonValueKind.Object when root.TryGetProperty("characters", out var list) && list.ValueKind == JsonValueKind.Array => list.EnumerateArray().ToList(),
                JsonValueKind.Object => [root],
                _ => [],
            };
            return items.Select(Read).OfType<SheetChange>().ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static SheetChange? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || Str(item, "name") is not { Length: > 0 } name || string.IsNullOrWhiteSpace(name))
            return null;
        var deaths = item.TryGetProperty("death_saves", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
        var coins = item.TryGetProperty("coins", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;
        return new SheetChange(name.Trim())
        {
            HitPoints = Int(item, "hp"),
            TemporaryHitPoints = Int(item, "temp_hp"),
            HitDiceUsed = Int(item, "hit_dice_used"),
            DeathSaveSuccesses = Int(deaths, "successes"),
            DeathSaveFailures = Int(deaths, "failures"),
            Inspiration = item.TryGetProperty("inspiration", out var i) && i.ValueKind is JsonValueKind.True or JsonValueKind.False ? i.GetBoolean() : null,
            SpellSlotsUsed = SlotsIn(item, "spell_slots_used"),
            Experience = Int(item, "xp"),
            Copper = Int(coins, "cp"),
            Silver = Int(coins, "sp"),
            Electrum = Int(coins, "ep"),
            Gold = Int(coins, "gp"),
            Platinum = Int(coins, "pp"),
            AddItems = Strings(item, "add_items"),
            RemoveItems = Strings(item, "remove_items"),
            AddMagicItems = MagicItemsIn(item, "add_magic_items"),
            RemoveMagicItems = Strings(item, "remove_magic_items"),
            Attune = Strings(item, "attune"),
            Unattune = Strings(item, "unattune"),
            WeaponBonuses = BonusesIn(item, "weapon_bonus"),
            LevelUp = item.TryGetProperty("level_up", out var up) && up.ValueKind == JsonValueKind.True,
            Why = Str(item, "why") is { } why && why.Trim().Length > 0 ? why.Trim() : null,
        };
    }

    /// <summary>
    /// The DM's magic items: a name (an SRD item, English or Spanish, comes complete) or an object with name, kind, rarity,
    /// attunement and a short description for an item of the DM's own.
    /// </summary>
    private static IReadOnlyList<MagicItem> MagicItemsIn(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        var items = new List<MagicItem>();
        foreach (var entry in list.EnumerateArray().Take(10))
        {
            var written = entry.ValueKind == JsonValueKind.String ? entry.GetString() : Str(entry, "name");
            if (string.IsNullOrWhiteSpace(written))
                continue;
            if (Characters.MagicItems.Find(written) is { } srd)
            {
                items.Add(srd.ToItem() with { Attuned = srd.RequiresAttunement && entry.ValueKind == JsonValueKind.Object && Bool(entry, "attuned") });
                continue;
            }
            var attunement = entry.ValueKind == JsonValueKind.Object && Bool(entry, "attunement");
            items.Add(new MagicItem
            {
                Name = written.Trim(),
                Kind = Str(entry, "kind") ?? "",
                Rarity = Str(entry, "rarity")?.Trim().ToLowerInvariant().Replace(' ', '-') ?? "",
                RequiresAttunement = attunement,
                Attuned = attunement && Bool(entry, "attuned"),
                Description = Str(entry, "description") ?? "",
            });
        }
        return items;
    }

    /// <summary>
    /// Spent spell slots by level: <c>{"1": 2, "2": 0}</c> (also "1st", or "pact" for a warlock), or a list from 1st level
    /// (<c>[2, 0]</c>). Null when the block has none, so the sheet keeps its slots.
    /// </summary>
    private static IReadOnlyDictionary<int, int>? SlotsIn(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
            return null;
        var used = new Dictionary<int, int>();
        if (value.ValueKind == JsonValueKind.Array)
        {
            var level = 0;
            foreach (var entry in value.EnumerateArray().Take(SpellSlots.MaxLevel))
            {
                level++;
                if (entry.ValueKind == JsonValueKind.Number && entry.TryGetInt32(out var n))
                    used[level] = n;
            }
        }
        else if (value.ValueKind == JsonValueKind.Object)
            foreach (var entry in value.EnumerateObject())
            {
                var key = entry.Name.Trim().ToLowerInvariant();
                var level = key.StartsWith("pact", StringComparison.Ordinal) ? SpellSlots.PactKey
                    : int.TryParse(new string(key.TakeWhile(char.IsDigit).ToArray()), out var l) && l is >= 1 and <= SpellSlots.MaxLevel ? l : -1;
                if (level >= 0 && entry.Value.ValueKind == JsonValueKind.Number && entry.Value.TryGetInt32(out var n))
                    used[level] = n;
            }
        return used.Count > 0 ? used : null;
    }

    private static IReadOnlyList<WeaponBonus> BonusesIn(JsonElement item, string name) =>
        item.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
                .Where(e => Str(e, "weapon") is { Length: > 0 } && Int(e, "bonus") is not null)
                .Take(10)
                .Select(e => new WeaponBonus(Str(e, "weapon")!.Trim(), Int(e, "bonus")!.Value, Str(e, "name") is { Length: > 0 } n ? n.Trim() : null))
                .ToList()
            : [];

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// The sheets as the app shows them, sent to the DM with each player message, so a change the DM forgot to write
    /// can be fixed with a block. Null without a party.
    /// </summary>
    /// <param name="hasPortrait">Whether the app has a portrait of the character; those without one are marked, so the DM gives them one.</param>
    public static string? StatusNote(IReadOnlyList<Character> party, Func<Character, bool>? hasPortrait = null)
    {
        if (party.Count == 0)
            return null;
        var lines = party.Select(c =>
        {
            var coins = c.Coins;
            var hitDie = Srd5e.ClassById(c.Class)?.HitDie ?? 8;
            return $"- {c.Name}: hp {c.HitPoints}/{c.MaxHitPoints}, temp_hp {c.TemporaryHitPoints}, hit_dice_used {c.HitDiceUsed} of {c.Level}d{hitDie}, "
                + $"death_saves {c.DeathSaveSuccesses} successes / {c.DeathSaveFailures} failures, inspiration {(c.Inspiration ? "yes" : "no")}, level {c.Level}, xp {c.Experience}, "
                + $"coins {coins.Copper} cp {coins.Silver} sp {coins.Electrum} ep {coins.Gold} gp {coins.Platinum} pp. "
                + $"Equipment: {(string.IsNullOrWhiteSpace(c.Equipment) ? "none" : c.Equipment.Replace("\n", ", ").Trim())}"
                + (c.Spells.Count > 0 ? $" | spells: {SrdSpells.DmText(c.Spells)}" : "")
                + (SpellSlots.DmText(c) is { } slots ? $" | spell slots: {slots}" : "")
                + (c.MagicItems.Count > 0 ? $" | magic items: {string.Join("; ", c.MagicItems.Select(i => i.DmText()))}" : "")
                + (c.AttackEdits.Count > 0 ? $" | attacks: {Weapons.DmText(c)}" : "")
                + (hasPortrait is not null && !hasPortrait(c) ? " | portrait: none" : "");
        });
        return "[App note, not written by the player: the party's sheets as the players see them now. "
            + "If they do not match what happened in the game, correct them with a sheet block.]\n" + string.Join("\n", lines);
    }

    /// <summary>Whether a block's name means this character: the full name, or the first name ("Bram" for "Bram Hierro").</summary>
    public static bool IsFor(SheetChange change, Character character)
    {
        var name = Weapons.Normalize(change.Name.Trim());
        var full = Weapons.Normalize(character.Name.Trim());
        return name == full || full.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == name;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static IReadOnlyList<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
            : [];
}

/// <summary>A magic weapon in a DM's sheet block: the weapon as the sheet or the SRD names it, its bonus, and an optional name for the row.</summary>
public sealed record WeaponBonus(string Weapon, int Bonus, string? Name = null);

/// <summary>Adds and removes items in the free-text equipment list ("Cota de malla, espada larga, 10 antorchas").</summary>
internal static class Items
{
    private static readonly char[] Separators = [',', ';', '\n'];

    public static List<string> Split(string equipment) =>
        equipment.Split(Separators).Select(p => p.Trim().TrimEnd('.')).Where(p => p.Length > 0).ToList();

    public static string Add(string equipment, string item)
    {
        if (string.IsNullOrWhiteSpace(equipment))
            return item;
        return equipment.Contains('\n') ? equipment.TrimEnd() + "\n" + item : equipment.TrimEnd().TrimEnd('.', ',') + ", " + item;
    }

    /// <summary>Takes out the first entry that is or mentions the item. The text is left alone when nothing matches.</summary>
    public static string Remove(string equipment, string item)
    {
        var wanted = Weapons.Normalize(item).TrimEnd('s');
        var parts = equipment.Split(Separators).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        // The entry that is the item, else the first that names it as whole words ("arco" does not take out an "arcón").
        var names = parts.Select(p => Weapons.Normalize(p).TrimEnd('.')).ToList();
        var index = names.FindIndex(n => n == wanted || n.TrimEnd('s') == wanted);
        if (index < 0 && wanted.Length > 0)
        {
            var words = new Regex(@"\b" + Regex.Escape(wanted) + @"(?:e?s)?\b", RegexOptions.CultureInvariant);
            index = names.FindIndex(n => words.IsMatch(n));
        }
        if (index < 0 || wanted.Length == 0)
            return equipment;
        parts.RemoveAt(index);
        return string.Join(equipment.Contains('\n') ? "\n" : ", ", parts);
    }
}
