using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>
/// What a class gains from level 2 to 20 (SRD 5.1, with the SRD's one subclass per class, or the 2024 rules of SRD 5.2 from
/// <see cref="Rules2024"/>), so a character made at a higher starting level gets its features, spell slots and ability score
/// improvements, not just more hit points.
/// </summary>
public static class ClassProgression
{
    /// <summary>
    /// A feature line gained at a level. A later line with the same name (the text before "(" or ":") replaces the earlier
    /// one. <paramref name="Sub"/> marks the SRD subclass's lines, left out when the player picks another subclass.
    /// </summary>
    internal sealed record Gain(int Level, string Text, bool Sub = false);

    /// <summary>The SRD's subclass for a class (in Spanish, and in English as the model may write it), and the level it is chosen at.</summary>
    public sealed record SubclassInfo(string Name, string EnglishName, int Level, string Summary);

    private static readonly IReadOnlyDictionary<string, SubclassInfo> SrdSubclasses = new Dictionary<string, SubclassInfo>
    {
        ["barbarian"] = new("Senda del berserker", "Path of the Berserker", 3, "Furia desatada: ataques extra a cambio de agotamiento."),
        ["bard"] = new("Colegio del conocimiento", "College of Lore", 3, "Más habilidades, más conjuros y palabras que hacen fallar al enemigo."),
        ["cleric"] = new("Dominio de la vida", "Life Domain", 1, "El mejor sanador: armadura pesada y curaciones potenciadas."),
        ["druid"] = new("Círculo de la tierra", "Circle of the Land", 2, "Más conjuros según el terreno y recuperación de espacios."),
        ["fighter"] = new("Campeón", "Champion", 3, "Críticos más seguidos y un cuerpo a prueba de todo."),
        ["monk"] = new("Tradición de la mano abierta", "Way of the Open Hand", 3, "Golpes que derriban y empujan, y la palma temblorosa."),
        ["paladin"] = new("Juramento de devoción", "Oath of Devotion", 3, "Arma sagrada y auras que protegen al grupo."),
        ["ranger"] = new("Cazador", "Hunter", 3, "Daño extra a presas heridas y defensa contra hordas."),
        ["rogue"] = new("Ladrón", "Thief", 3, "Manos rápidas, trepar y usar cualquier objeto mágico."),
        ["sorcerer"] = new("Linaje dracónico", "Draconic Bloodline", 1, "Sangre de dragón: más vida, escamas y alas."),
        ["warlock"] = new("El infernal", "The Fiend", 1, "Un patrón infernal: vida temporal y fuego."),
        ["wizard"] = new("Escuela de evocación", "School of Evocation", 2, "Conjuros de daño que no tocan a los aliados."),
    };

    public static SubclassInfo? SrdSubclass(string classId, RulesEdition edition = RulesEdition.Classic2014) =>
        (edition == RulesEdition.Revised2024 ? Rules2024.SrdSubclasses : SrdSubclasses).GetValueOrDefault(classId);

