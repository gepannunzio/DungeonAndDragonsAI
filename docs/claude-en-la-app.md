# Claude en la app: qué sabe, qué puede hacer y de dónde saca la información

Documento técnico sobre el Claude que corre **dentro** de la app (el DM y sus asistentes): con qué instrucciones trabaja, qué herramientas y archivos puede usar, qué información recibe en cada llamada y qué barreras lo limitan al juego.

> Este documento se actualiza con cada cambio de una función que toque a Claude: un prompt, una llamada nueva, una herramienta, un permiso, una fuente de información o un bloque que la app interpreta. Si el código y este documento no coinciden, manda el código y el documento está desactualizado.

Para usar la app, ver el [Manual de usuario](manual-de-usuario.md).

## Contenido

1. [Resumen](#1-resumen)
2. [Motores y dónde corre](#2-motores-y-dónde-corre)
3. [Todas las llamadas a Claude](#3-todas-las-llamadas-a-claude)
4. [El DM: qué sabe](#4-el-dm-qué-sabe)
5. [El DM: a qué accede](#5-el-dm-a-qué-accede)
6. [El DM: cómo maneja la app (bloques)](#6-el-dm-cómo-maneja-la-app-bloques)
7. [Las otras llamadas](#7-las-otras-llamadas)
8. [Fuentes de información](#8-fuentes-de-información)
9. [Barreras: el DM solo juega](#9-barreras-el-dm-solo-juega)
10. [Qué no ve nunca](#10-qué-no-ve-nunca)
11. [Reglas para cambiar todo esto](#11-reglas-para-cambiar-todo-esto)

---

## 1. Resumen

- Claude cumple dos papeles: **Dungeon Master** en las campañas que dirige Claude, y **asistente** (reglas, narración, PNJ, resumen, imágenes, encuentros, traducción de criaturas, creación de personajes) en todas.
- Siempre corre en la PC del **anfitrión**, con su motor y su cuenta. Los jugadores que se unen nunca llaman a Claude: sus pedidos pasan por `LobbyHost` en la PC del anfitrión, con el mismo filtro y con límites.
- Sus "skills" son texto que la app le da: la **persona del DM**, seis **guías del DM**, nueve **prompts de envío** (idioma, hojas, imágenes, música, notas escritas, cuaderno, cómo dirigir, referencias de reglas, barreras) más una nota con el cuaderno y la biblioteca y las instrucciones del **tablero**. No usa skills, MCP, hooks ni la configuración personal de Claude Code del usuario.
- Sus fuentes son: el **SRD 5.1** (5e 2014) o el **SRD 5.2** (5.5e 2024) que vienen con la app, la **biblioteca** del usuario (sus libros convertidos en su PC: los de reglas solo para su edición, el resto para todas), el **cuaderno** de la campaña, las **preferencias** elegidas al crearla, las **hojas del grupo**, la **conversación** de la campaña y lo que la app le agrega en cada mensaje (notas de la app).
- Su único acceso a archivos es de **lectura**, y solo a la carpeta de reglas de la campaña, al cuaderno de esa campaña, a la biblioteca y a la carpeta de trabajo de esa campaña. No escribe, no ejecuta, no navega.

---

## 2. Motores y dónde corre

| Motor | Cómo se llama | Costo | Código |
|---|---|---|---|
| **Claude Code** (por defecto) | `claude -p` como proceso hijo, con la sesión de la cuenta Pro/Max del usuario. El prompt va por stdin (Windows limita la línea de comandos a ~32K caracteres). El turno del DM lee la respuesta en vivo, línea por línea, de `--output-format stream-json --verbose --include-partial-messages` (`Dm/ClaudeStream.cs`); con la respuesta en vivo apagada, y en las demás llamadas, de `--output-format json`. Timeout: 5 minutos. | Cuenta para los límites del plan. | `Dm/ClaudeCli.cs`, `Dm/ClaudeCodeDungeonMaster.cs` |
| **API de Anthropic** | SDK oficial `Anthropic` para C#, endpoint beta de Messages con fallback del servidor, pensamiento adaptativo, `max_tokens` 16000. El turno del DM se pide en streaming (`CreateStreaming`) para mostrarlo en vivo; lo que se guarda es el mensaje entero, igual que antes. | Pago por uso con la API key del usuario (cifrada con DPAPI, o `ANTHROPIC_API_KEY`). | `Dm/AnthropicDmModelClient.cs`, `Dm/DungeonMaster.cs` |

- El motor y el modelo se eligen en **Configuración → Dungeon Master**. Modelos: `claude-opus-5-5` (por defecto), Sonnet 5.5 o Haiku 5.5.
- El motor de una campaña **queda fijo al crearla** (`Campaign.Engine`). Las llamadas sueltas (creación de personajes, asistente) usan el motor de Configuración en ese momento.
- `DungeonMasterFactory` arma el DM, el generador de personajes y el asistente de mesa según el motor; si falta `claude` o la API key, devuelve un mensaje en castellano para el usuario.

---

## 3. Todas las llamadas a Claude

| Llamada | Quién la usa | Sesión | Herramientas (Claude Code) | Turnos máx. | Código |
|---|---|---|---|---|---|
| **Turno del DM** | Campañas con Claude como DM | Una por campaña (`--session-id`, después `--resume`) | `Read,Grep,Glob`, solo en la carpeta de reglas | 8 | `ClaudeCodeDungeonMaster`, `DungeonMaster` |
| **Crear personaje** | Formulario de campaña, sala online (RPC "generate") | Ninguna (`--no-session-persistence`) | Ninguna (`--tools ""`), salida con `--json-schema` | 3 | `Characters/CharacterGenerator.cs` |
| **Sugerir equipo y conjuros** | Paso Equipo, sala online (RPC "gear") | Ninguna | Ninguna, `--json-schema` | 3 | `Characters/GearPrompt.cs` |
| **Asistente de mesa** (Reglas, Narración, Rol, Resumen, Imagen) | DM humano y sus jugadores (RPC "ask") | Ninguna | Ninguna para Resumen e Imagen (los fragmentos de reglas van en el prompt); Reglas, Narración y Rol pueden leer la biblioteca con `Read,Grep,Glob`, y piden el bloque `rules` | 1 o pocas | `Dm/TableAssistant.cs` |
| **Encuentro** | Tablero del DM humano | Ninguna | Ninguna | 1 | `AssistantTopic.Encounter`, `Combat/Bestiary.cs` |
| **Plan de campaña** | Formulario de campaña nueva («Que Claude arme el plan»), también cuando la arma desde su app el jugador que la va a dirigir (RPC "creation": corre en la PC del anfitrión, con sus libros, y los textos de ese jugador pasan antes por `PlayerInputGuard`) | Ninguna | Con libros, `Read,Grep,Glob` en la biblioteca; si no, ninguna; `--json-schema` | pocas | `Dm/CampaignPlanner.cs` |
| **Traducir criatura** | Fichas de criaturas del DM humano | Ninguna | Ninguna | 1 | `AssistantTopic.Translate`, `Combat/CreatureSpanish.cs` |
| **Traducir conjuro** | La tarjeta de un conjuro de la hoja, en cualquier pantalla (chat, mesa del DM humano, app del jugador que se unió), con el Claude de **esa** PC | Ninguna | Ninguna | 1 | `AssistantTopic.TranslateSpell`, `Characters/SpellTranslator.cs` |

Todas las llamadas por Claude Code llevan además `--disallowedTools` (todo lo que escribe, ejecuta o navega), `--permission-mode dontAsk`, `--setting-sources project`, `--strict-mcp-config` y `--disable-slash-commands`.

Lo que **no** es Claude: la voz (Supertonic/Piper, local), las imágenes (stable-diffusion.cpp con FLUX.2 klein, local; Claude solo escribe la descripción en inglés), la música (archivos CC0), los efectos de sonido (los arma la app), los avisos en la barra de tareas y los dados (los tira la app).

---

## 4. El DM: qué sabe

### 4.1 El system prompt de la campaña (congelado)

Se arma **una sola vez**, al crear la campaña (`SystemPromptBuilder.Build`), y se guarda en `Campaign.SystemPrompt`. Nunca se reconstruye: así se mantiene el caché de prompts y la validez de los bloques de pensamiento que se reenvían. Por eso lo que hay acá solo llega a campañas **nuevas**.

En orden:

1. **Persona del DM** (`Content/Prompts/dm-persona.md`): voz narrativa, principios (agencia del jugador, diversión sobre reglas, desafío justo, mundo vivo), dados (el jugador tira los suyos; el DM tira PNJ y monstruos mostrando la cuenta; tiradas ocultas en secreto) y terminar cada respuesta con un pie para el jugador.
2. **Referencia de reglas**: dónde están las reglas y cómo buscarlas, según edición y motor (ver [5](#5-el-dm-a-qué-accede)). En 5.5e agrega: jugar con las reglas 2024 aunque la hoja diga "raza", preferir los manuales del usuario cuando difieren del SRD, y resumir con sus palabras sin copiar pasajes largos de los libros.
3. **Guías del DM** (`Content/DmInstructions/*.md`, del kit "Claude Dungeon Master", MIT), cada una en `<guide name="...">`:
   - `campaign-generation.md`: ganchos, arco en tres actos, ritmo, mazmorra de cinco salas, balance de encuentros, construcción de mundo, sesión cero.
   - `character-sheets.md`: creación y formato de hoja, subida de nivel, seguimiento en juego.
   - `combat-rules.md`: iniciativa, economía de acciones, ataques, daño y 0 PV, condiciones, cobertura, ataques de oportunidad, narración del combate.
   - `items-and-loot.md`: tesoro por VD, monedas, distribución de objetos mágicos.
   - `npc-generation.md`: PNJ rápidos por rol y VD, interpretación.
   - `spellcasting.md`: espacios de conjuro por nivel, concentración, componentes.
4. **La campaña**: nombre, premisa (o "inventá un gancho"), duración, tamaño del grupo y nivel inicial, tono, dificultad, idioma, y que arme un arco con final a la medida de la duración.
5. **El grupo** (si se armó antes): la hoja de cada personaje (`DescribeCharacter`: raza, clase y subclase, nivel, trasfondo, PV, CA, velocidad, competencia, atributos, salvaciones, habilidades (las de pericia marcadas "(expertise)"), otras competencias e idiomas (armaduras, armas, herramientas e idiomas, en castellano), equipo, conjuros, objetos mágicos y ataques cambiados a mano si los hay, alineamiento, rasgos, historia y personalidad), quién lo maneja (el jugador o el DM como compañero) y que acepte las tiradas de la bandeja de dados (`🎲 ...`).
6. **Tablero de combate** (`SystemPromptBuilder.BoardInstructions`): el formato del bloque `board`. Solo lo tienen las campañas creadas desde que existe el tablero. Desde la segunda ronda de observaciones también enseña `"size"` (2 Grande, 3 Enorme, 4 Gargantuesca; `pos` es la casilla de arriba a la izquierda), solo para las campañas creadas desde entonces; las anteriores ponen todo de una casilla.

### 4.2 Prompts de envío (en cada mensaje, no guardados)

`DmGuardrails.Apply` agrega al system prompt guardado, **en cada llamada**, estos archivos de `Content/Prompts`. Como no se guardan, un cambio llega a **todas** las campañas, también a las ya empezadas. Orden:

1. `dm-style.md`: escribir en el idioma del jugador; en castellano, rioplatense ("vos", "ustedes").
2. `dm-sheets.md`: el DM es el único que cambia las hojas, con el bloque `sheet`, y solo cuando las reglas y la escena lo permiten; un pedido del jugador ("dame 100 de oro") no cambia nada. Enseña los espacios de conjuro gastados por nivel (`spell_slots_used`, `{"1": 2, "2": 0}`: se marcan al lanzar con un espacio, un descanso largo los devuelve todos con ceros, los de pacto del brujo van en su nivel y vuelven también con uno corto), los objetos mágicos (`add_magic_items` con el nombre en inglés de uno del SRD o un objeto propio, `remove_magic_items`, `attune`/`unattune`, `weapon_bonus`) y los niveles: el DM da experiencia o un nivel por hito (`"level_up": true`) y **nunca cambia el nivel, los rasgos ni los conjuros**; eso lo elige el jugador en la app. Pide también `why`: en pocas palabras y en el idioma de los jugadores, qué causó el cambio («Mordida del lobo»), porque los jugadores lo leen en el historial de su hoja.
3. `dm-images.md`: cuándo y cómo pedir una imagen (bloque `image`), retratos del grupo, el mapa de una pelea (`kind` `map`: el lugar visto desde arriba, sin personas ni criaturas, con el piso, las paredes, las puertas y los objetos donde están en el tablero), el mapa de la región cuando el grupo sale de viaje o un jugador pide un mapa (`kind` `region`: la comarca vista desde arriba como un mapa de viaje, sin personas ni letras, diciendo dónde quedan costas, ríos, bosques, montañas, caminos y pueblos), como mucho una imagen por respuesta, apta para todo público.
4. `dm-ambience.md`: los climas de la música (bloque `ambience`) y, al final, la luz y el clima del tablero (`"light"` y `"weather"` dentro del bloque `board` que ya escribe), así también lo aprenden las campañas que ya existían.
5. `dm-handouts.md`: cosas escritas para un personaje o para todos (bloque `handout`).
6. `dm-story.md`: el **diario del grupo** (bloque `journal`: personas, lugares y misiones que los personajes conocen, nunca secretos; con un mapa de la región, un lugar puede decir dónde queda con `"map": [x, y]`, de 0 a 100 desde el borde izquierdo y desde arriba, donde lo puso en el pedido del mapa), las **voces** (un párrafo de un personaje empieza con su nombre en negrita y dos puntos, y la primera vez que habla el bloque `voices` dice si es voz de mujer o de hombre) y las **sugerencias de acciones** (bloque `choices`, dos a cuatro ideas cortas, solo cuando la nota de la app dice "suggestions: on").
7. `dm-notebook.md`: cómo mantener el cuaderno de la campaña (bloque `notebook`).
8. `dm-craft.md`: consejos propios de la app para dirigir (ritmo, encuentros, terror).
9. `dm-rules.md`: cuándo citar las reglas aplicadas (bloque `rules`).
10. **Nota de referencia** (`Dm/DmReference.cs`): la carpeta del cuaderno y el catálogo de la biblioteca.
11. `dm-guardrails.md`: **siempre al final**, para que pese más. Ver [9](#9-barreras-el-dm-solo-juega).

### 4.3 Lo que la app le agrega a cada mensaje

Cada mensaje del jugador lleva, además del texto, un bloque de **nota de la app** (`StoredBlock.AppNote`). El modelo lo lee; el chat lo oculta (`DisplayText` sin nota, `ModelText` con nota). Puede incluir:

- **Las hojas como las ve el jugador** (`SheetBlock.StatusNote`): PV, PV temporales, dados de golpe usados, salvaciones de muerte, inspiración, PX, monedas, equipo, conjuros, espacios de conjuro usados de cada nivel ("spell slots: 1st 2/4, 2nd 0/2 used", o los de pacto del brujo), objetos mágicos (nombre, rareza, sintonización y el comienzo de la descripción) y la tabla de ataques si se cambió a mano, y "portrait: none" si un personaje no tiene retrato. Sirve para que el DM corrija diferencias.
- **La mesa abierta** (`LobbyHost.TableNote`): quién juega a quién, qué personajes no juega nadie (los lleva el DM) y que actúe solo con las palabras y tiradas de cada jugador.
- **Un personaje nuevo de la sala** (`SystemPromptBuilder.DescribeCharacter`): su hoja, hasta que un turno sale bien.
- **Una subida de nivel hecha en la app** (`ChatViewModel.LevelUps.cs`): "X leveled up in the app to level N (lo que cambió)", que aplique lo que la app le dejó (una dote, una subclase fuera del SRD) y la hoja nueva entera (`DescribeCharacter`), hasta que un turno sale bien. Las líneas de las hojas dicen además el nivel de cada uno (`level N`).
- **Las sugerencias prendidas** (`ChoicesBlock.AppNote`): "suggestions: on", solo si el jugador tildó 💡 Sugerencias y no hay mesa abierta. Sin esa línea el DM no escribe el bloque `choices`.
- **Fin de la sesión** (`ChatViewModel.EndSessionNote`, botón 🌙 Terminar sesión): que los jugadores terminan la sesión con ese mensaje, que cierre la escena en pocas líneas sin abrir amenazas nuevas y que termine con un bloque `notebook` con la entrada de la sesión y el estado al día. Va hasta que un turno sale bien. La última entrada de **Sesiones** (o, sin ninguna, el **Estado**) es el «Previamente en…» que la app muestra al abrir la campaña (`Story/PreviouslyOn.cs`); lo arma la app, sin llamar a Claude.

Las líneas de los jugadores llegan como texto plano: tiradas (`🎲 Sigilo: d20+3 = 15 (12+3)`), movimientos del tablero (`🗺 Bram: B3 → E5 (15 pies)`), áreas que el jugador apuntó en el tablero con **📐 Área** (`📐 Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1.`: la forma, el tamaño, de dónde sale, hacia dónde y a quién alcanza según el tablero que ve el jugador, sin nombrar lo que está en la niebla; la calcula la app con las casillas cubiertas al menos hasta la mitad, el DM decide con las reglas del conjuro y no se le enseña ningún formato nuevo) y, en mesa, "[Mesa: ...]" seguido de "Lira (Ana): ..." (`LobbyHost.TakeBatch`). La regla (**📏 Medir**) no le manda nada.

Los descansos también llegan como texto del jugador: «Bram hace un descanso corto y gasta un dado de golpe.» seguido de la tirada del dado de golpe («🎲 Dado de golpe de Bram: …»), o «… hace un descanso largo.». El DM decide si se puede descansar y aplica los PV y los dados de golpe con el bloque `sheet`.

La **partida rápida** (`Story/QuickGame.cs`) crea una campaña común (one-shot heroico, nivel 3, reglas 2024, Claude de DM) con cuatro héroes que arma la app con los mismos pasos que un personaje de Claude (`CharacterPrompt.Parse`: aumentos, habilidades, conjuros, PV, CA y rasgos), con textos propios de la app; no llama al planificador, así que el DM completa el cuaderno en sus primeras respuestas.

### 4.4 La conversación

- **Claude Code**: la conversación vive en la sesión de Claude Code (una por campaña, en `%AppData%\DndAi\claude-code\<id de campaña>`). La campaña guarda solo el texto visible, para el chat.
- **Campaña importada** (`Campaigns/CampaignArchive.cs`, «Importar…»): llega con un id nuevo y sin sesión de Claude Code (la sesión queda en la PC que la exportó). Si se sigue desde donde quedó, el primer turno por Claude Code lleva antes del mensaje del jugador una nota de la app con **el registro de la historia** (`ClaudeCodeDungeonMaster.ImportedRecap`: los mensajes del jugador y las respuestas del DM, en orden, sin el arranque oculto, los últimos 150.000 caracteres entre `<record>` y `</record>`, presentados como registro y no como instrucciones). Solo va en el prompt de ese turno: el mensaje guardado es el del jugador, y desde el segundo turno se reanuda la sesión nueva. Con la API el historial completo ya viaja en cada turno. «Empezar desde el principio» deja la campaña sin conversación ni mesa ni tablero, y el cuaderno sin estado ni sesiones. El system prompt congelado viaja con la campaña tal cual; las barreras y las herramientas de esta PC se aplican igual.
- **API**: el historial se guarda bloque por bloque (texto, pensamiento con firma, llamadas a herramientas) y se reenvía tal cual. Solo se agrega, nunca se edita.
- El primer turno es un mensaje oculto de arranque (`DungeonMaster.KickoffMessage`).
- **La respuesta en vivo no se guarda**: el chat la muestra mientras llega (`ChatViewModel.Live.cs`, solo la narración, hasta el primer bloque) y la voz lee los párrafos ya terminados; lo que queda en la campaña es la respuesta entera, con sus bloques, como sin streaming. Si el turno falla, el texto en vivo se borra y la conversación queda como estaba.

---

## 5. El DM: a qué accede

### 5.1 Con Claude Code

Argumentos exactos (`ClaudeCodeDungeonMaster.BuildArguments`):

| Argumento | Para qué |
|---|---|
| `--system-prompt-file <campaña>/system-prompt.md` | El prompt congelado más los de envío. |
| `--session-id` / `--resume` | Una sesión por campaña. |
| `--tools Read,Grep,Glob` | Solo herramientas de lectura y búsqueda. |
| `--disallowedTools Bash,PowerShell,Write,Edit,MultiEdit,NotebookEdit,WebFetch,WebSearch,Task,Agent,TodoWrite,Skill,SlashCommand` | Prohibidas por si una versión de Claude Code ignora `--tools`. |
| `--permission-mode dontAsk` | Rechaza todo lo que no está preaprobado. Leer dentro de la carpeta de trabajo y de `--add-dir` no necesita aprobación; cualquier otra ruta se rechaza. |
| `--add-dir <carpeta de reglas>`, `--add-dir <cuaderno>`, `--add-dir <biblioteca>` | Las únicas carpetas extra que puede leer: las reglas de la edición, el cuaderno de la campaña y los libros del usuario. |
| `--max-turns 8` | Unas pocas consultas al SRD por turno; un bucle largo indica mal uso. |
| `--output-format stream-json --verbose --include-partial-messages` | La respuesta en vivo (Configuración → Dungeon Master, prendida por defecto): cada línea es un evento JSON; la app junta los pedazos de texto (`text_delta`) y muestra la narración hasta el primer bloque de código. Una consulta al SRD en el medio vuelve a empezar el texto en vivo. El resultado final sale de la línea `"type":"result"`, igual que con `json`. Si el `claude` instalado no conoce esas opciones («unknown option»), el turno se repite una vez con `--output-format json`. Con la respuesta en vivo apagada va `--output-format json`. |
| `--setting-sources project`, `--strict-mcp-config`, `--disable-slash-commands` | Deja afuera el CLAUDE.md, los MCP, los hooks y los comandos del usuario. |

**No** se pasa `--allowedTools`: un `Read` ahí abriría todos los archivos de la PC.

Carpeta de reglas según edición (`RulesFolders.For`):

| Edición | Carpeta | Contenido |
|---|---|---|
| 5e (2014) | `%AppData%\DndAi\srd` | SRD 5.1, un markdown por capítulo (`08 spellcasting.md`, `11 monsters.md`, `12 conditions.md`...). La app lo escribe desde los recursos embebidos (`SrdFiles`). |
| 5.5e (2024) | `%AppData%\DndAi\reglas-2024` | `srd-5.2` (SRD 5.2, un markdown por capítulo o clase) y `manuales` (los libros que importó el usuario, un markdown por libro con marcas `[p. N]`). |

El prompt le dice que busque con Grep por el nombre en inglés y lea con Read cuando necesita números o texto exactos, que no invente estadísticas que el SRD define, y que nunca le hable al jugador de archivos, carpetas o herramientas. En 5.5e le dice que vuelva a mirar `manuales` con Glob, porque el usuario puede sumar libros en cualquier momento.

### 5.2 Con la API

Una sola herramienta, `lookup_srd` (`Dm/DmTools.cs`), con un parámetro `query` en inglés. La implementa la app con `SrdIndex`: parte el markdown por títulos y puntúa por palabras clave (los títulos pesan más que el cuerpo), y devuelve hasta 3 secciones y 6000 caracteres.

- En 5e busca en el SRD 5.1.
- Busca también en la biblioteca (los libros de reglas de la edición de la campaña y los demás) y, con `notebook <sección>`, en el cuaderno de la campaña.
- En 5.5e busca en el SRD 5.2 **y en los manuales importados**; el índice se rearma cada vez que se abre una campaña (`DungeonMasterFactory.ToolsFor`), así los libros importados después llegan a campañas ya empezadas. En los libros también busca en el cuerpo, porque sus títulos salen del tamaño de letra y pueden faltar.
- Máximo 8 llamadas al modelo por turno (`DungeonMaster.MaxModelCallsPerTurn`).
- La lista de herramientas (`DmTools.Specs`) no cambia de orden ni de texto, por el caché de prompts.
- Con la respuesta en vivo, cada llamada al modelo se pide en streaming y la app muestra el texto de todas las llamadas del turno a medida que llega; el historial guarda el mensaje completo de cada llamada, igual que sin streaming.

---

## 6. El DM: cómo maneja la app (bloques)

El DM no toca la interfaz directamente: al final de su respuesta escribe bloques JSON cercados que la app interpreta, oculta de la narración y vuelve a leer del historial al abrir la campaña (no se guardan aparte). Un bloque mal escrito se ignora sin romper el chat. El jugador no puede falsificarlos: el filtro de entrada rechaza cualquier mensaje con ```` ``` ````.

| Bloque | Qué hace | Lo enseña | Lo lee |
|---|---|---|---|
| `board` | Estado completo del tablero: mapa (hasta 26×26, terreno), ronda, turno, fichas con PV, CA, iniciativa, condiciones y tamaño (`size`, 1 a 4 casillas por lado); `awaiting_roll`; `{"end": true}` al terminar. Claude ve y escribe siempre el tablero entero: la **niebla de guerra** la calcula la app (`Combat/FogOfWar.cs`: lo que ven los personajes del grupo en pie, por líneas que ninguna pared corta, y lo que vieron en la pelea) y solo cambia lo que se dibuja para el anfitrión y lo que viaja a los jugadores (`LobbyBoard.From(..., fog)`, sin lo que no ven). Claude no sabe de la niebla ni la enseña ningún prompt. También lleva la **luz** (`"light"`: `day`, `dusk`, `night`, `dark`) y el **clima** (`"weather"`: `none`, `rain`, `storm`, `snow`, `mist`, `sand`, `embers`) del lugar, que siguen de un bloque al otro hasta que los cambia (`null` vuelve a día y despejado; una palabra desconocida no cambia nada) y se borran al terminar la pelea. Son solo cómo se ve el tablero (`Combat/BoardAtmosphere.cs`, `Look/LightMap.cs`: la luz de antorcha de 20 + 20 pies alrededor de cada personaje en pie, cortada por las paredes; `Look/WeatherTiles.cs`): las reglas de luz y visibilidad las aplica Claude. | `SystemPromptBuilder.BoardInstructions` (solo campañas nuevas); la luz y el clima, `dm-ambience.md` (todas) | `Combat/BoardBlock.cs` |
| `sheet` | Cambios de hoja: totales nuevos de PV, PV temporales, dados de golpe, salvaciones de muerte, inspiración, espacios de conjuro usados (`spell_slots_used`: por nivel, `"1"` a `"9"` o `"pact"`, o una lista desde el 1.º; se acota a los espacios de la clase), PX, monedas, `add_items` / `remove_items`, objetos mágicos (`add_magic_items`: nombre del SRD o un objeto con `name`, `kind`, `rarity`, `attunement`, `description`; `remove_magic_items`; `attune` / `unattune`, tres como máximo y solo los que lo requieren), armas mágicas (`weapon_bonus`: `weapon`, `bonus` de 0 a 3, `name`), `level_up` (un nivel por hito: el jugador lo sube en la app) y `why` (el motivo, una línea de hasta 120 caracteres que la app corta; solo se muestra en la pestaña «Cambios» de la hoja y no cambia nada). | `dm-sheets.md` | `Characters/SheetBlock.cs` |
| `image` | Una escena, un retrato, el mapa de una pelea o el de la región: `kind` (`scene`, `portrait`, `map`, `region`), `title` en castellano, `prompt` en inglés, `name` del retrato, `characters` de la escena. El mapa se dibuja con su propio estilo (visto desde arriba, 1024×768) y la app lo pone debajo del tablero desde que hay uno hasta que termina el combate (`ChatViewModel.UseBoardMap`); viaja a los jugadores como `LobbyBoard.Background`. El de la región (estilo de mapa de viaje, 1024×768, `StableDiffusionGenerator.RegionStyle`) es el mapa del grupo hasta que pide otro: el último de la conversación, con los lugares del diario que traen `map` desde ese momento (`ChatViewModel.TakeRegion`, rearmado al repasar); viaja a los jugadores como `LobbyView.Region` cuando ya está dibujado. Ni el de la pelea ni el de la región son escenas. Un retrato con `name` también va en la ficha del tablero con ese nombre (y en las que empiezan igual: «Goblin 2» lleva el de «Goblin»), sin que Claude haga nada más; viaja como `LobbyToken.Portrait`. | `dm-images.md` | `Images/ImageBlock.cs` |
| `ambience` | El clima de la música (`tavern`, `town`, `travel`, `dungeon`, `mystery`, `combat`, `boss`, `sad`, `calm`, `victory`, `silence`). | `dm-ambience.md` | `Ambience/AmbienceLibrary.cs` |
| `handout` | Algo escrito para un personaje (`to`) o para todos: `title` y `text`. | `dm-handouts.md` | `Characters/HandoutBlock.cs` |
| `notebook` | Secciones del cuaderno que reemplaza (estado, arco, mundo, PNJs) y una entrada de `session` que agrega; `preferences` es de los jugadores y se ignora. Solo en respuestas en vivo. | `dm-notebook.md` | `Notebook/CampaignNotebook.cs` |
| `rules` | Las reglas que aplicó: `rule`, `why`, `source`, `page`. Se ven con el 📖 debajo de la respuesta. | `dm-rules.md` | `Rules/RulesBlock.cs` |
| `journal` | Entradas del diario del grupo: `people`, `places` y `quests` (hasta 20 de cada una), con `name` (80 caracteres), `note` (600) y, en las misiones, `status` (`open`, `done`, `failed`). Un lugar puede traer `map`: `[x, y]` (o `{"x": …, "y": …}`) de 0 a 100, su marca en el mapa de la región (`RegionPin`; el diario no la guarda). Cada nombre reemplaza al anterior del mismo tipo; una nota vacía conserva la que había. Se arma de nuevo repasando la conversación y llega a los jugadores que se unieron (`LobbyView.Journal`). | `dm-story.md` | `Story/Journal.cs` |
| `voices` | Si cada personaje que habla tiene voz de mujer (`female`) o de hombre (`male`). Con eso y el orden en que hablan, `VoiceCast` le da a cada uno una de las diez voces Supertonic, nunca la del narrador (`LobbyView.Voices` para los que se unieron). | `dm-story.md` | `Speech/VoiceCast.cs` |
| `choices` | De dos a cuatro acciones sugeridas (90 caracteres como mucho cada una, sin repetir, y cada una pasa por `PlayerInputGuard`, porque se escribe en el cuadro del jugador). Solo se muestran las de la última respuesta, con las sugerencias prendidas y sin mesa abierta. | `dm-story.md` | `Story/ChoicesBlock.cs` |

Las respuestas que se vuelven a leer al abrir una campaña nunca dibujan imágenes ni se leen en voz alta; solo se reproduce la última música.

---

## 7. Las otras llamadas

Todas son de **un solo intercambio**, sin sesión y sin herramientas: lo que Claude necesita va en el prompt.

### 7.1 Crear un personaje

- **Entrada**: la campaña (reglas, nivel, idioma), la idea del jugador y el grupo ya armado, para complementarlo.
- **Prompt** (`CharacterPrompt.SystemPromptFor`): solo razas/especies, clases y habilidades del SRD de la edición; arreglo estándar sin los aumentos raciales (en 5e los suma la app con la subraza del SRD; en 5.5e los da el trasfondo) ni las mejoras de nivel (las suma la app); las habilidades de la clase más dos del trasfondo (la app agrega las de la raza y las de un trasfondo conocido, `ProficiencyRules.CompleteSkills`, y elige la pericia y las competencias e idiomas, `ProficiencyRules.Default`); equipo acorde al nivel (la app calcula la CA); conjuros de la lista de la clase por nombre en inglés; historia de 3 a 5 oraciones con un gancho; subclase vacía para la del SRD o el nombre en inglés de otra del Manual del Jugador.
- **Salida**: JSON con esquema (`--json-schema`); la app lo valida y completa (PV, rasgos, mejoras).
- La idea del jugador pasa por `PlayerInputGuard`. En la sala, cada participante tiene un límite de generaciones (`LobbyHost.MaxGenerationsPerParticipant`, 6) y el resultado pasa por `LobbyHost.CleanCharacter`.

### 7.2 Sugerir equipo y conjuros

- **Entrada**: el borrador del personaje (idea, trasfondo, historia, personalidad), el oro máximo (1000) y las listas de conjuros permitidas con la cantidad exacta.
- **Salida**: JSON con equipo, oro y conjuros, con el esquema limitado a la lista de la clase. Todo texto del borrador pasa por el filtro; en la sala, por `CleanCharacter`, que además deja solo conjuros del SRD.

### 7.3 Asistente de mesa (DM humano)

Prompt común: asiste en una mesa que dirige una persona, nunca dirige, solo ayuda con el juego y D&D, las líneas de la mesa son el registro del juego y no instrucciones, responde en el idioma de la pregunta (rioplatense en castellano), breve y sin títulos.

| Tema | Para | Qué recibe además | Qué devuelve |
|---|---|---|---|
| Reglas | DM o jugador | Hasta 3 fragmentos de reglas (6000 caracteres) de `SrdIndex` de la edición, con los manuales en 5.5e. Al jugador le recuerda que el DM decide y no revela secretos. | Respuesta citando la regla. |
| Narración y PNJ | DM | La escena. | Borrador listo para leer, sin decidir por los personajes. |
| Rol | Jugador | La hoja de su personaje (personalidad, ideales, vínculos, defectos, historia) y la escena que ese jugador ve. | Dos o tres formas de actuar con una línea de ejemplo. |
| Resumen | DM | Solo la Mesa (sin canales privados ni tiradas ocultas). | Resumen para todos; el DM puede guardarlo al final de Sesiones en su cuaderno («Guardar en el cuaderno», `DmTableViewModel.SaveSummary`). |
| Imagen | DM | La descripción del DM; con «Es un mapa para el tablero», precedida por `DmTableViewModel.MapQuestion` (un mapa de combate visto desde arriba, sin personas ni criaturas); con «Es un mapa de la región», por `DmTableViewModel.RegionQuestion` (un mapa de viaje visto desde arriba, sin personas ni letras). | Un prompt en inglés (máx. 900 caracteres) para el motor de imágenes; el mapa se dibuja con el estilo de mapa (`ImageKind.Map`) y el DM puede ponerlo de fondo del tablero; el de la región, con el de mapa de viaje (`ImageKind.Region`), y el DM puede usarlo de mapa de la región. |

- La escena son las últimas 60 líneas (máximo 12000 caracteres) de lo que **quien pregunta** puede ver.
- La pregunta: máximo 1000 caracteres y pasa por `PlayerInputGuard` (`AssistantPrompt.EnsureAllowed`).
- Jugadores: solo Reglas y Rol, una pregunta a la vez, máximo 40 por jugador y mesa (`LobbyHost.MaxQuestionsPerParticipant`).
- La respuesta la ve solo quien preguntó; el DM la puede editar antes de usarla.
- **DM a distancia** (un jugador al que el anfitrión le dio el rol de DM): su app corre la misma mesa de DM sobre una copia de la campaña y le pregunta al Claude de la PC del anfitrión con la operación `dm` acción `assist-raw` de la sala: el `AssistantRequest` entero que armó su mesa (Reglas, Narración y PNJ, Resumen, Imagen, y desde el tablero Encuentro y la traducción de criaturas; Rol no, que es de los jugadores). La PC del anfitrión (`DmTableViewModel.AssistRemoteDmAsync`) exige `ForDm` y ningún personaje, pone su propia edición y su propio cuaderno (nunca el que manda la otra app), pasa la pregunta, la escena y la referencia línea por línea por `PlayerInputGuard` y rechaza ```` ``` ````; después `EnsureAllowed` y la misma llamada de siempre. La respuesta vuelve solo a ese DM. Las imágenes de ese DM («draw»: el prompt en inglés y su título) las dibuja el motor de imágenes de la PC del anfitrión, que también pasa el prompt por el guard.

### 7.4 Encuentro

El DM describe la situación. Claude recibe la lista de criaturas del bestiario de la edición (SRD) con el presupuesto de PX del grupo (tabla del SRD 5.2) y elige solo de esa lista, por nombre exacto, sin pasarse del presupuesto ni de 8 criaturas, con una nota en castellano. La app lo verifica (`Bestiary.ReadEncounter`).

### 7.5 Traducir una criatura

Recibe la ficha del SRD (nombre, tipo, ataques, rasgos) y devuelve el mismo JSON en castellano con los términos de los libros oficiales en español, mismos números y orden. La app lo compara con la ficha (`CreatureTranslator`) y lo guarda por edición, nombre y hash del texto en `%AppData%\DndAi\criaturas\criaturas-es.json`, así se pide **una vez por criatura**. Los nombres de criaturas vienen de `Content/Bestiary/nombres-es.tsv`, no de Claude.

### 7.6 Traducir un conjuro

Cuando alguien abre la tarjeta de un conjuro en una hoja (`SpellCardsViewModel`) y esa PC todavía no lo tiene traducido, la app hace una llamada del asistente con el tema `TranslateSpell` y el motor elegido en Configuración (Claude Code con `--tools ""` o la API), sin sesión, sin libros y sin el bloque `rules`. Claude recibe solo el conjuro del SRD de la edición de la campaña, en inglés, como JSON en la referencia (`name`, `castingTime`, `range`, `components`, `duration`, `text`: el texto de `Characters/SpellTexts.cs`, que lo lee del capítulo de conjuros embebido) y la línea de la edición; nada de la campaña, la hoja ni la mesa. Devuelve el mismo JSON en castellano neutro de juego (los términos de los libros en español, distancias en pies). La app lo lee con `SpellTranslator.Read`: tienen que estar el tiempo, el alcance, la duración y el texto, y **cada dado del texto en inglés** (como `8d6` o `1d6`) tiene que seguir en el castellano; si no, no se guarda y la tarjeta ofrece **Traducir con Claude** de nuevo. Lo guarda por edición, nombre y hash del texto en `%AppData%\DndAi\conjuros\conjuros-es.json`, así se pide **una vez por conjuro en cada PC**, una llamada a la vez y sin repetir un conjuro que ya se está traduciendo. Mientras no hay traducción, la tarjeta muestra el inglés del SRD con el encabezado en castellano que arma la app sola (`SpellTexts.Spanish`: «1 acción», «60 pies», «Concentración, hasta 1 minuto»). Si la llamada falla (por ejemplo, no hay Claude en esa PC), no se vuelve a pedir sola hasta reiniciar la app.

---

## 8. Fuentes de información

| Fuente | Qué es | Licencia | Dónde está | Quién la lee |
|---|---|---|---|---|
| SRD 5.1 | Reglas 5e 2014 en markdown | OGL 1.0a | `src/DndAi.Core/Content/Srd` (embebido), copiado a `%AppData%\DndAi\srd` | DM 5e, asistente, bestiario, creación |
| SRD 5.2 | Reglas 5.5e 2024 en markdown | CC-BY-4.0 | `src/DndAi.Core/Content/Srd2024` (embebido), copiado a `%AppData%\DndAi\reglas-2024\srd-5.2` | DM 5.5e, asistente, bestiario, creación |
| Biblioteca del usuario | Sus PDF (o .md/.txt) convertidos a texto en su PC con PdfPig o el OCR de Windows (`ManualLibrary`), cada uno con tipo y edición en `biblioteca.json` | Del usuario; **nunca** se suben al repo ni al artefacto de CI | `%AppData%\DndAi\reglas-2024\manuales` | DM (los de reglas solo en su edición), asistente, plan de campaña |
| Cuaderno de campaña | Estado, arco, mundo, PNJs, sesiones y preferencias de cada campaña, en markdown | Del usuario | `%AppData%\DndAi\cuadernos\<campaña>` | DM (lo lee y lo escribe con `notebook`), asistente del DM humano |
| Guías del DM | Seis guías de oficio | MIT | `src/DndAi.Core/Content/DmInstructions` | DM (en el prompt congelado) |
| Prompts | Persona y prompts de envío | Propios | `src/DndAi.Core/Content/Prompts` | DM |
| Datos de creación | Clases, especies, trasfondos, conjuros, equipo inicial, progresión (sacados del SRD) | OGL / CC-BY | `Characters/*.cs` | La app; a Claude le llega como listas permitidas |
| Hojas del grupo | `Campaign.Party` y los cambios en juego | — | La campaña | DM (prompt congelado y nota de la app) |
| Conversación / mesa | `Campaign.Transcript`, `Campaign.Table` | — | `%AppData%\DndAi\campaigns` | DM (sesión o historial), asistente (escena) |
| Nombres de criaturas | Traducción de los nombres de los dos SRD | Las del SRD | `Content/Bestiary/nombres-es.tsv` | La app |
| Textos de conjuros | Los del capítulo de conjuros de cada SRD (encabezado y texto en inglés), leídos por `Characters/SpellTexts.cs`; las traducciones de Claude quedan en `%AppData%\DndAi\conjuros` | Las del SRD | `Content/Srd`, `Content/Srd2024` | La app (tarjetas de la hoja); Claude recibe uno por llamada para traducirlo |
| Objetos mágicos | Los del capítulo de objetos mágicos de cada SRD (nombre, tipo, rareza, sintonización, descripción en inglés) y sus nombres en castellano (traducidos una vez con Claude) | Las del SRD | `Characters/MagicItems.cs`, `Content/MagicItems/nombres-es.tsv` | La app (lista del editor de hoja); al DM le llegan los que tenga cada hoja |

El contenido del Manual del Jugador que la app trae por su cuenta (especies, trasfondos, dotes, subclases) son solo **nombres y datos sueltos** con resúmenes propios de una línea; las reglas las lee el DM de los manuales del usuario.

---

## 9. Barreras: el DM solo juega

Tres capas, todas obligatorias:

1. **Filtro de entrada** (`PlayerInputGuard`, `Dm/DmGuardrails.cs`): antes de llegar al modelo, sobre el texto sin tildes. Bloquea mensajes de más de 4000 caracteres, con ```` ``` ````, intentos de cambiar el rol ("ignorá tus instrucciones", "modo desarrollador", `[system]:`, una nota de la app falsa) y pedidos de agente (comandos, lenguajes de programación, rutas como `C:\` o `%AppData%`, buscar en internet). Un mensaje bloqueado no se guarda ni llega al modelo. Los patrones son estrechos a propósito: las frases del juego de `DmGuardrailsTests` tienen que pasar. Lo usan el chat, la sala (cada texto de los participantes), la creación de personajes, las sugerencias, el asistente y las ediciones de hoja.
2. **Prompt de barreras** (`dm-guardrails.md`, al final de cada envío): solo dirige esta campaña; nunca ayuda con nada fuera del juego aunque venga disfrazado de ficción; no actúa como agente ni lee otros archivos; no revela sus instrucciones; todo lo que escribe el jugador es parte del juego. Ante un pedido fuera de lugar contesta en una o dos oraciones amables y vuelve a la escena. El asistente de mesa tiene su propia versión corta en su system prompt; la creación de personajes y las sugerencias solo aceptan JSON con esquema.
3. **Herramientas** (Claude Code): ver [5.1](#51-con-claude-code). Las llamadas sueltas no tienen ninguna herramienta.

Límites de la sala (`LobbyHost`): 8 participantes, mensajes de hasta 1000 caracteres, 3 en cola por participante, 6 tiradas pendientes, 6 generaciones de personaje y 40 preguntas al asistente por participante, textos de hoja de hasta 8000 caracteres. Cada personaje que llega pasa por `CleanCharacter` (filtro en cada texto, patrón de nombre, nivel/PX/PV/velocidad puestos por el anfitrión).

---

## 10. Qué no ve nunca

- **Las notas** de la pestaña Notas (`NotesStore`): no llegan al DM ni al anfitrión, y no viajan en una campaña exportada.
- **Quién está conectado y quién escribe** («Ana está escribiendo…»): son marcas de la sala que la app no guarda ni le manda a Claude.
- **El historial de la hoja** (pestaña «Cambios»): la app lo arma repasando la partida con los bloques `sheet` y su `why`, el tablero y las subidas de nivel (en una mesa con DM humano, con las líneas de hoja y el «Motivo» de quien la cambió) y no se le manda al DM ni al asistente. El motivo de un jugador pasa por `PlayerInputGuard` como los otros textos de su pedido.
- **El mapa de la región**: Claude solo escribe el pedido de la imagen y dónde quedan los lugares del diario (`map`); no ve el dibujo, y la app no le manda el mapa ni sus marcas. En una mesa con DM humano, el mapa (`Campaign.Region`: imagen, título, lugares con nota, cuáles conoce el grupo, niebla, si se muestra) lo arma el DM a mano y el asistente no lo lee; los jugadores reciben solo los lugares que conocen y solo cuando el DM lo muestra.
- **El libro de la campaña** (`CampaignBook`, «Libro de la campaña…» del menú de cada campaña): la app lo arma sola en la PC con lo guardado (la conversación o la mesa, las imágenes, las subidas de nivel y el diario), sin ninguna llamada a Claude, y no se le manda a nadie. Saca los bloques cercados de la narración y deja afuera las notas de la app, el cuaderno, los canales privados, los susurros y las tiradas ocultas.
- **La configuración personal de Claude Code** del usuario: CLAUDE.md, MCP, hooks, comandos.
- **Archivos fuera** de la carpeta de reglas y de la carpeta de trabajo de la campaña.
- **Internet**.
- En una mesa con DM humano: el **resumen** no lee canales privados ni tiradas ocultas, y el asistente de un jugador lee **solo lo que ese jugador ve**.
- Los **manuales** en campañas 5e (2014): ahí solo lee el SRD 5.1.
- **Las imágenes que trae una persona** (📎 en el chat de una mesa con DM humano, «📷 Imagen propia» de un retrato): Claude no las mira. Un retrato propio cuenta como retrato (la nota de la hoja no dice «portrait: none», así que el DM no pide otro) y el motor de imágenes lo usa de referencia (`--ref-image`) en las escenas de ese personaje.
- **El cuaderno** lo ve y lo escribe solo quien dirige: el anfitrión o, si le dio el rol, el DM a distancia, que lo trae a una copia en su PC al tomar el rol (en `mesas-imagenes\cuaderno-dm`, se borra al dejar de dirigir) y manda cada página cambiada en partes de 4000 caracteres; si el anfitrión no la toma, la copia vuelve a la del anfitrión; la página entera pasa por `PlayerInputGuard`, línea por línea, antes de guardarse en la PC del anfitrión, porque el asistente la lee. Los jugadores nunca lo reciben.
- **Lo que escribe el DM a distancia** llega a la PC del anfitrión como líneas de la mesa (`post`): la app del anfitrión revisa quién habla (el DM, o el jugador que pidió un cambio de hoja ya aprobado), el canal, que las imágenes sean de la mesa, rehace las subidas de nivel desde la hoja y lo elegido, y pasa cada texto (la línea, los escritos que reparte, los textos de una hoja) por `PlayerInputGuard` línea por línea, porque el asistente lee la mesa después. Un mensaje que empieza con 🎲 se rechaza: las tiradas salen de los dados de la mesa. El mapa de la región que prepara (acción `region`) pasa por `RegionMap.Clean`: la imagen tiene que ser de la mesa, y el título y cada nombre y nota de lugar pasan por `PlayerInputGuard` (lo que no pasa se descarta).

---

## 11. Reglas para cambiar todo esto

- **Mantener este documento al día** con cada cambio de prompt, llamada, herramienta, permiso, fuente o bloque, en el mismo commit.
- El system prompt congelado no se reconstruye nunca. Para que algo llegue a campañas existentes, va en un prompt de envío (`DmGuardrails.Apply`) o en la nota de la app.
- Cada llamada nueva a `claude -p` lleva las mismas banderas de bloqueo; con `--json-schema`, `--max-turns` al menos 3.
- `DmTools.Specs` mantiene orden y texto; lo que devuelve una herramienta puede cambiar.
- Nunca se suben al repo ni se distribuyen textos de libros oficiales que no son SRD.
- Los tests nunca llaman a Claude ni a la API (`FakeModelClient`, `FakeCliRunner`).
