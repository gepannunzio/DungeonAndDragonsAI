namespace DndAi.Core.Characters;

/// <summary>
/// Character creation under the 2024 rules (SRD 5.2, CC-BY-4.0): species without ability increases, backgrounds that give
/// the ability increases and an origin feat, and the classes as they stand in 2024. The Player's Handbook's species,
/// backgrounds and subclasses that are not in the SRD appear by name and with the plain game facts a player picks them by
/// (abilities, feat, skills), never with their rules text: the DM applies them from the player's own books.
/// </summary>
public static class Rules2024
{
    public sealed record SpeciesInfo(string Id, string Name, int Speed, string Size, string[] Traits, int ExtraSkills = 0, bool Handbook = false);

    public static readonly IReadOnlyList<SpeciesInfo> Species =
    [
        new("dragonborn", "Dracónido", 30, "Mediano",
        [
            "Linaje dracónico: un tipo de dragón que fija el daño de tu aliento y tu resistencia (ácido, frío, fuego, rayo o veneno).",
            "Ataque de aliento (1d10; 2d10 a nivel 5, 3d10 a 11 y 4d10 a 17): en lugar de un ataque, cono de 15 pies o línea de 30; salvación de DES CD 8 + CON + competencia. Usos: tu competencia por descanso largo.",
            "Resistencia al daño de tu linaje.",
            "Visión en la oscuridad (60 pies).",
            "Vuelo dracónico (desde nivel 5): alas por 10 minutos, una vez por descanso largo.",
        ]),
        new("dwarf", "Enano", 30, "Mediano",
        [
            "Visión en la oscuridad (120 pies).",
            "Resistencia enana: resistencia al daño de veneno y ventaja contra quedar envenenado.",
            "Dureza enana: +1 PV por nivel (ya sumado).",
            "Conocimiento de la piedra: acción adicional, sentido de temblores de 60 pies por 10 minutos sobre piedra. Usos: tu competencia por descanso largo.",
        ]),
        new("elf", "Elfo", 30, "Mediano",
        [
            "Visión en la oscuridad (60 pies).",
            "Linaje élfico: drow (visión en la oscuridad de 120 pies y Luces danzantes), alto elfo (Prestidigitación) o elfo silvano (velocidad 35 y Druidismo); más conjuros a niveles 3 y 5.",
            "Linaje feérico: ventaja contra quedar hechizado.",
            "Sentidos agudos: competencia en Perspicacia, Percepción o Supervivencia.",
            "Trance: tu descanso largo dura 4 horas y la magia no te puede dormir.",
        ], ExtraSkills: 1),
        new("gnome", "Gnomo", 30, "Pequeño",
        [
            "Visión en la oscuridad (60 pies).",
            "Astucia gnoma: ventaja en salvaciones de INT, SAB y CAR.",
            "Linaje gnomo: gnomo del bosque (Ilusión menor y Hablar con los animales) o gnomo de las rocas (Reparar, Prestidigitación y pequeños aparatos).",
        ]),
        new("goliath", "Goliat", 35, "Mediano",
        [
            "Ascendencia gigante: un don de gigante (de las nubes, de fuego, de escarcha, de las colinas, de piedra o de la tormenta). Usos: tu competencia por descanso largo.",
            "Forma grande (desde nivel 5): acción adicional, te volvés Grande por 10 minutos, una vez por descanso largo.",
            "Constitución poderosa: ventaja para librarte de un agarre y contás como una talla más para cargar.",
        ]),
        new("halfling", "Mediano", 30, "Pequeño",
        [
            "Valiente: ventaja contra quedar asustado.",
            "Agilidad mediana: pasás por el espacio de criaturas más grandes.",
            "Suerte: repetís un 1 en una prueba d20.",
            "Sigilo natural: te escondés detrás de criaturas más grandes que vos.",
        ]),
        new("human", "Humano", 30, "Mediano o pequeño",
        [
            "Ingenioso: ganás Inspiración heroica al terminar un descanso largo.",
            "Hábil: competencia en una habilidad más.",
            "Versátil: una dote de origen a elección (Habilidoso es buena opción).",
        ], ExtraSkills: 1),
        new("orc", "Orco", 30, "Mediano",
        [
            "Descarga de adrenalina: acción adicional para Correr y ganás tu competencia en PV temporales. Usos: tu competencia por descanso corto o largo.",
            "Visión en la oscuridad (120 pies).",
            "Aguante incansable: una vez por descanso largo, quedás con 1 PV en vez de caer a 0.",
        ]),
        new("tiefling", "Tiflin", 30, "Mediano o pequeño",
        [
            "Visión en la oscuridad (60 pies).",
            "Legado infernal: abisal (resistencia al veneno y Rociada venenosa), ctónico (resistencia necrótica y Toque helado) o infernal (resistencia al fuego y Descarga de fuego); más conjuros a niveles 3 y 5.",
            "Presencia de otro mundo: conocés el truco Taumaturgia.",
        ]),
        new("aasimar", "Aasimar", 30, "Mediano o pequeño",
        [
            "Aasimar (Aasimar, Manual del Jugador): especie de alma celestial. No está en el SRD; sus rasgos los aplica el DM según las reglas.",
        ], Handbook: true),
    ];

    public static SpeciesInfo? SpeciesById(string? id) => Species.FirstOrDefault(s => s.Id == id);

    /// <summary>An origin feat: the SRD's with the app's short summary, the Handbook's by name only.</summary>
    public sealed record FeatInfo(string Name, string EnglishName, string? Summary);

    private static readonly FeatInfo Alert = new("Alerta", "Alert", "sumás tu competencia a la iniciativa y podés cambiar tu iniciativa con un aliado.");
    private static readonly FeatInfo SavageAttacker = new("Atacante salvaje", "Savage Attacker", "una vez por turno, al pegar con un arma, tirás el daño dos veces y usás el mejor.");
    private static readonly FeatInfo Skilled = new("Habilidoso", "Skilled", "competencia en tres habilidades o herramientas a elección.");

    private static FeatInfo MagicInitiate(string list, string english) =>
        new($"Iniciado en la magia ({list})", $"Magic Initiate ({english})",
            $"dos trucos y un conjuro de 1.er nivel de la lista de {list}; el conjuro lo lanzás una vez por descanso largo sin espacio.");

    private static FeatInfo Handbook(string name, string english) => new(name, english, null);

    /// <summary>
    /// A background: the three abilities its +2/+1 or +1/+1/+1 go to, its origin feat and its two skills. The SRD's four also
    /// carry their tool and starting equipment; the Handbook's are listed with the facts only.
    /// </summary>
    public sealed record BackgroundInfo(string Name, string EnglishName, Ability[] Abilities, FeatInfo Feat, string[] Skills, GearOption? Gear = null)
    {
        public bool IsSrd => Gear is not null;
    }