    /// <summary>
    /// The Player's Handbook's other subclasses, by name only: their rules are not in the SRD and are not open content, so
    /// the app never carries their text. The summaries are the app's own one-line descriptions to help pick; the DM applies
    /// the features. The English name tells the DM which one it is.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, SubclassInfo[]> HandbookSubclasses = new Dictionary<string, SubclassInfo[]>
    {
        ["barbarian"] =
        [
            new("Senda del guerrero totémico", "Path of the Totem Warrior", 3, "Un espíritu animal (oso, águila, lobo) guía tu furia."),
        ],
        ["bard"] =
        [
            new("Colegio del valor", "College of Valor", 3, "Bardo de batalla: armadura media, escudo e inspiración que protege."),
        ],
        ["cleric"] =
        [
            new("Dominio del conocimiento", "Knowledge Domain", 1, "Saber y secretos: idiomas, habilidades y leer pensamientos."),
            new("Dominio de la luz", "Light Domain", 1, "Fuego y luz radiante; un destello que hace fallar al enemigo."),
            new("Dominio de la naturaleza", "Nature Domain", 1, "Armadura pesada, un truco de druida y poder sobre bestias y plantas."),
            new("Dominio de la tempestad", "Tempest Domain", 1, "Trueno y relámpago; castiga a quien te golpea."),
            new("Dominio del engaño", "Trickery Domain", 1, "Sigilo, engaños y un doble ilusorio."),
            new("Dominio de la guerra", "War Domain", 1, "Armas marciales, armadura pesada y golpes bendecidos."),
        ],
        ["druid"] =
        [
            new("Círculo de la luna", "Circle of the Moon", 2, "Formas salvajes más fuertes, para pelear como bestia."),
        ],
        ["fighter"] =
        [
            new("Maestro de batalla", "Battle Master", 3, "Maniobras tácticas con dados de superioridad."),
            new("Caballero arcano", "Eldritch Knight", 3, "Guerrero con conjuros, sobre todo de protección y daño."),
        ],
        ["monk"] =
        [
            new("Tradición de la sombra", "Way of Shadow", 3, "Oscuridad, silencio y saltos de sombra en sombra."),
            new("Tradición de los cuatro elementos", "Way of the Four Elements", 3, "El ki se vuelve fuego, agua, aire y tierra."),
        ],
        ["paladin"] =
        [
            new("Juramento de los antiguos", "Oath of the Ancients", 3, "Defensor de la vida y la luz; resiste la magia."),
            new("Juramento de venganza", "Oath of Vengeance", 3, "Persigue sin descanso a un enemigo jurado."),
        ],
        ["ranger"] =
        [
            new("Señor de las bestias", "Beast Master", 3, "Pelea junto a un compañero animal."),
        ],
        ["rogue"] =
        [
            new("Asesino", "Assassin", 3, "Golpes letales a quien todavía no actuó, y disfraces."),
            new("Embaucador arcano", "Arcane Trickster", 3, "Ilusiones, encantamientos y una mano mágica invisible."),
        ],
        ["sorcerer"] =
        [
            new("Magia salvaje", "Wild Magic", 1, "Magia caótica que a veces se desborda sin aviso."),
        ],
        ["warlock"] =
        [
            new("La archifata", "The Archfey", 1, "Un patrón feérico: hechizar, asustar y esfumarse."),
            new("El gran antiguo", "The Great Old One", 1, "Un patrón de más allá de las estrellas: telepatía y locura."),
        ],
        ["wizard"] =
        [
            new("Escuela de abjuración", "School of Abjuration", 2, "Protecciones y una barrera que absorbe daño."),
            new("Escuela de conjuración", "School of Conjuration", 2, "Invocar criaturas y objetos, y teletransportarse."),
            new("Escuela de adivinación", "School of Divination", 2, "Ver lo que viene: tiradas guardadas que reemplazan otras."),
            new("Escuela de encantamiento", "School of Enchantment", 2, "Hechizar y manipular mentes."),
            new("Escuela de ilusión", "School of Illusion", 2, "Ilusiones más fuertes, que pueden volverse reales."),
            new("Escuela de nigromancia", "School of Necromancy", 2, "Muertos vivientes más fuertes y vida robada al matar."),
            new("Escuela de transmutación", "School of Transmutation", 2, "Cambiar la materia y una piedra de transmutación."),
        ],
    };

    /// <summary>The Player's Handbook's subclasses of a class other than the SRD's, to pick by name.</summary>
    public static IReadOnlyList<SubclassInfo> HandbookSubclassOptions(string classId, RulesEdition edition = RulesEdition.Classic2014) =>
        (edition == RulesEdition.Revised2024 ? Rules2024.HandbookSubclasses : HandbookSubclasses).GetValueOrDefault(classId) ?? [];

    /// <summary>A Player's Handbook subclass by its Spanish or English name, whatever the case or accents.</summary>
    public static SubclassInfo? FindHandbookSubclass(string classId, string? name, RulesEdition edition = RulesEdition.Classic2014)
    {
        var wanted = Weapons.Normalize((name ?? "").Trim());
        return wanted.Length == 0 ? null
            : HandbookSubclassOptions(classId, edition).FirstOrDefault(s => Weapons.Normalize(s.Name) == wanted || Weapons.Normalize(s.EnglishName) == wanted);
    }

    /// <summary>The subclass as it goes on the sheet: a known one by its Spanish name, anything else as written.</summary>
    public static string SubclassName(string classId, string? subclass, RulesEdition edition = RulesEdition.Classic2014) =>
        IsSrdSubclass(classId, subclass, edition) ? SrdSubclass(classId, edition)?.Name ?? ""
        : FindHandbookSubclass(classId, subclass, edition)?.Name ?? subclass!.Trim();

