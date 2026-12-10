using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Rules;

namespace DndAi.Core.Story;

/// <summary>
/// «Partida rápida»: a one-shot at level 3 under the 2024 rules, with four ready-made heroes and a few hooks (the app's own
/// texts) and no plan drafted first. The player picks a hero (the others may come along as companions the DM plays) and a
/// hook, and the DM starts at once.
/// </summary>
public static class QuickGame
{
    public const int Level = 3;

    public const RulesEdition Edition = RulesEdition.Revised2024;

    /// <summary>How the adventure starts: a title for the campaign list and the premise the DM builds the one-shot on.</summary>
    public sealed record Hook(string Title, string Premise)
    {
        public bool IsDmsChoice => Premise.Length == 0;
    }

    public static IReadOnlyList<Hook> Hooks { get; } =
    [
        new("La cripta bajo el molino",
            "En el pueblo de Brezal desaparecen chicos cuando baja la niebla. Las huellas llevan al molino abandonado y a una cripta que nadie recuerda haber cavado."),
        new("El faro apagado",
            "El faro de Punta Gris dejó de encenderse y los barcos se parten contra las rocas. El guardián no contesta, y desde la torre se oye cantar algo que no es humano."),
        new("La caravana de sal",
            "Una caravana de sal desapareció en el desfiladero del Cuervo. El gremio de mercaderes paga bien por encontrarla, y mejor todavía por saber quién la atacó."),
        new("Que lo decida el DM", ""),
    ];

    /// <summary>A ready-made hero: the sheet, and the lines the picker shows.</summary>
    public sealed record Hero(Character Character, string Kind, string Pitch);

    private sealed record Draft(string Name, string Species, string Class, string Background, string Alignment, int[] Scores,
        string[] Skills, string[] Cantrips, string[] Spells, string Kind, string Pitch, string Backstory, string Traits, string Ideals,
        string Bonds, string Flaws);

    // Scores in the order STR, DEX, CON, INT, WIS, CHA, before the background's increases (the standard array).
    private static readonly Draft[] Drafts =
    [
        new("Tavi Roca", "human", "fighter", "Soldier", "neutral-good", [15, 13, 14, 8, 12, 10], ["perception", "survival"], [], [],
            "Humana · Guerrera · Soldado",
            "Diez años en la guardia de la frontera. Pega fuerte, aguanta más y no deja a nadie atrás.",
            "Tavi sirvió diez años en la guardia de la frontera hasta que disolvieron su compañía. Ahora vende su espada a quien tenga una causa justa, y que pague a tiempo.",
            "Habla poco y cumple siempre. Se ríe fuerte de sus propios chistes malos.",
            "Proteger a los que no pueden defenderse.",
            "Busca al sargento que dejó morir a su escuadra en la última batalla.",
            "No sabe retirarse de una pelea, ni cuando conviene."),
        new("Ilo Brezal", "halfling", "rogue", "Criminal", "chaotic-good", [8, 15, 14, 12, 13, 10], ["perception", "acrobatics", "deception", "investigation"], [], [],
            "Mediano · Pícaro · Criminal",
            "Ágil, sigiloso y con una ganzúa para cada cerradura. Encuentra trampas antes de que lo encuentren a él.",
            "Ilo creció entre los puestos del mercado de Puerto Brezal, donde aprendió que una sonrisa abre más puertas que una ganzúa. Por las dudas, lleva las dos.",
            "Curioso hasta la imprudencia; siempre tiene algo para comer en el bolsillo.",
            "La libertad: nadie debería tener dueño, ni deudas para siempre.",
            "Le debe la vida a la vieja contrabandista que lo crió.",
            "No resiste una cerradura cerrada."),
        new("Sereth Vaun", "elf", "wizard", "Sage", "lawful-good", [8, 14, 13, 15, 12, 10], ["investigation", "insight", "perception"],
            ["Fire Bolt", "Light", "Mage Hand"],
            ["Magic Missile", "Shield", "Sleep", "Detect Magic", "Misty Step", "Mirror Image", "Feather Fall", "Burning Hands", "Thunderwave", "Web"],
            "Elfo · Mago · Sabio",
            "Conjuros de fuego y de escape, y un libro para cada pregunta. Frágil de cerca, decisivo de lejos.",
            "Sereth pasó cuarenta años copiando mapas en la biblioteca de Aldaria, hasta que un mapa con una sala que no debería existir lo sacó a los caminos.",
            "Corrige a todos con amabilidad infinita. Anota todo en un cuaderno de tapas verdes.",
            "El conocimiento es de todos, no de los que lo esconden.",
            "Quiere encontrar la sala del mapa antes que su antiguo maestro.",
            "Confía más en los libros que en la gente."),
        new("Dalla Piedrahonda", "dwarf", "cleric", "Acolyte", "lawful-good", [13, 10, 14, 8, 15, 12], ["medicine", "persuasion"],
            ["Sacred Flame", "Guidance", "Spare the Dying"], ["Cure Wounds", "Bless", "Healing Word", "Shield of Faith", "Spiritual Weapon", "Aid", "Lesser Restoration", "Guiding Bolt"],
            "Enana · Clériga · Acólita",
            "Cura, protege y castiga a los muertos que no descansan. El escudo y la maza los lleva en serio.",
            "Dalla cuida el santuario de la montaña desde que su clan bajó al valle. Los peregrinos dicen que su sopa cura más que sus plegarias.",
            "Maternal con todos, implacable con los muertos que no descansan.",
            "Toda vida merece una segunda oportunidad.",
            "Guarda la campana de su clan, partida en dos.",
            "Cree que siempre sabe lo que les conviene a los demás."),
    ];