    public static readonly IReadOnlyList<BackgroundInfo> Backgrounds =
    [
        new("Acólito", "Acolyte", [Ability.Intelligence, Ability.Wisdom, Ability.Charisma], MagicInitiate("clérigo", "Cleric"), ["insight", "religion"],
            new("Acólito", "útiles de caligrafía, libro de oraciones, símbolo sagrado, 10 hojas de pergamino, túnica", Gold: 8)),
        new("Criminal", "Criminal", [Ability.Dexterity, Ability.Constitution, Ability.Intelligence], Alert, ["sleight-of-hand", "stealth"],
            new("Criminal", "2 dagas, herramientas de ladrón, palanca, 2 bolsas, ropa de viaje", Gold: 16)),
        new("Sabio", "Sage", [Ability.Constitution, Ability.Intelligence, Ability.Wisdom], MagicInitiate("mago", "Wizard"), ["arcana", "history"],
            new("Sabio", "bastón, útiles de caligrafía, libro de historia, 8 hojas de pergamino, túnica", Gold: 8)),
        new("Soldado", "Soldier", [Ability.Strength, Ability.Dexterity, Ability.Constitution], SavageAttacker, ["athletics", "intimidation"],
            new("Soldado", "lanza, arco corto, carcaj con 20 flechas, juego de apuestas, kit de sanador, ropa de viaje", Gold: 14)),
        new("Artesano", "Artisan", [Ability.Strength, Ability.Dexterity, Ability.Intelligence], Handbook("Artífice", "Crafter"), ["investigation", "persuasion"]),
        new("Artista", "Entertainer", [Ability.Strength, Ability.Dexterity, Ability.Charisma], Handbook("Músico", "Musician"), ["acrobatics", "performance"]),
        new("Charlatán", "Charlatan", [Ability.Dexterity, Ability.Constitution, Ability.Charisma], Skilled, ["deception", "sleight-of-hand"]),
        new("Ermitaño", "Hermit", [Ability.Constitution, Ability.Wisdom, Ability.Charisma], Handbook("Sanador", "Healer"), ["medicine", "religion"]),
        new("Escriba", "Scribe", [Ability.Dexterity, Ability.Intelligence, Ability.Wisdom], Skilled, ["investigation", "perception"]),
        new("Granjero", "Farmer", [Ability.Strength, Ability.Constitution, Ability.Wisdom], Handbook("Duro", "Tough"), ["animal-handling", "nature"]),
        new("Guardia", "Guard", [Ability.Strength, Ability.Intelligence, Ability.Wisdom], Alert, ["athletics", "perception"]),
        new("Guía", "Guide", [Ability.Dexterity, Ability.Constitution, Ability.Wisdom], MagicInitiate("druida", "Druid"), ["stealth", "survival"]),
        new("Marinero", "Sailor", [Ability.Strength, Ability.Dexterity, Ability.Wisdom], Handbook("Peleador de taberna", "Tavern Brawler"), ["acrobatics", "perception"]),
        new("Mercader", "Merchant", [Ability.Constitution, Ability.Intelligence, Ability.Charisma], Handbook("Afortunado", "Lucky"), ["animal-handling", "persuasion"]),
        new("Noble", "Noble", [Ability.Strength, Ability.Intelligence, Ability.Charisma], Skilled, ["history", "persuasion"]),
        new("Vagabundo", "Wayfarer", [Ability.Dexterity, Ability.Wisdom, Ability.Charisma], Handbook("Afortunado", "Lucky"), ["insight", "stealth"]),
    ];

    /// <summary>A background by its Spanish or English name, whatever the case or accents.</summary>
    public static BackgroundInfo? FindBackground(string? name)
    {
        var wanted = Weapons.Normalize((name ?? "").Trim());
        return wanted.Length == 0 ? null
            : Backgrounds.FirstOrDefault(b => Weapons.Normalize(b.Name) == wanted || Weapons.Normalize(b.EnglishName) == wanted);
    }

    /// <summary>The background's origin feat as a features line.</summary>
    public static string FeatLine(BackgroundInfo background) => background.Feat.Summary is { } summary
        ? $"Dote de origen: {background.Feat.Name}: {summary}"
        : $"Dote de origen: {background.Feat.Name} ({background.Feat.EnglishName}, Manual del Jugador). No está en el SRD; la aplica el DM según las reglas.";

    /// <summary>One way to spread the background's increases: +2 and +1, or +1 to each of the three.</summary>
    public sealed record OriginBonus(string Label, AbilityScores Bonus);

    /// <summary>
    /// The three abilities a background raises: its own, or for a background of the player's own the three the class
    /// needs most.
    /// </summary>
    public static IReadOnlyList<Ability> OriginAbilities(string? background, string classId) =>
        FindBackground(background)?.Abilities ?? ClassProgression.AbilityPriority(classId).Take(3).ToArray();

    /// <summary>Every allowed spread of the increases among three abilities: the class's favorite +2/+1 first, +1/+1/+1 last.</summary>
    public static IReadOnlyList<OriginBonus> OriginOptions(IReadOnlyList<Ability> abilities, string classId)
    {
        var priority = ClassProgression.AbilityPriority(classId);
        var ordered = abilities.OrderBy(a => priority.Contains(a) ? priority.ToList().IndexOf(a) : 6).ToList();
        var options = new List<OriginBonus>();
        foreach (var two in ordered)
        {
            foreach (var one in ordered.Where(a => a != two))
                options.Add(new($"+2 {Short(two)} · +1 {Short(one)}", Zero.With(two, 2).With(one, 1)));
        }
        options.Add(new(string.Join(" · ", ordered.Select(a => $"+1 {Short(a)}")), ordered.Aggregate(Zero, (s, a) => s.With(a, 1))));
        return options;
    }

    private static readonly AbilityScores Zero = new(0, 0, 0, 0, 0, 0);

    private static string Short(Ability ability) => Srd5e.AbilityNames.First(a => a.Ability == ability).Short;

    /// <summary>The spread a player usually takes: +2 and +1 on the two the class needs most.</summary>
    public static AbilityScores DefaultOrigin(string? background, string classId) =>
        OriginOptions(OriginAbilities(background, classId), classId)[0].Bonus;

    /// <summary>
    /// Extra hit points from the species and the origin feat: the dwarf's toughness (+1 per level) and Tough (+2 per level).
    /// </summary>
    public static int OriginHitPoints(string? raceId, string? background, int level) =>
        (raceId == "dwarf" ? level : 0) + (FindBackground(background)?.Feat.EnglishName == "Tough" ? 2 * level : 0);

    /// <summary>The 2024 skill lists that changed: the fighter adds Persuasion and the wizard Nature.</summary>
    internal static IReadOnlyList<string> SkillOptions(Srd5e.ClassInfo cls) => cls.Id switch
    {
        "fighter" => [.. cls.SkillOptions, "persuasion"],
        "wizard" => [.. cls.SkillOptions, "nature"],
        _ => cls.SkillOptions,
    };

    // ---- Classes ----

