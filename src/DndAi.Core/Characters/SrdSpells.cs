namespace DndAi.Core.Characters;

/// <summary>
/// The SRD 5.1 spells with the classes that can learn them (the SRD's class spell lists), and how many a character picks at a
/// level. The English name is the one stored on the sheet and told to the DM; the Spanish one is what the player reads.
/// </summary>
public static class SrdSpells
{
    public sealed record SpellInfo(string Name, string Spanish, int Level, string School, string CastingTime, bool Ritual, bool Concentration,
        string[] Classes)
    {
        /// <summary>"Evocación de 3.º nivel · 1 acción · concentración", for the list.</summary>
        public string Details => string.Join(" · ", new[]
        {
            Level == 0 ? $"Truco de {School.ToLowerInvariant()}" : $"{School} de {Level}.º nivel",
            CastingTime,
            Concentration ? "concentración" : null,
            Ritual ? "ritual" : null,
        }.OfType<string>());
    }

    public static readonly IReadOnlyList<SpellInfo> All =
    [
        new("Acid Arrow", "Flecha ácida", 2, "Evocación", "1 acción", false, false, ["wizard"]),
        new("Acid Splash", "Salpicadura ácida", 0, "Conjuración", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Aid", "Ayuda", 2, "Abjuración", "1 acción", false, false, ["cleric", "paladin"]),
        new("Alarm", "Alarma", 1, "Abjuración", "1 minuto", true, false, ["ranger", "wizard"]),
        new("Alter Self", "Alterar el propio aspecto", 2, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Animal Messenger", "Mensajero animal", 2, "Encantamiento", "1 acción", true, false, ["bard", "druid", "ranger"]),
        new("Animal Shapes", "Formas animales", 8, "Transmutación", "1 acción", false, true, ["druid"]),
        new("Animate Dead", "Animar a los muertos", 3, "Nigromancia", "1 minuto", false, false, ["cleric", "wizard"]),
        new("Animate Objects", "Animar objetos", 5, "Transmutación", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Antilife Shell", "Caparazón antivida", 5, "Abjuración", "1 acción", false, true, ["druid"]),
        new("Antimagic Field", "Campo antimagia", 8, "Abjuración", "1 acción", false, true, ["cleric", "wizard"]),
        new("Antipathy/Sympathy", "Antipatía/simpatía", 8, "Encantamiento", "1 hora", false, false, ["druid", "wizard"]),
        new("Arcane Eye", "Ojo arcano", 4, "Adivinación", "1 acción", false, true, ["wizard"]),
        new("Arcane Hand", "Mano arcana", 5, "Evocación", "1 acción", false, true, ["wizard"]),
        new("Arcane Lock", "Cerradura arcana", 2, "Abjuración", "1 acción", false, false, ["wizard"]),
        new("Arcane Sword", "Espada arcana", 7, "Evocación", "1 acción", false, true, ["bard", "wizard"]),
        new("Arcanist's Magic Aura", "Aura mágica arcana", 2, "Ilusión", "1 acción", false, false, ["wizard"]),
        new("Astral Projection", "Proyección astral", 9, "Nigromancia", "1 hora", false, false, ["cleric", "warlock", "wizard"]),
        new("Augury", "Augurio", 2, "Adivinación", "1 minuto", true, false, ["cleric"]),
        new("Awaken", "Despertar", 5, "Transmutación", "8 horas", false, false, ["bard", "druid"]),
        new("Bane", "Perdición", 1, "Encantamiento", "1 acción", false, true, ["bard", "cleric"]),
        new("Banishment", "Destierro", 4, "Abjuración", "1 acción", false, true, ["cleric", "paladin", "sorcerer", "warlock", "wizard"]),
        new("Barkskin", "Piel robliza", 2, "Transmutación", "1 acción", false, true, ["druid", "ranger"]),
        new("Beacon of Hope", "Faro de esperanza", 3, "Abjuración", "1 acción", false, true, ["cleric"]),
        new("Bestow Curse", "Imponer maldición", 3, "Nigromancia", "1 acción", false, true, ["bard", "cleric", "wizard"]),
        new("Black Tentacles", "Tentáculos negros", 4, "Conjuración", "1 acción", false, true, ["wizard"]),
        new("Blade Barrier", "Barrera de cuchillas", 6, "Evocación", "1 acción", false, true, ["cleric"]),
        new("Bless", "Bendición", 1, "Encantamiento", "1 acción", false, true, ["cleric", "paladin"]),
        new("Blight", "Plaga", 4, "Nigromancia", "1 acción", false, false, ["druid", "sorcerer", "warlock", "wizard"]),
        new("Blindness/Deafness", "Ceguera/sordera", 2, "Nigromancia", "1 acción", false, false, ["bard", "cleric", "sorcerer", "wizard"]),
        new("Blink", "Intermitencia", 3, "Transmutación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Blur", "Desenfoque", 2, "Ilusión", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Burning Hands", "Manos ardientes", 1, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Call Lightning", "Invocar relámpagos", 3, "Conjuración", "1 acción", false, true, ["druid"]),
        new("Calm Emotions", "Calmar emociones", 2, "Encantamiento", "1 acción", false, true, ["bard", "cleric"]),
        new("Chain Lightning", "Relámpago en cadena", 6, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Charm Person", "Hechizar persona", 1, "Encantamiento", "1 acción", false, false, ["bard", "druid", "sorcerer", "warlock", "wizard"]),
        new("Chill Touch", "Toque gélido", 0, "Nigromancia", "1 acción", false, false, ["sorcerer", "warlock", "wizard"]),
        new("Circle of Death", "Círculo de muerte", 6, "Nigromancia", "1 acción", false, false, ["sorcerer", "warlock", "wizard"]),
        new("Clairvoyance", "Clarividencia", 3, "Adivinación", "10 minutos", false, true, ["bard", "cleric", "sorcerer", "wizard"]),
        new("Clone", "Clon", 8, "Nigromancia", "1 hora", false, false, ["wizard"]),
        new("Cloudkill", "Nube aniquiladora", 5, "Conjuración", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Color Spray", "Rociada de color", 1, "Ilusión", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Command", "Orden imperiosa", 1, "Encantamiento", "1 acción", false, false, ["cleric", "paladin"]),
        new("Commune", "Comunión", 5, "Adivinación", "1 minuto", true, false, ["cleric"]),
        new("Commune with Nature", "Comunión con la naturaleza", 5, "Adivinación", "1 minuto", true, false, ["druid", "ranger"]),
        new("Comprehend Languages", "Comprensión idiomática", 1, "Adivinación", "1 acción", true, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Cone of Cold", "Cono de frío", 5, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Confusion", "Confusión", 4, "Encantamiento", "1 acción", false, true, ["bard", "druid", "sorcerer", "wizard"]),
        new("Conjure Animals", "Conjurar animales", 3, "Conjuración", "1 acción", false, true, ["druid", "ranger"]),
        new("Conjure Celestial", "Conjurar celestial", 7, "Conjuración", "1 minuto", false, true, ["cleric"]),
        new("Conjure Elemental", "Conjurar elemental", 5, "Conjuración", "1 minuto", false, true, ["druid", "wizard"]),
        new("Conjure Fey", "Conjurar feérico", 6, "Conjuración", "1 minuto", false, true, ["druid", "warlock"]),
        new("Conjure Minor Elementals", "Conjurar elementales menores", 4, "Conjuración", "1 minuto", false, true, ["druid", "wizard"]),
        new("Conjure Woodland Beings", "Conjurar seres del bosque", 4, "Conjuración", "1 acción", false, true, ["druid", "ranger"]),
        new("Contact Other Plane", "Contactar otro plano", 5, "Adivinación", "1 minuto", true, false, ["warlock", "wizard"]),
        new("Contagion", "Contagio", 5, "Nigromancia", "1 acción", false, false, ["cleric", "druid"]),
        new("Contingency", "Contingencia", 6, "Evocación", "10 minutos", false, false, ["wizard"]),
        new("Continual Flame", "Llama continua", 2, "Evocación", "1 acción", false, false, ["cleric", "wizard"]),
        new("Control Water", "Controlar agua", 4, "Transmutación", "1 acción", false, true, ["cleric", "druid", "wizard"]),
        new("Control Weather", "Controlar el clima", 8, "Transmutación", "10 minutos", false, true, ["cleric", "druid", "wizard"]),
        new("Create Food and Water", "Crear comida y agua", 3, "Conjuración", "1 acción", false, false, ["cleric", "paladin"]),
        new("Create or Destroy Water", "Crear o destruir agua", 1, "Transmutación", "1 acción", false, false, ["cleric", "druid"]),
        new("Create Undead", "Crear muertos vivientes", 6, "Nigromancia", "1 minuto", false, false, ["cleric", "warlock", "wizard"]),
        new("Creation", "Creación", 5, "Ilusión", "1 minuto", false, false, ["sorcerer", "wizard"]),
        new("Cure Wounds", "Curar heridas", 1, "Evocación", "1 acción", false, false, ["bard", "cleric", "druid", "paladin", "ranger"]),
        new("Dancing Lights", "Luces danzantes", 0, "Evocación", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Darkness", "Oscuridad", 2, "Evocación", "1 acción", false, true, ["sorcerer", "warlock", "wizard"]),
        new("Darkvision", "Visión en la oscuridad", 2, "Transmutación", "1 acción", false, false, ["druid", "ranger", "sorcerer", "wizard"]),
        new("Daylight", "Luz del día", 3, "Evocación", "1 acción", false, false, ["cleric", "druid", "paladin", "ranger", "sorcerer"]),
        new("Death Ward", "Custodia contra la muerte", 4, "Abjuración", "1 acción", false, false, ["cleric", "paladin"]),
        new("Delayed Blast Fireball", "Bola de fuego de explosión retardada", 7, "Evocación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Demiplane", "Semiplano", 8, "Conjuración", "1 acción", false, false, ["warlock", "wizard"]),
        new("Detect Evil and Good", "Detectar el bien y el mal", 1, "Adivinación", "1 acción", false, true, ["cleric", "paladin"]),
        new("Detect Magic", "Detectar magia", 1, "Adivinación", "1 acción", true, true, ["bard", "cleric", "druid", "paladin", "ranger", "sorcerer", "wizard"]),
        new("Detect Poison and Disease", "Detectar veneno y enfermedad", 1, "Adivinación", "1 acción", true, true, ["cleric", "druid", "paladin", "ranger"]),
        new("Detect Thoughts", "Detectar pensamientos", 2, "Adivinación", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Dimension Door", "Puerta dimensional", 4, "Conjuración", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Disguise Self", "Disfrazarse", 1, "Ilusión", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Disintegrate", "Desintegrar", 6, "Transmutación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Dispel Evil and Good", "Disipar el bien y el mal", 5, "Abjuración", "1 acción", false, true, ["cleric", "paladin"]),
        new("Dispel Magic", "Disipar magia", 3, "Abjuración", "1 acción", false, false, ["bard", "cleric", "druid", "paladin", "sorcerer", "warlock", "wizard"]),
        new("Divination", "Adivinación", 4, "Adivinación", "1 acción", true, false, ["cleric"]),
        new("Divine Favor", "Favor divino", 1, "Evocación", "1 acción adicional", false, true, ["paladin"]),
        new("Divine Word", "Palabra divina", 7, "Evocación", "1 acción adicional", false, false, ["cleric"]),
        new("Dominate Beast", "Dominar bestia", 4, "Encantamiento", "1 acción", false, true, ["druid", "sorcerer"]),
        new("Dominate Monster", "Dominar monstruo", 8, "Encantamiento", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Dominate Person", "Dominar persona", 5, "Encantamiento", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Dream", "Sueño", 5, "Ilusión", "1 minuto", false, false, ["bard", "warlock", "wizard"]),
        new("Earthquake", "Terremoto", 8, "Evocación", "1 acción", false, true, ["cleric", "druid", "sorcerer"]),
        new("Enhance Ability", "Potenciar característica", 2, "Transmutación", "1 acción", false, true, ["bard", "cleric", "druid", "sorcerer"]),
        new("Enlarge/Reduce", "Agrandar/reducir", 2, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Entangle", "Enmarañar", 1, "Conjuración", "1 acción", false, true, ["druid"]),
        new("Enthrall", "Cautivar", 2, "Encantamiento", "1 acción", false, false, ["bard", "warlock"]),
        new("Etherealness", "Excursión etérea", 7, "Transmutación", "1 acción", false, false, ["bard", "cleric", "sorcerer", "warlock", "wizard"]),
        new("Expeditious Retreat", "Retirada expeditiva", 1, "Transmutación", "1 acción adicional", false, true, ["sorcerer", "warlock", "wizard"]),
        new("Eyebite", "Mirada penetrante", 6, "Nigromancia", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Fabricate", "Fabricar", 4, "Transmutación", "10 minutos", false, false, ["wizard"]),
        new("Faerie Fire", "Fuego feérico", 1, "Evocación", "1 acción", false, true, ["bard", "druid"]),
        new("Faithful Hound", "Perro guardián", 4, "Conjuración", "1 acción", false, false, ["wizard"]),
        new("False Life", "Falsa vida", 1, "Nigromancia", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Fear", "Miedo", 3, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Feather Fall", "Caída de pluma", 1, "Transmutación", "1 reacción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Feeblemind", "Debilidad mental", 8, "Encantamiento", "1 acción", false, false, ["bard", "druid", "warlock", "wizard"]),
        new("Find Steed", "Encontrar montura", 2, "Conjuración", "10 minutos", false, false, ["paladin"]),
        new("Find the Path", "Encontrar el camino", 6, "Adivinación", "1 minuto", false, true, ["bard", "cleric", "druid"]),
        new("Find Traps", "Encontrar trampas", 2, "Adivinación", "1 acción", false, false, ["cleric", "druid", "ranger"]),
        new("Finger of Death", "Dedo de la muerte", 7, "Nigromancia", "1 acción", false, false, ["sorcerer", "warlock", "wizard"]),
        new("Fireball", "Bola de fuego", 3, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Fire Shield", "Escudo de fuego", 4, "Evocación", "1 acción", false, false, ["wizard"]),
        new("Fire Storm", "Tormenta de fuego", 7, "Evocación", "1 acción", false, false, ["cleric", "druid", "sorcerer"]),
        new("Flame Blade", "Hoja de fuego", 2, "Evocación", "1 acción adicional", false, true, ["druid"]),
        new("Flame Strike", "Descarga flamígera", 5, "Evocación", "1 acción", false, false, ["cleric"]),
        new("Flaming Sphere", "Esfera llameante", 2, "Conjuración", "1 acción", false, true, ["druid", "wizard"]),
        new("Flesh to Stone", "De la carne a la piedra", 6, "Transmutación", "1 acción", false, true, ["warlock", "wizard"]),
        new("Floating Disk", "Disco flotante", 1, "Conjuración", "1 acción", true, false, ["wizard"]),
        new("Fly", "Volar", 3, "Transmutación", "1 acción", false, true, ["sorcerer", "warlock", "wizard"]),
        new("Fog Cloud", "Nube de niebla", 1, "Conjuración", "1 acción", false, true, ["druid", "ranger", "sorcerer", "wizard"]),
        new("Forbiddance", "Prohibición", 6, "Abjuración", "10 minutos", true, false, ["cleric"]),
        new("Forcecage", "Jaula de fuerza", 7, "Evocación", "1 acción", false, false, ["bard", "warlock", "wizard"]),
        new("Foresight", "Presciencia", 9, "Adivinación", "1 minuto", false, false, ["bard", "druid", "warlock", "wizard"]),
        new("Freedom of Movement", "Libertad de movimiento", 4, "Abjuración", "1 acción", false, false, ["bard", "cleric", "druid", "ranger"]),
        new("Freezing Sphere", "Esfera congelante", 6, "Evocación", "1 acción", false, false, ["wizard"]),
        new("Gaseous Form", "Forma gaseosa", 3, "Transmutación", "1 acción", false, true, ["sorcerer", "warlock", "wizard"]),
        new("Gate", "Portal", 9, "Conjuración", "1 acción", false, true, ["cleric", "sorcerer", "wizard"]),
        new("Geas", "Geas", 5, "Encantamiento", "1 minuto", false, false, ["bard", "cleric", "druid", "paladin", "wizard"]),
        new("Gentle Repose", "Descanso apacible", 2, "Nigromancia", "1 acción", true, false, ["cleric", "wizard"]),
        new("Giant Insect", "Insecto gigante", 4, "Transmutación", "1 acción", false, true, ["druid"]),
        new("Glibness", "Labia", 8, "Transmutación", "1 acción", false, false, ["bard", "warlock"]),
        new("Globe of Invulnerability", "Globo de invulnerabilidad", 6, "Abjuración", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Glyph of Warding", "Glifo custodio", 3, "Abjuración", "1 hora", false, false, ["bard", "cleric", "wizard"]),
        new("Grease", "Grasa", 1, "Conjuración", "1 acción", false, false, ["wizard"]),
        new("Greater Invisibility", "Invisibilidad mayor", 4, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Greater Restoration", "Restablecimiento mayor", 5, "Abjuración", "1 acción", false, false, ["bard", "cleric", "druid"]),
        new("Guards and Wards", "Guardas y custodias", 6, "Abjuración", "10 minutos", false, false, ["bard", "wizard"]),
        new("Guidance", "Orientación", 0, "Adivinación", "1 acción", false, true, ["cleric", "druid"]),
        new("Guiding Bolt", "Saeta guía", 1, "Evocación", "1 acción", false, false, ["cleric"]),
        new("Gust of Wind", "Ráfaga de viento", 2, "Evocación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Hallow", "Santificar", 5, "Evocación", "24 horas", false, false, ["cleric"]),
        new("Hallucinatory Terrain", "Terreno alucinatorio", 4, "Ilusión", "10 minutos", false, false, ["bard", "druid", "warlock", "wizard"]),
        new("Harm", "Dañar", 6, "Nigromancia", "1 acción", false, false, ["cleric"]),
        new("Haste", "Acelerar", 3, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Heal", "Curar", 6, "Evocación", "1 acción", false, false, ["cleric", "druid"]),
        new("Healing Word", "Palabra de curación", 1, "Evocación", "1 acción adicional", false, false, ["bard", "cleric", "druid"]),
        new("Heat Metal", "Calentar metal", 2, "Transmutación", "1 acción", false, true, ["bard", "druid"]),
        new("Heroes' Feast", "Banquete de héroes", 6, "Conjuración", "10 minutos", false, false, ["cleric", "druid"]),
        new("Heroism", "Heroísmo", 1, "Encantamiento", "1 acción", false, true, ["bard", "paladin"]),
        new("Hideous Laughter", "Risa horrible", 1, "Encantamiento", "1 acción", false, true, ["bard", "wizard"]),
        new("Hold Monster", "Inmovilizar monstruo", 5, "Encantamiento", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Hold Person", "Inmovilizar persona", 2, "Encantamiento", "1 acción", false, true, ["bard", "cleric", "druid", "sorcerer", "warlock", "wizard"]),
        new("Holy Aura", "Aura sagrada", 8, "Abjuración", "1 acción", false, true, ["cleric"]),
        new("Hypnotic Pattern", "Patrón hipnótico", 3, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Ice Storm", "Tormenta de hielo", 4, "Evocación", "1 acción", false, false, ["druid", "sorcerer", "wizard"]),
        new("Identify", "Identificar", 1, "Adivinación", "1 minuto", true, false, ["bard", "wizard"]),
        new("Illusory Script", "Escritura ilusoria", 1, "Ilusión", "1 minuto", true, false, ["bard", "warlock", "wizard"]),
        new("Imprisonment", "Encarcelamiento", 9, "Abjuración", "1 minuto", false, false, ["warlock", "wizard"]),
        new("Incendiary Cloud", "Nube incendiaria", 8, "Conjuración", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Inflict Wounds", "Infligir heridas", 1, "Nigromancia", "1 acción", false, false, ["cleric"]),
        new("Insect Plague", "Plaga de insectos", 5, "Conjuración", "1 acción", false, true, ["cleric", "druid", "sorcerer"]),
        new("Instant Summons", "Convocación instantánea", 6, "Conjuración", "1 minuto", true, false, ["wizard"]),
        new("Invisibility", "Invisibilidad", 2, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Irresistible Dance", "Danza irresistible", 6, "Encantamiento", "1 acción", false, true, ["bard", "wizard"]),
        new("Jump", "Salto", 1, "Transmutación", "1 acción", false, false, ["druid", "ranger", "sorcerer", "wizard"]),
        new("Knock", "Apertura", 2, "Transmutación", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Legend Lore", "Conocimiento de leyendas", 5, "Adivinación", "10 minutos", false, false, ["bard", "cleric", "wizard"]),
        new("Lesser Restoration", "Restablecimiento menor", 2, "Abjuración", "1 acción", false, false, ["bard", "cleric", "druid", "paladin", "ranger"]),
        new("Levitate", "Levitar", 2, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Light", "Luz", 0, "Evocación", "1 acción", false, false, ["bard", "cleric", "sorcerer", "wizard"]),
        new("Lightning Bolt", "Relámpago", 3, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Locate Animals or Plants", "Localizar animales o plantas", 2, "Adivinación", "1 acción", true, false, ["bard", "druid", "ranger"]),
        new("Locate Creature", "Localizar criatura", 4, "Adivinación", "1 acción", false, true, ["bard", "cleric", "druid", "paladin", "ranger", "wizard"]),
        new("Locate Object", "Localizar objeto", 2, "Adivinación", "1 acción", false, true, ["bard", "cleric", "druid", "paladin", "ranger", "wizard"]),
        new("Longstrider", "Zancada prodigiosa", 1, "Transmutación", "1 acción", false, false, ["bard", "druid", "ranger", "wizard"]),
        new("Mage Armor", "Armadura de mago", 1, "Abjuración", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Mage Hand", "Mano de mago", 0, "Conjuración", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Magic Circle", "Círculo mágico", 3, "Abjuración", "1 minuto", false, false, ["cleric", "paladin", "warlock", "wizard"]),
        new("Magic Jar", "Recipiente mágico", 6, "Nigromancia", "1 minuto", false, false, ["wizard"]),
        new("Magic Missile", "Proyectil mágico", 1, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Magic Mouth", "Boca mágica", 2, "Ilusión", "1 minuto", true, false, ["bard", "wizard"]),
        new("Magic Weapon", "Arma mágica", 2, "Transmutación", "1 acción adicional", false, true, ["paladin", "wizard"]),
        new("Magnificent Mansion", "Mansión magnífica", 7, "Conjuración", "1 minuto", false, false, ["bard", "wizard"]),
        new("Major Image", "Imagen mayor", 3, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Mass Cure Wounds", "Curar heridas en masa", 5, "Evocación", "1 acción", false, false, ["bard", "cleric", "druid"]),
        new("Mass Heal", "Curación en masa", 9, "Evocación", "1 acción", false, false, ["cleric"]),
        new("Mass Healing Word", "Palabra de curación en masa", 3, "Evocación", "1 acción adicional", false, false, ["cleric"]),
        new("Mass Suggestion", "Sugestión en masa", 6, "Encantamiento", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Maze", "Laberinto", 8, "Conjuración", "1 acción", false, true, ["wizard"]),
        new("Meld into Stone", "Fundirse con la piedra", 3, "Transmutación", "1 acción", true, false, ["cleric", "druid"]),
        new("Mending", "Reparar", 0, "Transmutación", "1 minuto", false, false, ["bard", "cleric", "druid", "sorcerer", "wizard"]),
        new("Message", "Mensaje", 0, "Transmutación", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Meteor Swarm", "Lluvia de meteoritos", 9, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Mind Blank", "Mente en blanco", 8, "Abjuración", "1 acción", false, false, ["bard", "wizard"]),
        new("Minor Illusion", "Ilusión menor", 0, "Ilusión", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Mirage Arcane", "Espejismo arcano", 7, "Ilusión", "10 minutos", false, false, ["bard", "druid", "wizard"]),
        new("Mirror Image", "Imagen múltiple", 2, "Ilusión", "1 acción", false, false, ["sorcerer", "warlock", "wizard"]),
        new("Mislead", "Engaño", 5, "Ilusión", "1 acción", false, true, ["bard", "wizard"]),
        new("Misty Step", "Paso brumoso", 2, "Conjuración", "1 acción adicional", false, false, ["sorcerer", "warlock", "wizard"]),
        new("Modify Memory", "Modificar recuerdo", 5, "Encantamiento", "1 acción", false, true, ["bard", "wizard"]),
        new("Moonbeam", "Rayo de luna", 2, "Evocación", "1 acción", false, true, ["druid"]),
        new("Move Earth", "Mover tierra", 6, "Transmutación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Nondetection", "Indetectable", 3, "Abjuración", "1 acción", false, false, ["bard", "ranger", "wizard"]),
        new("Pass without Trace", "Pasar sin rastro", 2, "Abjuración", "1 acción", false, true, ["druid", "ranger"]),
        new("Passwall", "Muro transitable", 5, "Transmutación", "1 acción", false, false, ["wizard"]),
        new("Phantasmal Killer", "Asesino fantasmal", 4, "Ilusión", "1 acción", false, true, ["wizard"]),
        new("Phantom Steed", "Corcel fantasma", 3, "Ilusión", "1 minuto", true, false, ["wizard"]),
        new("Planar Ally", "Aliado planar", 6, "Conjuración", "10 minutos", false, false, ["cleric"]),
        new("Planar Binding", "Atadura planar", 5, "Abjuración", "1 hora", false, false, ["bard", "cleric", "druid", "wizard"]),
        new("Plane Shift", "Desplazamiento entre planos", 7, "Conjuración", "1 acción", false, false, ["cleric", "druid", "sorcerer", "warlock", "wizard"]),
        new("Plant Growth", "Crecimiento vegetal", 3, "Transmutación", "1 acción u 8 horas", false, false, ["bard", "druid", "ranger"]),
        new("Polymorph", "Polimorfar", 4, "Transmutación", "1 acción", false, true, ["bard", "druid", "sorcerer", "wizard"]),
        new("Power Word Kill", "Palabra de poder mortal", 9, "Encantamiento", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Power Word Stun", "Palabra de poder aturdidora", 8, "Encantamiento", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Prayer of Healing", "Plegaria de curación", 2, "Evocación", "10 minutos", false, false, ["cleric"]),
        new("Prestidigitation", "Prestidigitación", 0, "Transmutación", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Prismatic Spray", "Rociada prismática", 7, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Prismatic Wall", "Muro prismático", 9, "Abjuración", "1 acción", false, false, ["wizard"]),
        new("Private Sanctum", "Santuario privado", 4, "Abjuración", "10 minutos", false, false, ["wizard"]),
        new("Produce Flame", "Producir llama", 0, "Conjuración", "1 acción", false, false, ["druid"]),
        new("Programmed Illusion", "Ilusión programada", 6, "Ilusión", "1 acción", false, false, ["bard", "wizard"]),
        new("Project Image", "Proyectar imagen", 7, "Ilusión", "1 acción", false, true, ["bard", "wizard"]),
        new("Protection from Energy", "Protección contra la energía", 3, "Abjuración", "1 acción", false, true, ["cleric", "druid", "ranger", "sorcerer", "wizard"]),
        new("Protection from Evil and Good", "Protección contra el bien y el mal", 1, "Abjuración", "1 acción", false, true, ["cleric", "paladin", "warlock", "wizard"]),
        new("Protection from Poison", "Protección contra el veneno", 2, "Abjuración", "1 acción", false, false, ["cleric", "druid", "paladin", "ranger"]),
        new("Purify Food and Drink", "Purificar comida y bebida", 1, "Transmutación", "1 acción", true, false, ["cleric", "druid", "paladin"]),
        new("Raise Dead", "Revivir a los muertos", 5, "Nigromancia", "1 hora", false, false, ["bard", "cleric", "paladin"]),
        new("Ray of Enfeeblement", "Rayo debilitador", 2, "Nigromancia", "1 acción", false, true, ["warlock", "wizard"]),
        new("Ray of Frost", "Rayo de escarcha", 0, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Regenerate", "Regenerar", 7, "Transmutación", "1 minuto", false, false, ["bard", "cleric", "druid"]),
        new("Reincarnate", "Reencarnar", 5, "Transmutación", "1 hora", false, false, ["druid"]),
        new("Remove Curse", "Levantar maldición", 3, "Abjuración", "1 acción", false, false, ["cleric", "paladin", "warlock", "wizard"]),
        new("Resilient Sphere", "Esfera resiliente", 4, "Evocación", "1 acción", false, true, ["wizard"]),
        new("Resistance", "Resistencia", 0, "Abjuración", "1 acción", false, true, ["cleric", "druid"]),
        new("Resurrection", "Resurrección", 7, "Nigromancia", "1 hora", false, false, ["bard", "cleric"]),
        new("Reverse Gravity", "Invertir la gravedad", 7, "Transmutación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Revivify", "Revivificar", 3, "Nigromancia", "1 acción", false, false, ["cleric", "paladin"]),
        new("Rope Trick", "Truco de la cuerda", 2, "Transmutación", "1 acción", false, false, ["wizard"]),
        new("Sacred Flame", "Llama sagrada", 0, "Evocación", "1 acción", false, false, ["cleric"]),
        new("Sanctuary", "Santuario", 1, "Abjuración", "1 acción adicional", false, false, ["cleric"]),
        new("Scorching Ray", "Rayo abrasador", 2, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Scrying", "Escudriñar", 5, "Adivinación", "10 minutos", false, true, ["bard", "cleric", "druid", "warlock", "wizard"]),
        new("Secret Chest", "Cofre secreto", 4, "Conjuración", "1 acción", false, false, ["wizard"]),
        new("See Invisibility", "Ver lo invisible", 2, "Adivinación", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Seeming", "Apariencia", 5, "Ilusión", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Sending", "Recado", 3, "Evocación", "1 acción", false, false, ["bard", "cleric", "wizard"]),
        new("Sequester", "Recluir", 7, "Transmutación", "1 acción", false, false, ["wizard"]),
        new("Shapechange", "Cambiar de forma", 9, "Transmutación", "1 acción", false, true, ["druid", "wizard"]),
        new("Shatter", "Estallar", 2, "Evocación", "1 acción", false, false, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Shield", "Escudo", 1, "Abjuración", "1 reacción", false, false, ["sorcerer", "wizard"]),
        new("Shield of Faith", "Escudo de fe", 1, "Abjuración", "1 acción adicional", false, true, ["cleric", "paladin"]),
        new("Shillelagh", "Shillelagh", 0, "Transmutación", "1 acción adicional", false, false, ["druid"]),
        new("Shocking Grasp", "Agarre electrizante", 0, "Evocación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Silence", "Silencio", 2, "Ilusión", "1 acción", true, true, ["bard", "cleric", "ranger"]),
        new("Silent Image", "Imagen silenciosa", 1, "Ilusión", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Simulacrum", "Simulacro", 7, "Ilusión", "12 horas", false, false, ["wizard"]),
        new("Sleep", "Dormir", 1, "Encantamiento", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Sleet Storm", "Tormenta de aguanieve", 3, "Conjuración", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Slow", "Ralentizar", 3, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Speak with Animals", "Hablar con los animales", 1, "Adivinación", "1 acción", true, false, ["bard", "druid", "ranger"]),
        new("Speak with Dead", "Hablar con los muertos", 3, "Nigromancia", "1 acción", false, false, ["bard", "cleric"]),
        new("Speak with Plants", "Hablar con las plantas", 3, "Transmutación", "1 acción", false, false, ["bard", "druid", "ranger"]),
        new("Spider Climb", "Trepar cual arácnido", 2, "Transmutación", "1 acción", false, true, ["sorcerer", "warlock", "wizard"]),
        new("Spike Growth", "Crecimiento espinoso", 2, "Transmutación", "1 acción", false, true, ["druid", "ranger"]),
        new("Spirit Guardians", "Espíritus guardianes", 3, "Conjuración", "1 acción", false, true, ["cleric"]),
        new("Spiritual Weapon", "Arma espiritual", 2, "Evocación", "1 acción adicional", false, false, ["cleric"]),
        new("Stinking Cloud", "Nube apestosa", 3, "Conjuración", "1 acción", false, true, ["bard", "sorcerer", "wizard"]),
        new("Stone Shape", "Moldear la piedra", 4, "Transmutación", "1 acción", false, false, ["cleric", "druid", "wizard"]),
        new("Stoneskin", "Piel pétrea", 4, "Abjuración", "1 acción", false, true, ["druid", "ranger", "sorcerer", "wizard"]),
        new("Storm of Vengeance", "Tormenta de venganza", 9, "Conjuración", "1 acción", false, true, ["druid"]),
        new("Suggestion", "Sugestión", 2, "Encantamiento", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Sunbeam", "Rayo de sol", 6, "Evocación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Sunburst", "Resplandor solar", 8, "Evocación", "1 acción", false, false, ["druid", "sorcerer", "wizard"]),
        new("Symbol", "Símbolo", 7, "Abjuración", "1 minuto", false, false, ["bard", "cleric", "wizard"]),
        new("Telekinesis", "Telequinesis", 5, "Transmutación", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Telepathic Bond", "Vínculo telepático", 5, "Adivinación", "1 acción", true, false, ["wizard"]),
        new("Teleport", "Teletransporte", 7, "Conjuración", "1 acción", false, false, ["bard", "sorcerer", "wizard"]),
        new("Teleportation Circle", "Círculo de teletransporte", 5, "Conjuración", "1 minuto", false, false, ["bard", "sorcerer", "wizard"]),
        new("Thaumaturgy", "Taumaturgia", 0, "Transmutación", "1 acción", false, false, ["cleric"]),
        new("Thunderwave", "Ola atronadora", 1, "Evocación", "1 acción", false, false, ["bard", "druid", "sorcerer", "wizard"]),
        new("Time Stop", "Detener el tiempo", 9, "Transmutación", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Tiny Hut", "Cabaña diminuta", 3, "Evocación", "1 minuto", true, false, ["bard", "wizard"]),
        new("Tongues", "Don de lenguas", 3, "Adivinación", "1 acción", false, false, ["bard", "cleric", "sorcerer", "warlock", "wizard"]),
        new("Transport via Plants", "Transporte vegetal", 6, "Conjuración", "1 acción", false, false, ["druid"]),
        new("Tree Stride", "Zancada arbórea", 5, "Conjuración", "1 acción", false, true, ["druid", "ranger"]),
        new("True Polymorph", "Polimorfar verdadero", 9, "Transmutación", "1 acción", false, true, ["bard", "warlock", "wizard"]),
        new("True Resurrection", "Resurrección verdadera", 9, "Nigromancia", "1 hora", false, false, ["cleric", "druid"]),
        new("True Seeing", "Visión verdadera", 6, "Adivinación", "1 acción", false, false, ["bard", "cleric", "sorcerer", "warlock", "wizard"]),
        new("True Strike", "Golpe certero", 0, "Adivinación", "1 acción", false, true, ["bard", "sorcerer", "warlock", "wizard"]),
        new("Unseen Servant", "Sirviente invisible", 1, "Conjuración", "1 acción", true, false, ["bard", "warlock", "wizard"]),
        new("Vampiric Touch", "Toque vampírico", 3, "Nigromancia", "1 acción", false, true, ["warlock", "wizard"]),
        new("Wall of Fire", "Muro de fuego", 4, "Evocación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Wall of Force", "Muro de fuerza", 5, "Evocación", "1 acción", false, true, ["wizard"]),
        new("Wall of Ice", "Muro de hielo", 6, "Evocación", "1 acción", false, true, ["wizard"]),
        new("Wall of Stone", "Muro de piedra", 5, "Evocación", "1 acción", false, true, ["druid", "sorcerer", "wizard"]),
        new("Wall of Thorns", "Muro de espinas", 6, "Conjuración", "1 acción", false, true, ["druid"]),
        new("Warding Bond", "Vínculo protector", 2, "Abjuración", "1 acción", false, false, ["cleric"]),
        new("Water Breathing", "Respirar bajo el agua", 3, "Transmutación", "1 acción", true, false, ["druid", "ranger", "sorcerer", "wizard"]),
        new("Water Walk", "Caminar sobre el agua", 3, "Transmutación", "1 acción", true, false, ["cleric", "druid", "ranger", "sorcerer"]),
        new("Web", "Telaraña", 2, "Conjuración", "1 acción", false, true, ["sorcerer", "wizard"]),
        new("Weird", "Extraño", 9, "Ilusión", "1 acción", false, true, ["wizard"]),
        new("Wind Walk", "Caminar con el viento", 6, "Transmutación", "1 minuto", false, false, ["druid"]),
        new("Wind Wall", "Muro de viento", 3, "Evocación", "1 acción", false, true, ["druid", "ranger"]),
        new("Wish", "Deseo", 9, "Conjuración", "1 acción", false, false, ["sorcerer", "wizard"]),
        new("Word of Recall", "Palabra de regreso", 6, "Conjuración", "1 acción", false, false, ["cleric"]),
        new("Zone of Truth", "Zona de verdad", 2, "Encantamiento", "1 acción", false, false, ["bard", "cleric", "paladin"]),
    ];

    private static readonly Dictionary<string, SpellInfo> ByName = All
        .SelectMany(s => new[] { (Key: Weapons.Normalize(s.Name), Spell: s), (Key: Weapons.Normalize(s.Spanish), Spell: s) })
        .GroupBy(p => p.Key)
        .ToDictionary(g => g.Key, g => g.First().Spell);

    /// <summary>A spell by its English or Spanish name, whatever the case or accents.</summary>
    public static SpellInfo? Find(string? name) => ByName.GetValueOrDefault(Weapons.Normalize((name ?? "").Trim()));

    /// <summary>The name the player reads: the Spanish one for an SRD spell, anything else as written.</summary>
    public static string Display(string name) => Find(name)?.Spanish ?? name.Trim();

    /// <summary>The class's spells of one level (0 for cantrips), in Spanish alphabetical order.</summary>
    public static IReadOnlyList<SpellInfo> ForClass(string classId, int spellLevel) =>
        All.Where(s => s.Level == spellLevel && s.Classes.Contains(classId)).OrderBy(s => s.Spanish, StringComparer.Create(new System.Globalization.CultureInfo("es-AR"), true)).ToList();

    private static readonly int[] BardKnown = [4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 15, 15, 16, 18, 19, 19, 20, 22, 22, 22];
    private static readonly int[] SorcererKnown = [2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 12, 13, 13, 14, 14, 15, 15, 15, 15];
    private static readonly int[] WarlockKnown = [2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15];
    private static readonly int[] RangerKnown = [0, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11];

    /// <summary>Cantrips known at a level.</summary>
    public static int Cantrips(string classId, int level)
    {
        level = Math.Clamp(level, 1, 20);
        var step = level >= 10 ? 2 : level >= 4 ? 1 : 0;
        return classId switch
        {
            "bard" or "druid" or "warlock" => 2 + step,
            "cleric" or "wizard" => 3 + step,
            "sorcerer" => 4 + step,
            _ => 0,
        };
    }

    /// <summary>The highest spell level the character can cast: their best slot, or the warlock's pact slot.</summary>
    public static int MaxSpellLevel(string classId, int level) =>
        classId == "warlock" ? Math.Min(5, (Math.Clamp(level, 1, 20) + 1) / 2) : ClassProgression.SpellSlots(classId, level).Count;

    /// <summary>
    /// How many spells of 1st level or higher the character picks: known spells for the bard, ranger, sorcerer and warlock,
    /// prepared spells for the cleric, druid and paladin (ability modifier plus level, at least one), and the wizard's spellbook.
    /// </summary>
    public static int SpellsToPick(string classId, int level, AbilityScores abilities)
    {
        level = Math.Clamp(level, 1, 20);
        if (MaxSpellLevel(classId, level) == 0)
            return 0;
        return classId switch
        {
            "bard" => BardKnown[level - 1],
            "sorcerer" => SorcererKnown[level - 1],
            "warlock" => WarlockKnown[level - 1],
            "ranger" => RangerKnown[level - 1],
            "cleric" or "druid" => Math.Max(1, abilities.ModifierOf(Ability.Wisdom) + level),
            "paladin" => Math.Max(1, abilities.ModifierOf(Ability.Charisma) + level / 2),
            "wizard" => 6 + 2 * (level - 1),
            _ => 0,
        };
    }

    /// <summary>The ability a class casts with, or null for a class without spells.</summary>
    public static Ability? CastingAbility(string classId) => classId switch
    {
        "bard" or "paladin" or "sorcerer" or "warlock" => Ability.Charisma,
        "cleric" or "druid" or "ranger" => Ability.Wisdom,
        "wizard" => Ability.Intelligence,
        _ => null,
    };

    /// <summary>
    /// The spells of a sheet for the player, grouped by level ("Trucos: Luz, Rayo de escarcha"), after the save DC and attack bonus
    /// ("CD 13 · ataque +5 (INT)"). Empty when the character has no spells.
    /// </summary>
    public static IReadOnlyList<string> SheetLines(Character c)
    {
        if (c.Spells.Count == 0)
            return [];
        var lines = new List<string>();
        if (CastingAbility(c.Class) is { } ability)
        {
            var bonus = c.ProficiencyBonus + c.Abilities.ModifierOf(ability);
            lines.Add($"CD {8 + bonus} · ataque {(bonus >= 0 ? "+" : "")}{bonus} ({Srd5e.AbilityNames.First(a => a.Ability == ability).Short})");
        }
        var known = c.Spells.Select(n => (Name: n, Info: Find(n))).ToList();
        foreach (var group in known.Where(k => k.Info is not null).GroupBy(k => k.Info!.Level).OrderBy(g => g.Key))
            lines.Add($"{(group.Key == 0 ? "Trucos" : $"{group.Key}.º")}: {string.Join(", ", group.Select(k => k.Info!.Spanish))}");
        if (known.Where(k => k.Info is null).Select(k => k.Name.Trim()).ToList() is { Count: > 0 } others)
            lines.Add($"Otros: {string.Join(", ", others)}");
        return lines;
    }

    /// <summary>The spells for the DM, by English name and level: "Fire Bolt (cantrip), Magic Missile (1st)".</summary>
    public static string DmText(IReadOnlyList<string> spells) => string.Join(", ", spells.Select(n => Find(n) is { } s
        ? $"{s.Name} ({(s.Level == 0 ? "cantrip" : Ordinal(s.Level))})"
        : n.Trim()));

    private static string Ordinal(int n) => n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };

    /// <summary>What the picked spells are for that class, in words for the spells step.</summary>
    public static string PickRule(string classId, int level, AbilityScores abilities) => classId switch
    {
        "cleric" or "druid" or "paladin" =>
            $"Preparás {SpellsToPick(classId, level, abilities)} de tu lista y los cambiás después de un descanso largo.",
        "wizard" =>
            $"Tu libro de conjuros arranca con {SpellsToPick(classId, level, abilities)}; cada día preparás {Math.Max(1, abilities.ModifierOf(Ability.Intelligence) + Math.Clamp(level, 1, 20))} de ellos.",
        _ => $"Conocés {SpellsToPick(classId, level, abilities)} y cambiás uno cada vez que subís de nivel.",
    };
}