    /// <summary>Whether the subclass is the SRD's (what an empty name means too), so the app knows its features.</summary>
    public static bool IsSrdSubclass(string classId, string? subclass, RulesEdition edition = RulesEdition.Classic2014) =>
        string.IsNullOrWhiteSpace(subclass)
        || string.Equals(subclass.Trim(), SrdSubclass(classId, edition)?.Name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(subclass.Trim(), SrdSubclass(classId, edition)?.EnglishName, StringComparison.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, Gain[]> Gains = new Dictionary<string, Gain[]>
    {
        ["barbarian"] =
        [
            new(2, "Ataque temerario: ventaja en tus ataques de FUE cuerpo a cuerpo este turno; los ataques contra vos también la tienen."),
            new(2, "Sentido del peligro: ventaja en salvaciones de DES contra efectos que ves."),
            new(3, Rage("3", 2)),
            new(3, "Senda del berserker, Frenesí: en furia, un ataque cuerpo a cuerpo extra como acción adicional; al terminar, un nivel de agotamiento.", Sub: true),
            new(5, "Ataque adicional (2 ataques por acción)."),
            new(5, "Movimiento rápido: +10 pies de velocidad sin armadura pesada."),
            new(6, Rage("4", 2)),
            new(6, "Furia irracional: en furia no te pueden hechizar ni asustar.", Sub: true),
            new(7, "Instinto salvaje: ventaja en iniciativa; si te sorprenden, igual actuás si entrás en furia."),
            new(9, Rage("4", 3)),
            new(9, "Crítico brutal (1 dado extra): en un crítico cuerpo a cuerpo sumás dados de daño del arma."),
            new(10, "Presencia intimidante: acción para asustar a una criatura (salvación de SAB).", Sub: true),
            new(11, "Furia implacable: si caés a 0 PV en furia, salvación de CON CD 10 (+5 cada vez) para quedar en 1."),
            new(12, Rage("5", 3)),
            new(13, "Crítico brutal (2 dados extra): en un crítico cuerpo a cuerpo sumás dados de daño del arma."),
            new(14, "Represalia: si te daña una criatura a 5 pies, la atacás como reacción.", Sub: true),
            new(15, "Furia persistente: la furia solo termina si caés inconsciente o la terminás vos."),
            new(16, Rage("5", 4)),
            new(17, Rage("6", 4)),
            new(17, "Crítico brutal (3 dados extra): en un crítico cuerpo a cuerpo sumás dados de daño del arma."),
            new(18, "Poder indomable: si una prueba de FUE te da menos que tu puntuación de FUE, usás la puntuación."),
            new(20, Rage("ilimitadas", 4)),
            new(20, "Campeón primigenio: +4 a FUE y CON (máximo 24)."),
        ],
        ["bard"] =
        [
            new(2, "Aprendiz de todo: sumás la mitad de tu competencia a las pruebas sin competencia."),
            new(2, "Canción de descanso (d6): en un descanso corto, tus aliados recuperan d6 PV extra."),
            new(3, "Colegio del conocimiento: tres competencias más; Palabras cortantes, reacción para restar tu Inspiración bárdica a una tirada enemiga.", Sub: true),
            new(3, "Pericia: el doble de competencia en dos habilidades."),
            new(5, BardicInspiration("d8")),
            new(5, "Fuente de inspiración: la Inspiración bárdica vuelve con un descanso corto."),
            new(6, "Contraencanto: acción para dar ventaja contra el miedo y el hechizo a los cercanos."),
            new(6, "Secretos mágicos adicionales: dos conjuros de cualquier clase.", Sub: true),
            new(9, "Canción de descanso (d8): en un descanso corto, tus aliados recuperan d8 PV extra."),
            new(10, BardicInspiration("d10")),
            new(10, "Pericia: el doble de competencia en cuatro habilidades."),
            new(10, "Secretos mágicos: dos conjuros de cualquier clase (dos más a niveles 14 y 18)."),
            new(13, "Canción de descanso (d10): en un descanso corto, tus aliados recuperan d10 PV extra."),
            new(14, "Habilidad sin par: sumás tu Inspiración bárdica a tus propias pruebas.", Sub: true),
            new(15, BardicInspiration("d12")),
            new(17, "Canción de descanso (d12): en un descanso corto, tus aliados recuperan d12 PV extra."),
            new(20, "Inspiración superior: si empezás el combate sin usos de Inspiración bárdica, recuperás uno."),
        ],
        ["cleric"] =
        [
            new(1, "Dominio divino (vida): competencia en armadura pesada; Discípulo de la vida, tus curaciones suman 2 + el nivel del conjuro.", Sub: true),
            new(2, ChannelDivinity(1)),
            new(2, "Preservar la vida: con Canalizar divinidad curás 5 × tu nivel repartido entre aliados.", Sub: true),
            new(5, "Destruir muertos vivientes (VD 1/2): los que expulsás y no superan ese VD se destruyen."),
            new(6, ChannelDivinity(2)),
            new(6, "Sanador bendito: al curar a otro con un conjuro, vos recuperás 2 + el nivel del conjuro.", Sub: true),
            new(8, "Destruir muertos vivientes (VD 1): los que expulsás y no superan ese VD se destruyen."),
            new(8, "Golpe divino (1d8 radiante): una vez por turno al pegar con un arma.", Sub: true),
            new(10, "Intervención divina: pedís ayuda a tu dios; funciona si sacás tu nivel o menos en un d100."),
            new(11, "Destruir muertos vivientes (VD 2): los que expulsás y no superan ese VD se destruyen."),
            new(14, "Destruir muertos vivientes (VD 3): los que expulsás y no superan ese VD se destruyen."),
            new(14, "Golpe divino (2d8 radiante): una vez por turno al pegar con un arma.", Sub: true),
            new(17, "Destruir muertos vivientes (VD 4): los que expulsás y no superan ese VD se destruyen."),
            new(17, "Curación suprema: tus curaciones dan el máximo de cada dado.", Sub: true),
            new(18, ChannelDivinity(3)),
            new(20, "Intervención divina: tu dios responde siempre (una vez por semana)."),
        ],
        ["druid"] =
        [
            new(2, "Forma salvaje (VD 1/4, sin nadar ni volar): dos veces por descanso corto, te convertís en una bestia."),
            new(2, "Círculo de la tierra: un truco extra; Recuperación natural, en un descanso corto recuperás espacios por la mitad de tu nivel.", Sub: true),
            new(3, "Conjuros de círculo: siempre preparados, según tu terreno.", Sub: true),
            new(4, "Forma salvaje (VD 1/2, sin volar): dos veces por descanso corto, te convertís en una bestia."),
            new(6, "Paso de la tierra: el terreno difícil no mágico no te frena; ventaja contra plantas mágicas.", Sub: true),
            new(8, "Forma salvaje (VD 1): dos veces por descanso corto, te convertís en una bestia."),
            new(10, "Custodia de la naturaleza: inmune a veneno y enfermedad; elementales y feéricos no te hechizan ni asustan.", Sub: true),
            new(14, "Santuario natural: bestias y plantas dudan en atacarte (salvación de SAB).", Sub: true),
            new(18, "Cuerpo atemporal: envejecés diez veces más lento."),
            new(18, "Conjuros bestiales: lanzás conjuros en forma salvaje."),
            new(20, "Archidruida: forma salvaje sin límite de usos."),
        ],
        ["fighter"] =
        [
            new(2, "Acción súbita (1 por descanso): una acción extra en tu turno."),
            new(3, "Crítico mejorado (19 o 20): Campeón, hacés crítico con 19 o 20.", Sub: true),
            new(5, "Ataque adicional (2 ataques por acción)."),
            new(7, "Atleta notable: sumás la mitad de tu competencia a pruebas de FUE, DES y CON sin competencia.", Sub: true),
            new(9, "Indomable (1 por descanso largo): repetís una salvación fallida."),
            new(10, "Estilo de combate adicional.", Sub: true),
            new(11, "Ataque adicional (3 ataques por acción)."),
            new(13, "Indomable (2 por descanso largo): repetís una salvación fallida."),
            new(15, "Crítico mejorado (18 a 20): Campeón, hacés crítico con 18, 19 o 20.", Sub: true),
            new(17, "Acción súbita (2 por descanso, una por turno): una acción extra en tu turno."),
            new(17, "Indomable (3 por descanso largo): repetís una salvación fallida."),
            new(18, "Superviviente: al empezar tu turno con la mitad de PV o menos, recuperás 5 + CON.", Sub: true),
            new(20, "Ataque adicional (4 ataques por acción)."),
        ],
        ["monk"] =
        [
            new(2, "Movimiento sin armadura (+10 pies)."),
            new(3, "Tradición de la mano abierta: tu Ráfaga de golpes puede derribar, empujar o impedir reacciones.", Sub: true),
            new(3, "Desviar proyectiles: reacción para reducir el daño de un proyectil."),
            new(4, "Caída lenta: reacción para reducir el daño por caída en 5 × tu nivel."),
            new(5, MartialArts("1d6")),
            new(5, "Ataque adicional (2 ataques por acción)."),
            new(5, "Golpe aturdidor: 1 ki, salvación de CON o queda aturdido."),
            new(6, "Movimiento sin armadura (+15 pies)."),
            new(6, "Golpes potenciados por ki: tus golpes desarmados cuentan como mágicos."),
            new(6, "Integridad del cuerpo: acción para curarte 3 × tu nivel, una vez por descanso largo.", Sub: true),
            new(7, "Evasión: si pasás una salvación de DES que da mitad de daño, no recibís nada."),
            new(7, "Mente serena: acción para terminar un efecto que te hechice o asuste."),
            new(10, "Movimiento sin armadura (+20 pies): también por paredes y agua."),
            new(10, "Pureza del cuerpo: inmune a enfermedad y veneno."),
            new(11, MartialArts("1d8")),
            new(11, "Tranquilidad: al terminar un descanso largo, quedás bajo santuario.", Sub: true),
            new(13, "Lengua del sol y la luna: entendés y te entienden en cualquier idioma."),
            new(14, "Movimiento sin armadura (+25 pies): también por paredes y agua."),
            new(14, "Alma de diamante: competencia en todas las salvaciones; 1 ki para repetir una."),
            new(15, "Cuerpo atemporal: no necesitás comida ni agua."),
            new(17, MartialArts("1d10")),
            new(17, "Palma temblorosa: 3 ki, una vibración que puede dejar a un enemigo en 0 PV.", Sub: true),
            new(18, "Movimiento sin armadura (+30 pies): también por paredes y agua."),
            new(18, "Cuerpo vacío: 4 ki para volverte invisible."),
            new(20, "Perfección del ser: si empezás el combate sin ki, recuperás 4."),
        ],
        ["paladin"] =
        [
            new(2, "Estilo de combate: elegí uno (Defensa, Duelo, Gran arma o Protección)."),
            new(2, "Lanzamiento de conjuros (Carisma)."),
            new(2, "Castigo divino: al pegar, gastás un espacio para sumar 2d8 radiante (+1d8 por nivel del espacio)."),
            new(3, "Salud divina: inmune a enfermedades."),
            new(3, "Juramento de devoción: Canalizar divinidad (Arma sagrada o Expulsar a los impíos), una vez por descanso.", Sub: true),
            new(5, "Ataque adicional (2 ataques por acción)."),
            new(6, "Aura de protección (10 pies): vos y tus aliados suman tu CAR a las salvaciones."),
            new(7, "Aura de devoción (10 pies): a vos y tus aliados no los pueden hechizar.", Sub: true),
            new(10, "Aura de coraje (10 pies): a vos y tus aliados no los pueden asustar."),
            new(11, "Castigo divino mejorado: +1d8 radiante en cada golpe cuerpo a cuerpo."),
            new(14, "Toque purificador: terminás un conjuro sobre una criatura (CAR veces por descanso largo)."),
            new(15, "Pureza de espíritu: siempre bajo protección contra el mal y el bien.", Sub: true),
            new(18, "Aura de protección (30 pies): vos y tus aliados suman tu CAR a las salvaciones."),
            new(18, "Aura de devoción (30 pies): a vos y tus aliados no los pueden hechizar.", Sub: true),
            new(18, "Aura de coraje (30 pies): a vos y tus aliados no los pueden asustar."),
            new(20, "Aura sagrada: un minuto de luz radiante, una vez por descanso largo.", Sub: true),
        ],
        ["ranger"] =
        [
            new(2, "Estilo de combate: elegí uno (Arquería, Defensa, Duelo o Dos armas)."),
            new(2, "Lanzamiento de conjuros (Sabiduría)."),
            new(3, "Cazador, Presa del cazador: +1d8 de daño una vez por turno a una criatura herida.", Sub: true),
            new(3, "Conciencia primigenia: gastás un espacio para sentir ciertos tipos de criaturas cerca."),
            new(5, "Ataque adicional (2 ataques por acción)."),
            new(6, "Más enemigos y terrenos predilectos: uno más de cada uno (otra vez a nivel 10 y 14)."),
            new(7, "Tácticas defensivas: Escapar de la horda, los ataques de oportunidad contra vos tienen desventaja.", Sub: true),
            new(8, "Zancada de la tierra: el terreno difícil no mágico no te frena."),
            new(10, "Ocultarse a plena vista: +10 a Sigilo quieto, tras camuflarte."),
            new(11, "Ataque múltiple: Descarga, un ataque a distancia contra cada criatura cerca de un punto.", Sub: true),
            new(14, "Desvanecerse: te escondés como acción adicional y no te rastrean sin magia."),
            new(15, "Defensa superior: Evasión.", Sub: true),
            new(18, "Sentidos salvajes: sabés dónde están las criaturas invisibles a 30 pies."),
            new(20, "Asesino de enemigos: sumás SAB al ataque o al daño una vez por turno."),
        ],
        ["rogue"] =
        [
            new(2, "Acción astuta: correr, retirarte o esconderte como acción adicional."),
            new(3, "Ladrón: Manos rápidas (usar un objeto como acción adicional) y Trepador experto.", Sub: true),
            new(5, "Esquiva asombrosa: reacción para recibir la mitad del daño de un ataque."),
            new(6, "Pericia: el doble de competencia en cuatro habilidades."),
            new(7, "Evasión: si pasás una salvación de DES que da mitad de daño, no recibís nada."),
            new(9, "Sigilo supremo: ventaja en Sigilo si te movés a media velocidad.", Sub: true),
            new(11, "Talento confiable: en pruebas con competencia, un 9 o menos en el dado cuenta como 10."),
            new(13, "Usar objetos mágicos: ignorás los requisitos de clase, raza y nivel.", Sub: true),
            new(14, "Sentido ciego: sabés dónde está lo oculto o invisible a 10 pies."),
            new(15, "Mente escurridiza: competencia en salvaciones de SAB."),
            new(17, "Reflejos de ladrón: dos turnos en la primera ronda de combate.", Sub: true),
            new(18, "Elusivo: nadie tiene ventaja contra vos mientras no estés incapacitado."),
            new(20, "Golpe de suerte: convertís un fallo en éxito o una prueba en 20, una vez por descanso."),
        ],
        ["sorcerer"] =
        [
            new(1, "Origen hechicero (linaje dracónico): sin armadura, CA 13 + DES; +1 PV por nivel; hablás dracónico.", Sub: true),
            new(3, "Metamagia: dos opciones para modificar tus conjuros (una más a niveles 10 y 17)."),
            new(6, "Afinidad elemental: sumás CAR al daño del tipo de tu dragón y podés ganar resistencia a él.", Sub: true),
            new(14, "Alas de dragón: acción adicional para volar a tu velocidad.", Sub: true),
            new(18, "Presencia dracónica: 5 puntos para un aura de asombro o miedo.", Sub: true),
            new(20, "Restauración hechicera: recuperás 4 puntos de hechicería en un descanso corto."),
        ],
        ["warlock"] =
        [
            new(1, "Patrón de otro mundo (el infernal): Bendición del oscuro, al bajar a 0 a un enemigo ganás CAR + nivel en PV temporales.", Sub: true),
            new(2, Invocations(2)),
            new(3, "Don del pacto: cadena, filo o tomo."),
            new(5, Invocations(3)),
            new(6, "Suerte del oscuro: sumás 1d10 a una prueba o salvación, una vez por descanso.", Sub: true),
            new(7, Invocations(4)),
            new(9, Invocations(5)),
            new(10, "Resistencia infernal: tras cada descanso elegís un tipo de daño al que resistís.", Sub: true),
            new(11, MysticArcanum("6.º")),
            new(12, Invocations(6)),
            new(13, MysticArcanum("6.º y 7.º")),
            new(14, "Lanzar al infierno: un golpe envía al objetivo a los planos inferiores (10d10 psíquico).", Sub: true),
            new(15, MysticArcanum("6.º, 7.º y 8.º")),
            new(15, Invocations(7)),
            new(17, MysticArcanum("6.º, 7.º, 8.º y 9.º")),
            new(18, Invocations(8)),
            new(20, "Maestro místico: recuperás los espacios de pacto con un minuto de súplica."),
        ],
        ["wizard"] =
        [
            new(2, "Escuela de evocación: Esculpir conjuros, tus evocaciones no dañan a los aliados que elijas.", Sub: true),
            new(6, "Truco potente: los enemigos que pasan la salvación de tus trucos igual reciben la mitad.", Sub: true),
            new(10, "Evocación potenciada: sumás INT al daño de tus evocaciones.", Sub: true),
            new(14, "Sobrecanalizar: daño máximo con un conjuro de 5.º nivel o menos.", Sub: true),
            new(18, "Dominio de conjuros: un conjuro de 1.º y uno de 2.º a voluntad."),
            new(20, "Conjuros distintivos: dos conjuros de 3.º sin gastar espacio, una vez por descanso."),
        ],
    };

    private static string Rage(string uses, int damage) =>
        $"Furia ({uses} por descanso largo): acción adicional; ventaja en pruebas y salvaciones de FUE, +{damage} al daño cuerpo a cuerpo y resistencia a daño contundente, cortante y perforante.";

    private static string BardicInspiration(string die) =>
        $"Inspiración bárdica ({die}): acción adicional, un aliado suma el dado a una tirada. Usos: tu modificador de CAR por descanso largo.";

    private static string ChannelDivinity(int uses) => $"Canalizar divinidad ({uses} por descanso): Expulsar muertos vivientes y los poderes de tu dominio.";

    private static string MartialArts(string die) => $"Artes marciales ({die}): golpes desarmados con DES y un golpe extra como acción adicional.";

    private static string Invocations(int count) => $"Invocaciones sobrenaturales ({count}): poderes de tu patrón a elección.";

    private static string MysticArcanum(string levels) => $"Arcano místico: un conjuro de {levels} nivel, cada uno una vez por descanso largo.";

    /// <summary>Lines that change with every level, or almost: ki, sorcery points and sneak attack.</summary>
    private static IEnumerable<string> Counters(string classId, int level)
    {
        if (classId == "monk" && level >= 2)
            yield return $"Ki ({level} puntos, vuelven con descanso corto): Ráfaga de golpes, Defensa paciente y Paso del viento.";
        if (classId == "sorcerer" && level >= 2)
            yield return $"Fuente de magia ({level} puntos de hechicería): convertís puntos en espacios de conjuro y al revés.";
        if (classId == "rogue")
            yield return $"Ataque furtivo ({(level + 1) / 2}d6): una vez por turno, con ventaja o con un aliado al lado del objetivo.";
    }

    /// <summary>The SRD subclass's own lines up to a level, as they stand at that level.</summary>
    public static IReadOnlyList<string> SrdSubclassFeatures(string classId, int level, RulesEdition edition = RulesEdition.Classic2014)
    {
        var lines = new List<string>();
        foreach (var gain in GainsOf(classId, edition).Where(g => g.Sub && g.Level <= level))
        {
            var index = lines.FindIndex(l => NameOf(l) == NameOf(gain.Text));
            if (index >= 0)
                lines[index] = gain.Text;
            else
                lines.Add(gain.Text);
        }
        return lines;
    }

    private static IReadOnlyList<Gain> GainsOf(string classId, RulesEdition edition) =>
        (edition == RulesEdition.Revised2024 ? Rules2024.Gains : Gains).GetValueOrDefault(classId) ?? [];

    /// <summary>The name a line goes by, so a stronger version can replace a weaker one.</summary>
    private static string NameOf(string line)
    {
        var end = line.IndexOfAny(['(', ':', '.']);
        return (end < 0 ? line : line[..end]).Trim();
    }

    /// <summary>
    /// The class's features up to a level: the level 1 lines, then what each later level adds or improves. With a subclass
    /// other than the SRD's, its lines are left out and one line names it: the DM applies its features.
    /// </summary>
    public static IReadOnlyList<string> Features(string classId, int level, string? subclass = null, RulesEdition edition = RulesEdition.Classic2014)
    {
        level = Math.Clamp(level, 1, 20);
        var revised = edition == RulesEdition.Revised2024;
        var srd = IsSrdSubclass(classId, subclass, edition);
        var lines = new List<string>((revised ? Rules2024.ClassFeatures : Srd5e.ClassFeatures).GetValueOrDefault(classId) ?? []);
        var gains = GainsOf(classId, edition).Where(g => g.Level <= level && (srd || !g.Sub)).Select(g => g.Text);
        if (!srd && SrdSubclass(classId, edition) is { } info && level >= info.Level)
            gains = gains.Append(FindHandbookSubclass(classId, subclass, edition) is { } known
                ? $"Subclase: {known.Name} ({known.EnglishName}, Manual del Jugador{(revised ? " 2024" : "")}). No está en el SRD; sus rasgos los aplica el DM según las reglas."
                : $"Subclase: {subclass!.Trim()}. No está en el SRD; sus rasgos los aplica el DM según las reglas.");
        foreach (var line in gains.Concat(revised ? Rules2024.Counters(classId, level) : Counters(classId, level)))
        {
            var index = lines.FindIndex(l => NameOf(l) == NameOf(line));
            if (index >= 0)
                lines[index] = line;
            else
                lines.Add(line);
        }
        if (SpellSlotsText(classId, level, edition) is { } slots)
            lines.Add(slots);
        if (AbilityScoreImprovements(classId, level, edition) is > 0 and var improvements)
            lines.Add(revised
                ? $"Mejoras de característica: {improvements} (la dote Mejora de característica, +2 a repartir cada una, ya sumadas; podés cambiar alguna por otra dote con el DM)."
                : $"Mejoras de característica: {improvements} (+2 a repartir cada una, ya sumadas a los atributos).");
        return lines;
    }

    /// <summary>Where each class puts its best scores, best first.</summary>
    private static readonly Dictionary<string, Ability[]> Priorities = new()
    {
        ["barbarian"] = [Ability.Strength, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Intelligence],
        ["bard"] = [Ability.Charisma, Ability.Dexterity, Ability.Constitution, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["cleric"] = [Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Charisma, Ability.Dexterity, Ability.Intelligence],
        ["druid"] = [Ability.Wisdom, Ability.Constitution, Ability.Dexterity, Ability.Intelligence, Ability.Charisma, Ability.Strength],
        ["fighter"] = [Ability.Strength, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Intelligence],
        ["monk"] = [Ability.Dexterity, Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Intelligence, Ability.Charisma],
        ["paladin"] = [Ability.Strength, Ability.Charisma, Ability.Constitution, Ability.Wisdom, Ability.Dexterity, Ability.Intelligence],
        ["ranger"] = [Ability.Dexterity, Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Intelligence, Ability.Charisma],
        ["rogue"] = [Ability.Dexterity, Ability.Constitution, Ability.Intelligence, Ability.Wisdom, Ability.Charisma, Ability.Strength],
        ["sorcerer"] = [Ability.Charisma, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["warlock"] = [Ability.Charisma, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["wizard"] = [Ability.Intelligence, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Strength],
    };

    /// <summary>The abilities a class needs, best first; any order for an unknown class.</summary>
    public static IReadOnlyList<Ability> AbilityPriority(string classId) => Priorities.GetValueOrDefault(classId) ?? Enum.GetValues<Ability>();

    /// <summary>
    /// The levels at which every class gets an ability score improvement, plus the fighter's and rogue's extra ones. In 2024
    /// level 19 brings an epic boon instead.
    /// </summary>
    public static int AbilityScoreImprovements(string classId, int level, RulesEdition edition = RulesEdition.Classic2014)
    {
        int[] levels = classId switch
        {
            "fighter" => [4, 6, 8, 12, 14, 16, 19],
            "rogue" => [4, 8, 10, 12, 16, 19],
            _ => [4, 8, 12, 16, 19],
        };
        return levels.Count(l => l <= level && !(l == 19 && edition == RulesEdition.Revised2024));
    }

    /// <summary>
    /// Spreads the improvement points (two per improvement) over the abilities in the class's order of need, never past 20,
    /// like a player who keeps raising their main ability.
    /// </summary>
    public static AbilityScores DistributeImprovements(AbilityScores scores, IReadOnlyList<Ability> priority, int points)
    {
        var bonus = new AbilityScores(0, 0, 0, 0, 0, 0);
        for (var i = 0; i < points; i++)
        {
            var target = priority.Cast<Ability?>().FirstOrDefault(a => scores[a!.Value] + bonus[a.Value] < 20);
            if (target is not { } ability)
                break;
            bonus = bonus.With(ability, bonus[ability] + 1);
        }
        return bonus;
    }

    /// <summary>
    /// The opposite, for a finished character whose scores already include the improvements: takes the points back off
    /// the abilities the class needs most while their score before them stays above the standard array's number for that
    /// place (15 for the main one, 14 for the next...), then from any above 8. Points that fit nowhere are left out.
    /// </summary>
    public static AbilityScores TakeOffImprovements(AbilityScores totals, AbilityScores racial, IReadOnlyList<Ability> priority, int points)
    {
        var bonus = new AbilityScores(0, 0, 0, 0, 0, 0);
        int Before(Ability a) => totals[a] - racial[a] - bonus[a];
        for (var i = 0; i < points; i++)
        {
            var target = Enumerable.Range(0, Math.Min(priority.Count, Srd5e.StandardArray.Count))
                    .Where(n => Before(priority[n]) > Srd5e.StandardArray[n]).Select(n => (Ability?)priority[n]).FirstOrDefault()
                ?? priority.Cast<Ability?>().FirstOrDefault(a => Before(a!.Value) > 8);
            if (target is not { } ability)
                break;
            bonus = bonus.With(ability, bonus[ability] + 1);
        }
        return bonus;
    }

    private static readonly int[][] FullCasterSlots =
    [
        [2], [3], [4, 2], [4, 3], [4, 3, 2], [4, 3, 3], [4, 3, 3, 1], [4, 3, 3, 2], [4, 3, 3, 3, 1], [4, 3, 3, 3, 2],
        [4, 3, 3, 3, 2, 1], [4, 3, 3, 3, 2, 1], [4, 3, 3, 3, 2, 1, 1], [4, 3, 3, 3, 2, 1, 1], [4, 3, 3, 3, 2, 1, 1, 1],
        [4, 3, 3, 3, 2, 1, 1, 1], [4, 3, 3, 3, 2, 1, 1, 1, 1], [4, 3, 3, 3, 3, 1, 1, 1, 1], [4, 3, 3, 3, 3, 2, 1, 1, 1],
        [4, 3, 3, 3, 3, 2, 2, 1, 1],
    ];

    /// <summary>Spell slots per spell level (index 0 is 1st level), or empty for a class without spells at that level.</summary>
    /// <remarks>In 2024 the paladin and the ranger cast from level 1.</remarks>
    public static IReadOnlyList<int> SpellSlots(string classId, int level, RulesEdition edition = RulesEdition.Classic2014)
    {
        level = Math.Clamp(level, 1, 20);
        return classId switch
        {
            "bard" or "cleric" or "druid" or "sorcerer" or "wizard" => FullCasterSlots[level - 1],
            "paladin" or "ranger" when level >= 2 || edition == RulesEdition.Revised2024 => FullCasterSlots[(level + 1) / 2 - 1],
            _ => [],
        };
    }

    /// <summary>A warlock's pact slots at a level: how many, and their spell level (the same in both editions).</summary>
    public static (int Count, int Level) PactSlots(int level)
    {
        level = Math.Clamp(level, 1, 20);
        return (level switch { 1 => 1, <= 10 => 2, <= 16 => 3, _ => 4 }, Math.Min(5, (level + 1) / 2));
    }

    /// <summary>The spell slots in words for the features list, including the warlock's pact slots.</summary>
    public static string? SpellSlotsText(string classId, int level, RulesEdition edition = RulesEdition.Classic2014)
    {
        level = Math.Clamp(level, 1, 20);
        if (classId == "warlock")
        {
            var (count, slotLevel) = PactSlots(level);
            return $"Espacios de pacto: {count} de {slotLevel}.º nivel, vuelven con descanso corto.";
        }
        var slots = SpellSlots(classId, level, edition);
        return slots.Count == 0 ? null : "Espacios de conjuro por descanso largo: " + string.Join(", ", slots.Select((n, i) => $"{n} de {i + 1}.º"));
    }
}