    internal static readonly IReadOnlyDictionary<string, ClassProgression.SubclassInfo> SrdSubclasses = new Dictionary<string, ClassProgression.SubclassInfo>
    {
        ["barbarian"] = new("Senda del berserker", "Path of the Berserker", 3, "Furia desatada: daño extra con los ataques temerarios."),
        ["bard"] = new("Colegio del conocimiento", "College of Lore", 3, "Más habilidades, conjuros de otras listas y palabras que hacen fallar al enemigo."),
        ["cleric"] = new("Dominio de la vida", "Life Domain", 3, "El mejor sanador: curaciones potenciadas."),
        ["druid"] = new("Círculo de la tierra", "Circle of the Land", 3, "Conjuros según el terreno y recuperación de espacios."),
        ["fighter"] = new("Campeón", "Champion", 3, "Críticos más seguidos y un cuerpo a prueba de todo."),
        ["monk"] = new("Guerrero de la mano abierta", "Warrior of the Open Hand", 3, "Golpes que derriban y empujan, y la palma temblorosa."),
        ["paladin"] = new("Juramento de devoción", "Oath of Devotion", 3, "Arma sagrada y auras que protegen al grupo."),
        ["ranger"] = new("Cazador", "Hunter", 3, "Daño extra a tus presas y defensa contra hordas."),
        ["rogue"] = new("Ladrón", "Thief", 3, "Manos rápidas, trepar y usar cualquier objeto mágico."),
        ["sorcerer"] = new("Hechicería dracónica", "Draconic Sorcery", 3, "Magia de dragón: más vida, escamas y alas."),
        ["warlock"] = new("Patrón infernal", "Fiend Patron", 3, "Un patrón infernal: vida temporal y suerte oscura."),
        ["wizard"] = new("Evocador", "Evoker", 3, "Conjuros de daño que no tocan a los aliados."),
    };

    /// <summary>The 2024 Player's Handbook's other subclasses, by name with the app's own one-line summary.</summary>
    internal static readonly IReadOnlyDictionary<string, ClassProgression.SubclassInfo[]> HandbookSubclasses = new Dictionary<string, ClassProgression.SubclassInfo[]>
    {
        ["barbarian"] =
        [
            new("Senda del corazón salvaje", "Path of the Wild Heart", 3, "Espíritus animales que guían tu furia."),
            new("Senda del árbol del mundo", "Path of the World Tree", 3, "La fuerza del árbol del mundo: vida temporal y saltos entre aliados."),
            new("Senda del fanático", "Path of the Zealot", 3, "Furia divina: daño radiante o necrótico y volver de la muerte."),
        ],
        ["bard"] =
        [
            new("Colegio de la danza", "College of Dance", 3, "Movimiento y defensa sin armadura, al ritmo de tu música."),
            new("Colegio del glamour", "College of Glamour", 3, "Encanto feérico que inspira y domina."),
            new("Colegio del valor", "College of Valor", 3, "Bardo de batalla: armadura, escudo y ataque extra."),
        ],
        ["cleric"] =
        [
            new("Dominio de la luz", "Light Domain", 3, "Fuego y luz radiante; un destello que hace fallar al enemigo."),
            new("Dominio del engaño", "Trickery Domain", 3, "Sigilo, engaños y un doble ilusorio."),
            new("Dominio de la guerra", "War Domain", 3, "Golpes guiados por tu dios y ataques extra."),
        ],
        ["druid"] =
        [
            new("Círculo de la luna", "Circle of the Moon", 3, "Formas salvajes más fuertes, para pelear como bestia."),
            new("Círculo del mar", "Circle of the Sea", 3, "La furia de las olas y del rayo a tu alrededor."),
            new("Círculo de las estrellas", "Circle of the Stars", 3, "Constelaciones que curan, guían o atacan."),
        ],
        ["fighter"] =
        [
            new("Maestro de batalla", "Battle Master", 3, "Maniobras tácticas con dados de superioridad."),
            new("Caballero arcano", "Eldritch Knight", 3, "Guerrero con conjuros, sobre todo de protección y daño."),
            new("Guerrero psiónico", "Psi Warrior", 3, "Poder psiónico para proteger, empujar y moverte."),
        ],
        ["monk"] =
        [
            new("Guerrero de la misericordia", "Warrior of Mercy", 3, "Manos que curan o hieren."),
            new("Guerrero de la sombra", "Warrior of Shadow", 3, "Oscuridad, silencio y saltos de sombra en sombra."),
            new("Guerrero de los elementos", "Warrior of the Elements", 3, "Golpes con el alcance del fuego, el agua, el aire y la tierra."),
        ],
        ["paladin"] =
        [
            new("Juramento de gloria", "Oath of Glory", 3, "Proezas atléticas y heroísmo que inspira."),
            new("Juramento de los antiguos", "Oath of the Ancients", 3, "Defensor de la vida y la luz; resiste la magia."),
            new("Juramento de venganza", "Oath of Vengeance", 3, "Persigue sin descanso a un enemigo jurado."),
        ],
        ["ranger"] =
        [
            new("Señor de las bestias", "Beast Master", 3, "Un compañero animal que pelea con vos."),
            new("Errante feérico", "Fey Wanderer", 3, "Encanto feérico y daño psíquico."),
            new("Acechador en la penumbra", "Gloom Stalker", 3, "Invisible en la oscuridad y letal al empezar el combate."),
        ],
        ["rogue"] =
        [
            new("Embaucador arcano", "Arcane Trickster", 3, "Pícaro con conjuros de ilusión y encantamiento."),
            new("Asesino", "Assassin", 3, "Golpes letales contra quien todavía no actuó."),
            new("Cuchilla psíquica", "Soulknife", 3, "Cuchillas de energía psíquica y telepatía."),
        ],
        ["sorcerer"] =
        [
            new("Hechicería aberrante", "Aberrant Sorcery", 3, "Poder psiónico y telepatía."),
            new("Hechicería mecánica", "Clockwork Sorcery", 3, "El orden perfecto: anula ventajas y protege."),
            new("Hechicería de magia salvaje", "Wild Magic Sorcery", 3, "Magia caótica con efectos imprevisibles."),
        ],
        ["warlock"] =
        [
            new("Patrón archihada", "Archfey Patron", 3, "Pasos feéricos y encantamiento."),
            new("Patrón celestial", "Celestial Patron", 3, "Luz sanadora y fuego radiante."),
            new("Patrón primigenio", "Great Old One Patron", 3, "Telepatía y poder sobre las mentes."),
        ],
        ["wizard"] =
        [
            new("Abjurador", "Abjurer", 3, "Una protección arcana que absorbe el daño."),
            new("Adivinador", "Diviner", 3, "Presagios: cambiás tiradas por dados que ya viste."),
            new("Ilusionista", "Illusionist", 3, "Ilusiones que engañan y hasta se vuelven reales."),
        ],
    };