    /// <summary>The four heroes, built the way the app builds Claude's characters (increases, skills, spells, hit points, features).</summary>
    public static IReadOnlyList<Hero> Heroes { get; } = Drafts.Select(Build).ToList();

    private static Hero Build(Draft draft)
    {
        var settings = Settings(Hooks[^1], partySize: 1);
        // The class's package A and the background's equipment, with their gold.
        var gear = new[] { StartingGear.ForClass(draft.Class, Edition)!.Choices[0][0], Rules2024.BackgroundGear(draft.Background)![0] };
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["name"] = draft.Name, ["race"] = draft.Species, ["class"] = draft.Class, ["background"] = draft.Background,
            ["alignment"] = draft.Alignment,
            ["abilities"] = new Dictionary<string, int>
            {
                ["strength"] = draft.Scores[0], ["dexterity"] = draft.Scores[1], ["constitution"] = draft.Scores[2],
                ["intelligence"] = draft.Scores[3], ["wisdom"] = draft.Scores[4], ["charisma"] = draft.Scores[5],
            },
            ["skills"] = draft.Skills, ["cantrips"] = draft.Cantrips, ["spells"] = draft.Spells,
            ["equipment"] = StartingGear.Compose(draft.Class, gear.Select(g => (g, (Weapons.WeaponInfo?)null)).ToList(), Edition),
            ["backstory"] = draft.Backstory, ["personality_traits"] = draft.Traits, ["ideals"] = draft.Ideals, ["bonds"] = draft.Bonds,
            ["flaws"] = draft.Flaws,
        });
        var character = CharacterPrompt.Parse(json, new CharacterRequest(settings, "", CharacterController.Player, []))
            with { Coins = new Coins(Gold: StartingGear.Gold(gear)) };
        return new Hero(character, draft.Kind, draft.Pitch);
    }

    /// <summary>The campaign: a heroic one-shot at level 3, 2024 rules, Claude as DM.</summary>
    public static CampaignSettings Settings(Hook hook, int partySize) => new()
    {
        Name = hook.IsDmsChoice ? "Partida rápida" : $"Partida rápida: {hook.Title}",
        Premise = hook.Premise,
        Length = CampaignLength.OneShot,
        PartySize = partySize,
        Tone = CampaignTone.Heroic,
        Difficulty = CampaignDifficulty.Normal,
        StartingLevel = Level,
        Edition = Edition,
        Dm = DmKind.Claude,
    };

    /// <summary>The party: the player's hero, and the other three as companions the DM plays when the player wants them.</summary>
    public static IReadOnlyList<Character> Party(Hero hero, bool companions) =>
    [
        hero.Character with { Controller = CharacterController.Player },
        .. companions ? Heroes.Where(h => h != hero).Select(h => h.Character with { Controller = CharacterController.Claude }) : [],
    ];

    /// <summary>A name no campaign of the list has: a second game with the same hook is "… (2)".</summary>
    public static string FreeName(string name, IEnumerable<string> taken)
    {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        var candidate = name;
        for (var i = 2; names.Contains(candidate); i++)
            candidate = $"{name} ({i})";
        return candidate;
    }

    /// <summary>The whole campaign, ready to save and open.</summary>
    public static Campaign Create(CampaignFactory factory, Hero hero, Hook hook, bool companions)
    {
        var party = Party(hero, companions);
        return factory.Create(Settings(hook, party.Count), party);
    }
}