    /// <summary>Level 1 class features, in short Spanish lines for the sheet.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> ClassFeatures = new Dictionary<string, string[]>
    {
        ["barbarian"] = [Rage(2, 2), "Defensa sin armadura: CA 10 + DES + CON (podés usar escudo).", Mastery(2)],
        ["bard"] = [BardicInspiration("d6"), "Lanzamiento de conjuros (Carisma)."],
        ["cleric"] = ["Lanzamiento de conjuros (Sabiduría).", "Orden divina: Protector (armas marciales y armadura pesada) o Taumaturgo (un truco más y +SAB a Arcanos o Religión)."],
        ["druid"] = ["Lanzamiento de conjuros (Sabiduría).", "Druídico: el idioma secreto de los druidas; siempre tenés preparado Hablar con los animales.",
            "Orden primigenia: Mago (un truco más y +SAB a Arcanos o Naturaleza) o Guardián (armas marciales y armadura media)."],
        ["fighter"] = ["Estilo de combate: una dote de estilo de combate (Defensa es buena opción).", SecondWind(2), Mastery(3)],
        ["monk"] = [MartialArts("1d6"), "Defensa sin armadura: CA 10 + DES + SAB, sin armadura ni escudo."],
        ["paladin"] = ["Imposición de manos: una reserva de 5 × tu nivel en PV para curar al tacto como acción adicional (5 PV quitan el envenenamiento).",
            "Lanzamiento de conjuros (Carisma).", Mastery(2)],
        ["ranger"] = ["Lanzamiento de conjuros (Sabiduría).", FavoredEnemy(2), Mastery(2)],
        ["rogue"] = ["Pericia: el doble de competencia en dos habilidades.", "Jerga de ladrones y un idioma más.", Mastery(2)],
        ["sorcerer"] = ["Lanzamiento de conjuros (Carisma).", "Hechicería innata (2 por descanso largo): acción adicional; por 1 minuto, +1 a la CD de tus conjuros y ventaja en sus ataques."],
        ["warlock"] = [Invocations(1), "Magia de pacto (Carisma): pocos espacios que vuelven con un descanso corto."],
        ["wizard"] = ["Lanzamiento de conjuros (Inteligencia), con libro de conjuros.", "Adepto ritual: lanzás como ritual cualquier conjuro ritual de tu libro, sin prepararlo.",
            "Recuperación arcana: una vez por día, tras un descanso corto, recuperás espacios de conjuro (niveles sumados hasta la mitad de tu nivel)."],
    };

    private const string EpicBoon = "Don épico: una dote de don épico, o cualquier otra para la que califiques.";

    private static ClassProgression.Gain G(int level, string text, bool sub = false) => new(level, text, sub);

    internal static readonly IReadOnlyDictionary<string, ClassProgression.Gain[]> Gains = new Dictionary<string, ClassProgression.Gain[]>
    {
        ["barbarian"] =
        [
            G(2, "Sentido del peligro: ventaja en salvaciones de DES salvo que estés incapacitado."),
            G(2, "Ataque temerario: ventaja en tus ataques con FUE este turno; los ataques contra vos también la tienen."),
            G(3, Rage(3, 2)),
            G(3, "Conocimiento primigenio: una habilidad más de bárbaro; en furia, Acrobacias, Intimidación, Percepción, Sigilo y Supervivencia pueden ser pruebas de FUE."),
            G(3, "Senda del berserker, Frenesí: con ataque temerario en furia, el primer impacto con FUE del turno suma tantos d6 como tu daño de furia.", true),
            G(4, Mastery(3)),
            G(5, "Ataque adicional (2 ataques por acción)."),
            G(5, "Movimiento rápido: +10 pies de velocidad sin armadura pesada."),
            G(6, Rage(4, 2)),
            G(6, "Furia irracional: en furia sos inmune a hechizado y asustado.", true),
            G(7, "Instinto salvaje: ventaja en iniciativa."),
            G(7, "Abalanzarse instintivo: al entrar en furia te movés hasta la mitad de tu velocidad."),
            G(9, Rage(4, 3)),
            G(9, "Golpe brutal (1d10): con ataque temerario, renunciás a la ventaja en un ataque con FUE; si pega, +1d10 de daño y un efecto: golpe contundente o desjarretante."),
            G(10, Mastery(4)),
            G(10, "Represalia: si te daña una criatura a 5 pies, la atacás cuerpo a cuerpo como reacción.", true),
            G(11, "Furia implacable: si caés a 0 PV en furia, salvación de CON CD 10 (+5 cada vez) para quedar con el doble de tu nivel en PV."),
            G(12, Rage(5, 3)),
            G(13, "Golpe brutal (1d10): con ataque temerario, renunciás a la ventaja en un ataque con FUE; si pega, +1d10 de daño y un efecto: contundente, desjarretante, tambaleante o demoledor."),
            G(14, "Presencia intimidante: acción adicional, las criaturas que elijas a 30 pies salvan SAB o quedan asustadas 1 minuto (una vez por descanso largo).", true),
            G(15, "Furia persistente: al tirar iniciativa recuperás todas tus furias (una vez por descanso largo), y la furia dura 10 minutos sin mantenerla."),
            G(16, Rage(5, 4)),
            G(17, Rage(6, 4)),
            G(17, "Golpe brutal (2d10): con ataque temerario, renunciás a la ventaja en un ataque con FUE; si pega, +2d10 de daño y dos efectos distintos."),
            G(18, "Poder indomable: si una prueba o salvación de FUE te da menos que tu puntuación de FUE, usás la puntuación."),
            G(19, EpicBoon),
            G(20, "Campeón primigenio: +4 a FUE y CON (máximo 25)."),
        ],
        ["bard"] =
        [
            G(2, "Pericia: el doble de competencia en dos habilidades."),
            G(2, "Aprendiz de todo: sumás la mitad de tu competencia a las pruebas de habilidad sin competencia."),
            G(3, "Colegio del conocimiento: tres competencias en habilidades; Palabras cortantes, reacción para restar tu Inspiración bárdica al daño, la prueba o el ataque de una criatura.", true),
            G(5, BardicInspiration("d8")),
            G(5, "Fuente de inspiración: la Inspiración bárdica vuelve con un descanso corto, y podés gastar un espacio para recuperar un uso."),
            G(6, "Descubrimientos mágicos: dos conjuros de las listas de clérigo, druida o mago, siempre preparados.", true),
            G(7, "Contraencanto: reacción para repetir con ventaja una salvación fallada contra hechizado o asustado (vos o alguien a 30 pies)."),
            G(9, "Pericia: el doble de competencia en cuatro habilidades."),
            G(10, BardicInspiration("d10")),
            G(10, "Secretos mágicos: tus conjuros preparados pueden salir de las listas de bardo, clérigo, druida y mago."),
            G(14, "Habilidad sin par: si fallás una prueba o un ataque, sumás tu Inspiración bárdica (no se gasta si igual fallás).", true),
            G(15, BardicInspiration("d12")),
            G(18, "Inspiración superior: al tirar iniciativa recuperás Inspiración bárdica hasta tener 2."),
            G(19, EpicBoon),
            G(20, "Palabras de la creación: siempre tenés preparados Palabra de poder: curar y Palabra de poder: matar, que alcanzan a una segunda criatura a 10 pies."),
        ],
        ["cleric"] =
        [
            G(2, ChannelDivinity(2)),
            G(3, "Dominio de la vida: Discípulo de la vida (tus curaciones con espacio suman 2 + nivel del espacio), conjuros de dominio y Preservar la vida (Canalizar divinidad: repartís 5 × tu nivel en PV entre aliados maltrechos).", true),
            G(5, "Abrasar muertos vivientes: al expulsarlos, los que fallan reciben tantos d8 radiantes como tu modificador de SAB."),
            G(6, ChannelDivinity(3)),
            G(6, "Sanador bendito: al curar a otros con un espacio, recuperás 2 + nivel del espacio.", true),
            G(7, "Golpes benditos: Golpe divino (+1d8 necrótico o radiante una vez por turno con un arma) o Conjuros potentes (+SAB al daño de tus trucos)."),
            G(10, "Intervención divina: una vez por descanso largo, lanzás sin espacio un conjuro de clérigo de 5.º nivel o menos."),
            G(14, "Golpes benditos: Golpe divino de 2d8, o tus trucos dañinos dan PV temporales (2 × SAB)."),
            G(17, "Curación suprema: tus curaciones usan el máximo de cada dado.", true),
            G(18, ChannelDivinity(4)),
            G(19, EpicBoon),
            G(20, "Intervención divina mayor: tu Intervención divina puede ser Deseo (después, 2d4 descansos largos sin usarla)."),
        ],
        ["druid"] =
        [
            G(2, WildShape(2, "1/4", false)),
            G(2, "Compañero salvaje: gastás un espacio o una Forma salvaje para lanzar Encontrar familiar (feérico)."),
            G(3, "Círculo de la tierra: conjuros de círculo según el terreno que elegís en cada descanso largo; Ayuda de la tierra (gastás Forma salvaje: 2d6 necrótico a enemigos y 2d6 PV a un aliado).", true),
            G(4, WildShape(2, "1/2", false)),
            G(5, "Resurgimiento salvaje: un espacio te da una Forma salvaje, y una vez por descanso largo una Forma salvaje te da un espacio de 1.º."),
            G(6, WildShape(3, "1/2", false)),
            G(6, "Recuperación natural: un conjuro de círculo sin espacio por descanso largo, y espacios recuperados en un descanso corto (hasta la mitad de tu nivel).", true),
            G(7, "Furia elemental: Conjuros potentes (+SAB al daño de tus trucos) o Golpe primigenio (+1d8 de frío, fuego, rayo o trueno una vez por turno)."),
            G(8, WildShape(3, "1", true)),
            G(10, "Protección de la naturaleza: inmune a envenenado y resistencia según tu terreno.", true),
            G(14, "Santuario de la naturaleza: gastás Forma salvaje para crear un cubo de árboles que da media cobertura y tu resistencia a los aliados.", true),
            G(15, "Furia elemental: tus trucos llegan 300 pies más lejos, o Golpe primigenio de 2d8."),
            G(17, WildShape(4, "1", true)),
            G(18, "Conjuros bestiales: lanzás conjuros en Forma salvaje."),
            G(19, EpicBoon),
            G(20, "Archidruida: al tirar iniciativa sin Formas salvajes recuperás una, convertís Formas salvajes en espacios y envejecés más despacio."),
        ],
        ["fighter"] =
        [
            G(2, "Oleada de acción: una acción extra en tu turno (no la de Magia), una vez por descanso."),
            G(2, "Mente táctica: si fallás una prueba, gastás un Tomar aliento para sumarle 1d10."),
            G(3, "Campeón: Crítico mejorado (crítico con 19 o 20) y Atleta notable (ventaja en iniciativa y Atletismo; tras un crítico te movés media velocidad).", true),
            G(4, SecondWind(3)),
            G(4, Mastery(4)),
            G(5, "Ataque adicional (2 ataques por acción)."),
            G(5, "Cambio táctico: al usar Tomar aliento te movés media velocidad sin provocar ataques de oportunidad."),
            G(7, "Estilo de combate adicional: otra dote de estilo de combate.", true),
            G(9, "Indomable (1 uso): repetís una salvación fallada sumando tu nivel de guerrero, por descanso largo."),
            G(9, "Maestro táctico: con un arma que dominás, cambiás su maestría por Empujar, Debilitar o Ralentizar."),
            G(10, SecondWind(4)),
            G(10, Mastery(5)),
            G(10, "Guerrero heroico: en combate, si empezás tu turno sin Inspiración heroica, la ganás.", true),
            G(11, "Ataque adicional (3 ataques por acción)."),
            G(13, "Indomable (2 usos): repetís una salvación fallada sumando tu nivel de guerrero, por descanso largo."),
            G(13, "Ataques estudiados: si fallás un ataque, tenés ventaja en el próximo contra esa criatura."),
            G(15, "Crítico superior: crítico con 18 a 20.", true),
            G(16, Mastery(6)),
            G(17, "Oleada de acción (2 usos por descanso, uno por turno): una acción extra en tu turno (no la de Magia)."),
            G(17, "Indomable (3 usos): repetís una salvación fallada sumando tu nivel de guerrero, por descanso largo."),
            G(18, "Superviviente: ventaja en salvaciones de muerte (18 a 20 cuenta como 20) y, maltrecho, recuperás 5 + CON al empezar tu turno.", true),
            G(19, EpicBoon),
            G(20, "Ataque adicional (4 ataques por acción)."),
        ],
        ["monk"] =
        [
            G(2, UnarmoredMovement(10)),
            G(2, "Metabolismo asombroso: al tirar iniciativa recuperás toda tu concentración y PV (nivel + dado de artes marciales), una vez por descanso largo."),
            G(3, "Desviar ataques: reacción para reducir el daño contundente, cortante o perforante de un ataque en 1d10 + DES + nivel; si queda en 0, gastás 1 punto para devolverlo."),
            G(3, "Guerrero de la mano abierta: los golpes de tu Ráfaga de golpes pueden impedir ataques de oportunidad, empujar 15 pies o derribar.", true),
            G(4, "Caída lenta: reacción para reducir el daño por caída en 5 × tu nivel."),
            G(5, "Ataque adicional (2 ataques por acción)."),
            G(5, "Golpe aturdidor: 1 punto al pegar; salvación de CON o queda aturdido hasta tu próximo turno (si la pasa, velocidad a la mitad y ventaja contra él)."),
            G(5, MartialArts("1d8")),
            G(6, "Golpes potenciados: tus golpes desarmados pueden hacer daño de fuerza."),
            G(6, UnarmoredMovement(15)),
            G(6, "Plenitud corporal: acción adicional, recuperás el dado de artes marciales + SAB en PV (SAB veces por descanso largo).", true),
            G(7, "Evasión: sin daño si pasás una salvación de DES de mitad de daño, mitad si fallás."),
            G(9, "Movimiento acrobático: sin armadura, corrés por paredes y sobre líquidos en tu turno."),
            G(10, "Concentración elevada: Ráfaga de tres golpes, Defensa paciente con PV temporales y Paso del viento llevando a un aliado."),
            G(10, "Autorrestauración: al final de tu turno te quitás hechizado, asustado o envenenado; no te agotás por hambre o sed."),
            G(10, UnarmoredMovement(20)),
            G(11, MartialArts("1d10")),
            G(11, "Paso veloz: tras otra acción adicional, también usás Paso del viento.", true),
            G(13, "Desviar energía: Desviar ataques sirve contra cualquier tipo de daño."),
            G(14, "Superviviente disciplinado: competencia en todas las salvaciones; 1 punto para repetir una fallada."),
            G(14, UnarmoredMovement(25)),
            G(15, "Concentración perfecta: al tirar iniciativa sin usar Metabolismo asombroso, recuperás puntos hasta tener 4."),
            G(17, MartialArts("1d12")),
            G(17, "Palma temblorosa: 4 puntos al pegar desarmado; al terminar las vibraciones, salvación de CON o 10d12 de fuerza (mitad si la pasa).", true),
            G(18, "Defensa superior: 3 puntos para resistencia a todo daño salvo fuerza por 1 minuto."),
            G(18, UnarmoredMovement(30)),
            G(19, EpicBoon),
            G(20, "Cuerpo y mente: +4 a DES y SAB (máximo 25)."),
        ],
        ["paladin"] =
        [
            G(2, "Estilo de combate: una dote de estilo de combate, o Guerrero bendecido (dos trucos de clérigo)."),
            G(2, "Castigo del paladín: siempre tenés preparado Castigo divino y lo lanzás una vez sin espacio por descanso largo."),
            G(3, PaladinChannel(2)),
            G(3, "Juramento de devoción: conjuros de juramento y Arma sagrada (Canalizar divinidad: +CAR al ataque con tu arma y daño radiante por 10 minutos).", true),
            G(5, "Ataque adicional (2 ataques por acción)."),
            G(5, "Corcel fiel: siempre tenés preparado Encontrar montura y lo lanzás una vez sin espacio por descanso largo."),
            G(6, "Aura de protección: vos y tus aliados a 10 pies suman tu CAR (mínimo +1) a las salvaciones."),
            G(7, "Aura de devoción: inmunidad a hechizado en tu aura.", true),
            G(9, "Abjurar enemigos: Canalizar divinidad para asustar a tantas criaturas a 60 pies como tu CAR (salvación de SAB)."),
            G(10, "Aura de valor: inmunidad a asustado en tu aura."),
            G(11, PaladinChannel(3)),
            G(11, "Golpes radiantes: tus ataques cuerpo a cuerpo hacen 1d8 radiante extra."),
            G(14, "Toque restaurador: Imposición de manos también quita cegado, hechizado, ensordecido, asustado, paralizado o aturdido (5 PV cada uno)."),
            G(15, "Castigo protector: al lanzar Castigo divino, vos y tus aliados tienen media cobertura en tu aura.", true),
            G(18, "Aura de protección: vos y tus aliados a 30 pies suman tu CAR (mínimo +1) a las salvaciones."),
            G(19, EpicBoon),
            G(20, "Nimbo sagrado: acción adicional; 10 minutos de ventaja contra infernales y no muertos, daño radiante a los enemigos en tu aura y luz brillante.", true),
        ],
        ["ranger"] =
        [
            G(2, "Explorador hábil: pericia en una habilidad y dos idiomas."),
            G(2, "Estilo de combate: una dote de estilo de combate, o Guerrero druídico (dos trucos de druida)."),
            G(3, "Cazador: Saber del cazador (con Marca del cazador conocés inmunidades, resistencias y vulnerabilidades) y Presa del cazador (Asesino de colosos o Destructor de hordas).", true),
            G(5, "Ataque adicional (2 ataques por acción)."),
            G(5, FavoredEnemy(3)),
            G(6, "Vagabundeo: +10 pies de velocidad sin armadura pesada, y velocidad de trepar y nadar igual."),
            G(7, "Tácticas defensivas: Escapar de la horda (desventaja en ataques de oportunidad contra vos) o Defensa contra ataques múltiples.", true),
            G(9, "Pericia: dos habilidades más."),
            G(9, FavoredEnemy(4)),
            G(10, "Incansable: acción de Magia para darte 1d8 + SAB en PV temporales (SAB veces por descanso largo); un descanso corto te quita un nivel de agotamiento."),
            G(11, "Presa del cazador superior: el daño extra de tu Marca del cazador alcanza a otra criatura a 30 pies.", true),
            G(13, "Cazador implacable: el daño no rompe tu concentración en Marca del cazador."),
            G(13, FavoredEnemy(5)),
            G(14, "Velo de la naturaleza: acción adicional, invisible hasta el final de tu próximo turno (SAB veces por descanso largo)."),
            G(15, "Defensa del cazador superior: reacción para resistir el daño recibido y ese tipo hasta el final del turno.", true),
            G(17, "Cazador preciso: ventaja en ataques contra la criatura de tu Marca del cazador."),
            G(17, FavoredEnemy(6)),
            G(18, "Sentidos salvajes: vista ciega de 30 pies."),
            G(19, EpicBoon),
            G(20, "Asesino de enemigos: el dado de tu Marca del cazador es d10."),
        ],
        ["rogue"] =
        [
            G(2, "Acción astuta: Correr, Destrabarte o Esconderte como acción adicional."),
            G(3, "Puntería firme: acción adicional para tener ventaja en tu próximo ataque si no te moviste; tu velocidad queda en 0."),
            G(3, "Ladrón: Manos rápidas (Juego de manos, herramientas o un objeto como acción adicional) y Trabajo en altura (velocidad de trepar; saltás con DES).", true),
            G(5, "Golpe astuto: renunciás a dados del Ataque furtivo para envenenar, derribar o retirarte."),
            G(5, "Esquiva asombrosa: reacción para recibir la mitad del daño de un ataque que ves."),
            G(6, "Pericia: el doble de competencia en cuatro habilidades."),
            G(7, "Evasión: sin daño si pasás una salvación de DES de mitad de daño, mitad si fallás."),
            G(7, "Talento confiable: en pruebas con competencia, un 9 o menos en el d20 cuenta como 10."),
            G(9, "Sigilo supremo: con el Golpe astuto Ataque sigiloso (1d6) seguís invisible tras atacar escondido si terminás con cobertura.", true),
            G(11, "Golpe astuto mejorado: hasta dos efectos de Golpe astuto por ataque."),
            G(13, "Usar objetos mágicos: hasta cuatro sintonizaciones, cargas que a veces no se gastan y cualquier pergamino de conjuro.", true),
            G(14, "Golpes taimados: el Golpe astuto suma aturdir, noquear y oscurecer."),
            G(15, "Mente escurridiza: competencia en salvaciones de SAB y CAR."),
            G(17, "Reflejos de ladrón: dos turnos en la primera ronda de cada combate.", true),
            G(18, "Elusivo: ningún ataque tiene ventaja contra vos salvo que estés incapacitado."),
            G(19, EpicBoon),
            G(20, "Golpe de suerte: convertís una prueba d20 fallada en un 20, una vez por descanso."),
        ],
        ["sorcerer"] =
        [
            G(2, "Metamagia (2 opciones): gastás puntos de hechicería para modificar tus conjuros."),
            G(3, "Hechicería dracónica: Resiliencia dracónica (+3 PV y +1 por nivel, ya sumados; sin armadura, CA 10 + DES + CAR) y conjuros dracónicos siempre preparados.", true),
            G(5, "Restauración hechicera: tras un descanso corto recuperás puntos de hechicería hasta la mitad de tu nivel, una vez por descanso largo."),
            G(6, "Afinidad elemental: resistencia a un tipo de daño de dragón y +CAR al daño de tus conjuros de ese tipo.", true),
            G(7, "Hechicería encarnada: Hechicería innata por 2 puntos, y dos opciones de metamagia por conjuro mientras está activa."),
            G(10, "Metamagia (4 opciones): gastás puntos de hechicería para modificar tus conjuros."),
            G(14, "Alas de dragón: acción adicional, velocidad de vuelo de 60 pies por 1 hora (una vez por descanso largo o por 3 puntos).", true),
            G(17, "Metamagia (6 opciones): gastás puntos de hechicería para modificar tus conjuros."),
            G(18, "Compañero dracónico: Invocar dragón sin componente material, una vez sin espacio y sin concentración.", true),
            G(19, EpicBoon),
            G(20, "Apoteosis arcana: con Hechicería innata activa, una metamagia gratis por turno."),
        ],
        ["warlock"] =
        [
            G(2, Invocations(3)),
            G(2, "Astucia mágica: rito de 1 minuto para recuperar la mitad de tus espacios de pacto, una vez por descanso largo."),
            G(3, "Patrón infernal: Bendición del oscuro (al dejar a un enemigo en 0 PV, ganás CAR + nivel en PV temporales) y conjuros infernales siempre preparados.", true),
            G(5, Invocations(5)),
            G(6, "La suerte del oscuro: sumás 1d10 a una prueba o salvación (CAR veces por descanso largo).", true),
            G(7, Invocations(6)),
            G(9, Invocations(7)),
            G(9, "Contactar al patrón: siempre tenés preparado Contactar con otro plano y lo lanzás sin espacio una vez por descanso largo."),
            G(10, "Resiliencia infernal: resistencia a un tipo de daño (salvo fuerza) que elegís en cada descanso.", true),
            G(11, MysticArcanum("6.º")),
            G(12, Invocations(8)),
            G(13, MysticArcanum("6.º y 7.º")),
            G(14, "Lanzar a través del infierno: una vez por turno al pegar, salvación de CAR o 8d10 psíquico e incapacitado (una vez por descanso largo).", true),
            G(15, Invocations(9)),
            G(15, MysticArcanum("6.º, 7.º y 8.º")),
            G(17, MysticArcanum("6.º, 7.º, 8.º y 9.º")),
            G(18, Invocations(10)),
            G(19, EpicBoon),
            G(20, "Maestro sobrenatural: tu Astucia mágica recupera todos tus espacios de pacto."),
        ],
        ["wizard"] =
        [
            G(2, "Erudito: pericia en Arcanos, Historia, Investigación, Medicina, Naturaleza o Religión."),
            G(3, "Evocador: Sabio de la evocación (dos evocaciones gratis en tu libro, y una más con cada nivel de espacio nuevo) y Truco potente (mitad de daño aunque fallen o salven).", true),
            G(5, "Memorizar conjuro: tras un descanso corto cambiás un conjuro preparado por otro de tu libro."),
            G(6, "Esculpir conjuros: 1 + el nivel del conjuro criaturas que elijas salvan sin daño tus evocaciones.", true),
            G(10, "Evocación potenciada: sumás INT al daño de tus evocaciones de mago.", true),
            G(14, "Sobrecanalizar: daño máximo con un conjuro de 1.º a 5.º nivel (repetirlo antes de un descanso largo te daña).", true),
            G(18, "Dominio de conjuros: un conjuro de 1.º y uno de 2.º a voluntad."),
            G(19, EpicBoon),
            G(20, "Conjuros distintivos: dos conjuros de 3.º siempre preparados, cada uno una vez sin espacio por descanso."),
        ],
    };

    private static string Rage(int uses, int damage) =>
        $"Furia ({uses} por descanso largo, una vuelve con descanso corto): acción adicional, sin armadura pesada; resistencia a daño contundente, cortante y perforante, +{damage} al daño con FUE y ventaja en pruebas y salvaciones de FUE.";

    private static string Mastery(int kinds) => $"Maestría con armas ({kinds}): usás la propiedad de maestría de {kinds} tipos de armas.";

    private static string BardicInspiration(string die) =>
        $"Inspiración bárdica ({die}): acción adicional, un aliado a 60 pies suma el dado a una prueba d20 que falle. Usos: tu modificador de CAR por descanso largo.";

    private static string ChannelDivinity(int uses) =>
        $"Canalizar divinidad ({uses} por descanso largo, una vuelve con descanso corto): Chispa divina (cura o daña 1d8 + SAB), Expulsar muertos vivientes y los poderes de tu dominio.";

    private static string PaladinChannel(int uses) =>
        $"Canalizar divinidad ({uses} por descanso largo, una vuelve con descanso corto): Sentido divino y los poderes de tu juramento.";

    private static string WildShape(int uses, string challenge, bool fly) =>
        $"Forma salvaje ({uses} usos, uno vuelve con descanso corto): acción adicional, te transformás en una bestia que conocés (VD hasta {challenge}{(fly ? "" : ", sin vuelo")}).";

    private static string SecondWind(int uses) => $"Tomar aliento ({uses} usos, uno vuelve con descanso corto): acción adicional, recuperás 1d10 + tu nivel en PV.";

    private static string MartialArts(string die) =>
        $"Artes marciales ({die}): con armas de monje o desarmado usás DES y ese dado; un golpe desarmado extra como acción adicional.";

    private static string UnarmoredMovement(int feet) => $"Movimiento sin armadura: +{feet} pies de velocidad sin armadura ni escudo.";

    private static string FavoredEnemy(int uses) =>
        $"Enemigo predilecto: siempre tenés preparado Marca del cazador y lo lanzás {uses} veces sin gastar espacio por descanso largo.";

    private static string Invocations(int count) => $"Invocaciones sobrenaturales ({count}): poderes a elección, como un Pacto del tomo, de la cadena o del filo.";

    private static string MysticArcanum(string levels) => $"Arcano místico: un conjuro de {levels} nivel, cada uno una vez por descanso largo.";

    /// <summary>Lines that change with every level, or almost: focus points, sorcery points and sneak attack.</summary>
    internal static IEnumerable<string> Counters(string classId, int level)
    {
        if (classId == "monk" && level >= 2)
            yield return $"Concentración ({level} puntos, vuelven con descanso corto): Ráfaga de golpes, Defensa paciente y Paso del viento.";
        if (classId == "sorcerer" && level >= 2)
            yield return $"Fuente de magia ({level} puntos de hechicería): convertís puntos en espacios de conjuro y al revés.";
        if (classId == "rogue")
            yield return $"Ataque furtivo ({(level + 1) / 2}d6): una vez por turno, con un arma sutil o a distancia, con ventaja o con un aliado al lado del objetivo.";
    }

    // ---- Spells ----

    private static readonly int[] FullPrepared = [4, 5, 6, 7, 9, 10, 11, 12, 14, 15, 16, 16, 17, 17, 18, 18, 19, 20, 21, 22];
    private static readonly int[] HalfPrepared = [2, 3, 4, 5, 6, 6, 7, 7, 9, 9, 10, 10, 11, 11, 12, 12, 14, 14, 15, 15];
    private static readonly int[] SorcererPrepared = [2, 4, 6, 7, 9, 10, 11, 12, 14, 15, 16, 16, 17, 17, 18, 18, 19, 20, 21, 22];
    private static readonly int[] WarlockPrepared = [2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15];
    private static readonly int[] WizardPrepared = [4, 5, 6, 7, 9, 10, 11, 12, 14, 15, 16, 16, 17, 18, 19, 21, 22, 23, 24, 25];

    /// <summary>The spells a class has prepared at a level in 2024: a fixed number from the class table.</summary>
    public static int PreparedSpells(string classId, int level)
    {
        var i = Math.Clamp(level, 1, 20) - 1;
        return classId switch
        {
            "bard" or "cleric" or "druid" => FullPrepared[i],
            "paladin" or "ranger" => HalfPrepared[i],
            "sorcerer" => SorcererPrepared[i],
            "warlock" => WarlockPrepared[i],
            "wizard" => WizardPrepared[i],
            _ => 0,
        };
    }

    // ---- Starting equipment ----

    private const string Explorer = "paquete de explorador (mochila, saco de dormir, 2 frascos de aceite, 10 raciones, 15 m de cuerda de cáñamo, yesquero, 10 antorchas y odre)";
    private const string Dungeoneer = "paquete de mazmorras (mochila, abrojos, palanca, 2 frascos de aceite, 10 raciones, 15 m de cuerda de cáñamo, yesquero, 10 antorchas y odre)";
    private const string Entertainer = "paquete de artista (mochila, saco de dormir, campanilla, 3 linternas, 2 disfraces, espejo, 8 frascos de aceite, 9 raciones, yesquero y odre)";
    private const string Priest = "paquete de sacerdote (mochila, manta, agua bendita, lámpara, 7 raciones, túnica y yesquero)";
    private const string Burglar = "paquete de ladrón (mochila, 1000 bolitas de metal, campanilla, 10 velas, palanca, linterna sorda, 7 frascos de aceite, 5 raciones, 15 m de cuerda de cáñamo, yesquero y odre)";
    private const string Scholar = "paquete de erudito (mochila, libro, tinta, pluma, lámpara, 10 frascos de aceite, 10 hojas de pergamino y yesquero)";

    private static GearOption A(string items, int gold) => new("Opción A", items, Gold: gold);

    private static GearOption Gold(string label, int gold) => new(label, "", Gold: gold);

    /// <summary>The 2024 starting equipment: package A (items and some gold) or only gold, and the fighter's middle option.</summary>
    internal static readonly IReadOnlyDictionary<string, ClassGear> ClassGear = new Dictionary<string, ClassGear>
    {
        ["barbarian"] = new([[A($"gran hacha, 4 hachas de mano, {Explorer}", 15), Gold("Opción B: 75 po", 75)]], ""),
        ["bard"] = new([[A($"armadura de cuero, 2 dagas, un instrumento musical (laúd), {Entertainer}", 19), Gold("Opción B: 90 po", 90)]], ""),
        ["cleric"] = new([[A($"camisote de mallas, escudo, maza, símbolo sagrado, {Priest}", 7), Gold("Opción B: 110 po", 110)]], ""),
        ["druid"] = new([[A($"armadura de cuero, escudo, hoz, canalizador druídico (bastón), {Explorer}, útiles de herborista", 9), Gold("Opción B: 50 po", 50)]], ""),
        ["fighter"] = new(
        [[
            A($"cota de mallas, mandoble, mangual, 8 jabalinas, {Dungeoneer}", 4),
            new("Opción B", $"cuero tachonado, cimitarra, espada corta, arco largo, carcaj con 20 flechas, {Dungeoneer}", Gold: 11),
            Gold("Opción C: 155 po", 155),
        ]], ""),
        ["monk"] = new([[A($"lanza, 5 dagas, herramientas de artesano o un instrumento musical, {Explorer}", 11), Gold("Opción B: 50 po", 50)]], ""),
        ["paladin"] = new([[A($"cota de mallas, escudo, espada larga, 6 jabalinas, símbolo sagrado, {Priest}", 9), Gold("Opción B: 150 po", 150)]], ""),
        ["ranger"] = new([[A($"cuero tachonado, cimitarra, espada corta, arco largo, carcaj con 20 flechas, canalizador druídico (ramita de muérdago), {Explorer}", 7), Gold("Opción B: 150 po", 150)]], ""),
        ["rogue"] = new([[A($"armadura de cuero, 2 dagas, espada corta, arco corto, carcaj con 20 flechas, herramientas de ladrón, {Burglar}", 8), Gold("Opción B: 100 po", 100)]], ""),
        ["sorcerer"] = new([[A($"lanza, 2 dagas, canalizador arcano (cristal), {Dungeoneer}", 28), Gold("Opción B: 50 po", 50)]], ""),
        ["warlock"] = new([[A($"armadura de cuero, hoz, 2 dagas, canalizador arcano (orbe), libro de saber oculto, {Scholar}", 15), Gold("Opción B: 100 po", 100)]], ""),
        ["wizard"] = new([[A($"2 dagas, canalizador arcano (bastón), túnica, libro de conjuros, {Scholar}", 5), Gold("Opción B: 55 po", 55)]], ""),
    };

    /// <summary>A background's starting equipment choice: its items and some gold, or 50 gold pieces. The SRD's four only.</summary>
    public static IReadOnlyList<GearOption>? BackgroundGear(string? background) => FindBackground(background)?.Gear is { } gear
        ? [new($"{gear.Label}: equipo", gear.Items, Gold: gear.Gold), Gold($"{gear.Label}: 50 po", 50)]
        : null;
}
