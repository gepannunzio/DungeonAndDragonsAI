# Manual de usuario

Cómo usar **D&D con Claude**, la app de Windows para jugar Dungeons & Dragons 5e con Claude como Dungeon Master, o para dirigir vos con Claude como asistente.

> Este manual se actualiza con cada cambio de una función de la app. Si algo de lo que ves en la app no está acá, o está distinto, avisá: es un error del manual.

## Contenido

1. [Antes de empezar](#1-antes-de-empezar)
2. [La pantalla principal](#2-la-pantalla-principal)
3. [Crear una campaña](#3-crear-una-campaña)
4. [Armar personajes](#4-armar-personajes)
5. [Jugar con Claude como DM](#5-jugar-con-claude-como-dm)
6. [La hoja de personaje](#6-la-hoja-de-personaje)
7. [Dados](#7-dados)
8. [Tablero de combate](#8-tablero-de-combate)
9. [Voz del DM](#9-voz-del-dm)
10. [Imágenes](#10-imágenes)
11. [Música de ambiente](#11-música-de-ambiente)
12. [Reglas 5e y 5.5e, y tus manuales](#12-reglas-5e-y-55e-y-tus-manuales)
13. [Jugar con otros](#13-jugar-con-otros)
14. [Dirigir vos (DM humano)](#14-dirigir-vos-dm-humano)
15. [Configuración](#15-configuración)
16. [Qué no hace el DM](#16-qué-no-hace-el-dm)
17. [Dónde guarda las cosas la app](#17-dónde-guarda-las-cosas-la-app)
18. [Problemas frecuentes](#18-problemas-frecuentes)

---

## 1. Antes de empezar

**Qué necesitás**

- Windows 10 u 11 de 64 bits. No hace falta instalar .NET: `DndAi.exe` trae todo.
- Para que Claude dirija o te asista, una de estas dos cosas:
  - **Claude Code** con tu cuenta de Claude (Pro o Max). Es la opción por defecto y no cuesta nada aparte de tu plan. Instalalo desde [claude.com/claude-code](https://claude.com/claude-code), abrí una terminal, ejecutá `claude` una vez e iniciá sesión. La app lo encuentra sola; si no, indicá la ruta de `claude.exe` en **Configuración → Dungeon Master**.
  - Una **API key de Anthropic** (se paga por uso). Se carga en **Configuración → Dungeon Master** y se guarda cifrada con tu usuario de Windows.
- Opcional: una placa de video con 6 GB o más para las imágenes.

Los que **se unen a tu mesa** no necesitan Claude, ni cuenta, ni configurar nada.

**Dónde conseguir la app**

En la pestaña **Actions** del repositorio, abrí la última corrida verde del workflow **CI** y bajá el artifact `DndAi-win-x64`. Adentro está `DndAi.exe`.

---

## 2. La pantalla principal

- **Barra lateral**: la lista de campañas, **+ Nueva campaña**, **Partida rápida**, **Unirse a una partida**, **Abrir sala online** y **Configuración**. El botón **‹** (o Ctrl+B) oculta la lista; en una partida, **F11** deja solo la historia en pantalla completa (ver [Pantalla completa](#5-jugar-con-claude-como-dm)). Cada campaña de la lista lleva una miniatura de su última escena (o su inicial) y cuándo se jugó («hace 2 días»; la fecha y hora exactas al pasar el mouse); **Abrir** y **⋯** aparecen al pasar el mouse o al elegirla.
- **Inicio** (sin ninguna campaña abierta): una tarjeta por campaña, la última jugada primero. La portada es la última escena que se dibujó (si no hay ninguna, la inicial del nombre en rojo y dorado); abajo van el nombre, quién dirige, las reglas y el nivel del grupo, los retratos del grupo (el que trajo cada uno, si no el del DM, si no su inicial), el título de la última sesión del cuaderno y cuándo se jugó. Un clic abre la campaña (**Continuar**, o **Empezar** si todavía no empezó); el clic derecho tiene el mismo menú que la lista. En una campaña que dirige una persona, la portada es la última imagen que se mostró a todos (nunca una del DM solo o de un canal privado). Sin campañas, el inicio te da la bienvenida con tres caminos: **Nueva campaña**, **Partida rápida** y **Unirse a una partida**.
- **Partida rápida**: un one-shot para jugar ya, con Claude de DM, reglas 2024 y nivel 3, sin armar personajes ni plan. Elegís uno de cuatro héroes armados por la app (Tavi Roca, guerrera humana; Ilo Brezal, pícaro mediano; Sereth Vaun, mago elfo; Dalla Piedrahonda, clériga enana: hojas completas con equipo, monedas y conjuros) y cómo empieza la historia (tres ganchos, o **Que lo decida el DM**). Con **Con compañeros** (tildado) los otros tres van con vos y los juega el DM; sin tildar vas solo, que a nivel 3 es más difícil. **¡A jugar!** crea la campaña («Partida rápida: …», heroica, de una sesión) y el DM arranca la primera escena. Queda en la lista como cualquier otra.
- **Menú de cada campaña**: clic derecho o el botón **⋯**.
  - **Abrir**.
  - **Renombrar** (también F2): cambia solo el nombre que ves en la lista. La partida y el DM siguen igual.
  - **Exportar para compartir…**: guarda la campaña en un archivo `.dndai` para pasársela a un amigo (ver abajo).
  - **Libro de la campaña…**: guarda la historia como un libro para leer, imprimir o pasar en PDF (ver abajo).
  - **Borrar** (también Supr).
- **Importar…** (arriba de la lista): suma una campaña que te pasaron.
- **Compartir una campaña con amigos**:
  - **Exportar** arma un archivo `.dndai` con la campaña (configuración, grupo, la conversación con el DM o la mesa, mapas y criaturas propias), sus imágenes y el cuaderno del DM. **Tus notas personales no van.** Ojo: el archivo trae la historia y el cuaderno, con los secretos del DM.
  - **Importar…** pregunta si la seguís **desde donde quedó** o la empezás **desde el principio** (el mismo mundo, los mismos personajes como se crearon y el mismo plan del cuaderno, sin lo que pasó; el mapa de la región de un DM humano vuelve con sus lugares ocultos y sin mostrar). La campaña entra como una nueva (si ya tenés una con ese nombre, se llama «… (importada)») y se abre.
  - Si la siguen desde donde quedó con Claude Code, el primer mensaje le pasa al DM lo que pasó hasta ahí, porque la sesión de Claude Code quedó en la otra PC. Una campaña creada con la API key necesita una API key en la PC que la importa (el motor de cada campaña no cambia).
- **Libro de la campaña**: la historia contada como un libro, en una sola página web que la app guarda donde le digas y abre en tu navegador. Lo arma la app en tu PC (no le pregunta nada a Claude, no gasta tu plan) y lleva adentro las imágenes y las letras, así que se ve igual en cualquier PC y se puede mandar como un solo archivo.
  - Trae una **portada** (el nombre, las fechas, la primera escena dibujada y el grupo), **Los protagonistas** (cada personaje con su retrato, raza, clase y nivel como quedó, y el comienzo de su historia; los compañeros que juega el DM dicen «compañero del grupo»), el **Índice**, un **capítulo por sesión** y, si el DM llevó el diario, **Lo que el grupo sabe** (misiones, personas y lugares).
  - Las sesiones se cuentan igual que en los **Cambios** de la hoja: una pausa de 3 horas o más, o **Terminar sesión**, empieza la siguiente. Cada capítulo lleva el número en romanos, el título de su primera escena y el día; adentro va lo que contó el DM (con la letra capital, los nombres de quien habla en rojo y los separadores de escena), lo que dijo y tiró cada jugador, las escenas dibujadas con su título y las cartas.
  - Solo entra **lo que vio toda la mesa**: en una campaña que dirige una persona quedan afuera los canales privados con el DM, los susurros y las tiradas ocultas; en una campaña con Claude donde se sumaron otros jugadores, una carta para un solo personaje queda en su hoja (si jugaste solo, entran todas). Las notas de la app, los movimientos del tablero, las áreas medidas y el cuaderno del DM nunca entran.
  - Para imprimirlo o guardarlo en PDF: **Ctrl+P** en el navegador. Cada capítulo empieza en una hoja nueva.
- **El aspecto**: la app es un manuscrito. El papel tiene fibras y manchas de pergamino (la app las dibuja sola, no descarga nada), los bordes de la ventana se oscurecen como a la luz de una vela, los botones principales son sellos de lacre que brillan en dorado al pasar el mouse, la pestaña elegida lleva una cinta de marcador, las barras de desplazamiento son finas y los botones llevan íconos dibujados (de game-icons.net) en lugar de emojis. La luz de vela y los demás efectos se apagan en **Configuración → Apariencia → Efectos visuales**.
- La primera vez que abrís la app sin servidor de salas, te ofrece **Jugar online con tus amigos** (ver [A distancia](#132-a-distancia-cada-uno-con-su-app)). Si tocás **Ahora no**, no te lo vuelve a preguntar.

---

## 3. Crear una campaña

Tocá **+ Nueva campaña**. El formulario tiene dos pasos: la campaña y el grupo.

**Paso 1: la campaña**

| Campo | Qué hace |
|---|---|
| Nombre | El nombre de la campaña. |
| Idea o premisa | Opcional. Si la dejás vacía, el DM inventa un gancho que vaya con el tono. |
| Duración | Una sesión (one-shot), corta (3 a 5 sesiones), media (6 a 12) o larga. El DM arma un arco a esa medida. |
| Tono | Oscuro, heroico o liviano. |
| Dificultad | Fácil, normal, difícil o mortal. |
| Personajes en el grupo | Cuántos personajes tiene el grupo (en la sala online, "Personajes de esta PC"; con DM humano, "Personajes de los jugadores", que puede ser 0). |
| Nivel inicial | Los personajes se arman con todo lo de ese nivel. |
| Reglas | **D&D 5.5e (2024)**, la opción por defecto, o **D&D 5e (2014)**. Queda fija. Ver [Reglas](#12-reglas-5e-y-55e-y-tus-manuales). |
| ¿Quién dirige? | **Claude** o **Yo soy el DM (Claude me asiste)**. Queda fijo. Ver [Dirigir vos](#14-dirigir-vos-dm-humano). |
| Dirige desde | Solo con DM humano y la sala online abierta: **Yo, desde esta PC** o un jugador de la sala (también con clic derecho en su nombre en la sala → **Darle el rol de DM**). Desde ese momento el cambio es completo: el DM no tiene personaje en el grupo (su lugar desaparece de las pestañas), **ese jugador completa los datos de la campaña en su app y la crea** con «Crear y empezar», y vos pasás a armar tu personaje (tus campos quedan bloqueados y ves lo que va escribiendo). Al empezar, tu app de jugador ya se sienta con ese personaje. En su app ve quién arma qué personaje; si falta alguno, la app se lo dice. **Que la arme el anfitrión** (en su app) o **Volver a armarla yo** (en la tuya) te devuelve el formulario, y también pasa si se va de la sala. Lo que escribe pasa por el mismo control que los mensajes de los jugadores, y el plan de Claude se arma en tu PC. Ver [Que dirija otro jugador](#148-que-dirija-otro-jugador). |

El motor del DM (Claude Code o API) y el modelo salen de **Configuración** y también quedan fijos en la campaña al crearla.

**Preferencias y plan** (opcional)

- **Ajustar preferencias**: ambientación, cuánto combate, exploración e interacción social, estructura, magia, muerte de personajes, largo de las respuestas, temas que sí, líneas y velos, inspiraciones y lo que el DM debe saber de los jugadores.
- **Que Claude arme el plan de la campaña** (tildado de entrada): al tocar **Crear**, Claude escribe el estado inicial, el arco con sus capítulos, el mundo con sus facciones y los PNJs, con ideas de tu biblioteca. Tarda uno o dos minutos. Si falla, el formulario queda abierto con el error; podés destildarlo y crear igual.

**Paso 2: el grupo**

- En cada personaje elegís quién lo maneja: vos, o el DM como **compañero** del grupo.
- Cada personaje lo armás a mano o se lo pedís a Claude (ver [Armar personajes](#4-armar-personajes)).
- **Crear y empezar** arranca la campaña. El DM conoce las hojas desde el primer mensaje.

---

## 4. Armar personajes

La hoja se arma en diez pasos, con la hoja de papel llenándose al costado.

1. **Idea**: nombre y la idea en una frase. Desde acá podés pedirle a Claude que arme todo con esa idea.
2. **Raza** (5e) o **Especie** (5.5e).
3. **Clase**. Si el nivel inicial ya llega a la subclase, la elegís acá: la del SRD (trae sus rasgos), otra del Manual del Jugador de la lista (solo el nombre y una línea; sus reglas las aplica el DM) o una que escribas.
4. **Atributos**: tirá los dados como en la mesa o usá el arreglo estándar. Las **mejoras de característica** de los niveles altos se muestran aparte; la app las reparte en lo que más usa la clase y las movés con «−» y «+».
5. **Trasfondo**. En 5.5e elegís uno de la lista o escribís el tuyo: la app marca sus dos habilidades, suma la dote de origen y te deja repartir **+2/+1** o **+1/+1/+1** en "Bonos del trasfondo". En 5e también hay una lista (Acólito, Soldado, Criminal, Sabio, Noble y más) con sus dos habilidades, herramientas e idiomas.
6. **Habilidades**: las que te dan la raza y el trasfondo ya vienen marcadas (por ejemplo Percepción del elfo o Intimidación del semiorco); vos elegís las de tu clase, más las que te toquen de la raza (semielfo, humano en 5.5e). Si cambiás de raza o de trasfondo, la app saca las que había marcado ella y pone las nuevas, sin tocar las que elegiste vos. Los pícaros (y los bardos y otras clases en el nivel en que les toca) marcan su **pericia** con la ★ al lado de cada habilidad: suma el doble del bonificador de competencia.
7. **Equipo**: el equipo inicial de tu clase, con el arma que quieras cuando dice «un arma marcial». La **CA** se calcula sola con la armadura, el escudo y tu Destreza (o la defensa sin armadura del bárbaro y el monje). Si escribís otro número, queda hasta que tocás **Recalcular**.
8. **Conjuros**: trucos y conjuros de la lista del SRD de tu clase, hasta el nivel que alcanzás y en la cantidad que te toca. Los nombres están en castellano y en inglés.
9. **Personalidad**: rasgos, ideales, vínculos y defectos.
10. **Revisar**: corregí lo que quieras antes de empezar. Acá también están las **Competencias e idiomas** (armaduras, armas, herramientas e idiomas de tu raza, clase y trasfondo), que la app arma sola; si las cambiás, **Recalcular** vuelve a las de la app.

**Raza en 5e**: la app usa la subraza del SRD de cada raza (enano de las colinas, alto elfo, mediano piesligeros, gnomo de las rocas), con sus dos aumentos de característica y sus rasgos (el enano de las colinas suma 1 PV por nivel).

**Retrato**: al costado, debajo de «Tu hoja hasta ahora», **Elegir retrato** pone una imagen de tu PC (PNG o JPG) como retrato del personaje desde la creación; **Quitar** la saca. Se ve entera en la hoja (sin recortes) y queda guardada con la campaña nueva. Un jugador unido lo elige en su app y le llega al anfitrión cuando su personaje entra al grupo.

**Sugerir equipo y conjuros con Claude** arma las dos cosas según tu idea, tu trasfondo y tu historia. En la sala online lo hace el Claude del anfitrión.

Si la campaña empieza en un nivel mayor que 1, cada personaje (a mano o hecho por Claude) arranca con los puntos de golpe, los rasgos de clase, los espacios de conjuro, la experiencia y las mejoras de ese nivel.

---

## 5. Jugar con Claude como DM

- Escribí lo que hace tu personaje y tocá **Enviar**. Enter envía, Shift+Enter agrega una línea.
- El DM narra, hace hablar a los PNJ, te pide tiradas y aplica las reglas. Habla en tu idioma; en castellano, rioplatense.
- Cada tirada que hacés se agrega al mensaje que estás escribiendo, para que la mandes junto con lo que hace tu personaje.
- Los compañeros del grupo los juega el DM: deciden, hablan y tiran solos.
- Si un turno falla (por ejemplo, llegaste al límite de tu plan), la conversación queda como estaba y podés **Reintentar**.
- Todo se guarda solo. Al volver a abrir la campaña está todo lo que pasó.

**La respuesta en vivo**: mientras el DM escribe, su respuesta va apareciendo en el chat, frase por frase, con «✒ El DM sigue escribiendo…» abajo, y la voz empieza a leer el primer párrafo sin esperar al resto. Cuando termina, queda como un mensaje más (sin los bloques del tablero, la hoja o la música, que se aplican al final). Si el DM consulta las reglas en el medio, el texto vuelve a empezar desde lo nuevo. Si el turno falla, el texto en vivo se borra y no queda nada guardado. Se apaga en **Configuración → Dungeon Master** («Mostrar la respuesta del DM mientras la escribe»): entonces la respuesta llega entera al final, como antes.

**El chat como un manuscrito**: cada respuesta del DM que empieza narrando abre con una **letra capital** roja con borde dorado (la letra sigue en el texto: si copiás el párrafo, la palabra sale entera), los nombres de los que hablan (**Mara:**) van en rojo, y un «---» o «* * *» del DM entre dos escenas se dibuja como un **florón**. Arriba, detrás del título de la campaña, se ve **la última escena que dibujó el DM**, esfumada en el papel; un clic la abre en grande. Los mensajes nuevos aparecen con un fundido suave (los que ya estaban y la respuesta que viste escribirse en vivo, no). El jugador que se unió ve lo mismo en su app.

**Buscar en el chat**: **Ctrl+F** (o la **lupa** de arriba) abre el buscador. Busca sin importar mayúsculas ni tildes («accion» encuentra «Acción»), marca cada aparición y te lleva a la más nueva; **▲** va a la anterior (más vieja) y **▼** a la siguiente. Enter = siguiente, Shift+Enter = anterior, Esc cierra. Funciona igual en la mesa con DM humano (en el canal abierto) y en la app del jugador que se unió.

**Campañas largas**: el chat abre en los últimos 60 mensajes. Arriba, **Ver N mensajes anteriores** trae los de antes de a 60, sin moverte de donde estabas leyendo. El buscador encuentra también los que todavía no se ven y los trae.

**Tamaño de la letra**: en **Configuración → Apariencia → El tamaño del chat** lo cambiás (de 14 a 28 puntos) y se ve al instante. Cambia la narración, los mensajes de los jugadores y los avisos del chat, en todas las pantallas de juego.

**Sonidos**: los dados suenan al rodar, un 20 natural tiene su fanfarria y un 1 natural su golpe sordo; el combate que empieza tiene tambores y una carta del DM su sonido de papel. En la mesa con DM humano suena también la subida de nivel que aprobás, y al jugador que se unió le suena la suya. Los sonidos los arma la app (no se baja nada) y se apagan o se bajan de volumen en **Configuración → Voz, música y sonidos**.

**Momentos dramáticos**: cuando el DM deja a tu personaje en 0 puntos de golpe, la pantalla pierde el color, se cierra en rojo y suena un latido («Bram cae»); mientras siga en 0, los bordes quedan rojos latiendo y arriba se lee «Bram está a 0 PV: salvaciones de muerte», hasta que alguien lo levante. Cuando subís de nivel, una luz dorada con «¡Nivel 4!», y cuando el DM pone la música de victoria, «¡Victoria!» con laureles. Duran unos segundos (un clic los saca) y solo pasan en el momento, nunca al reabrir la campaña. A un jugador que se unió le pasan con su propio personaje. El tablero, cuando empieza un combate, se despliega como un mapa sobre la mesa. Todo esto se apaga con **Configuración → Apariencia → Efectos visuales** (los sonidos tienen su propio interruptor).

**Avisos**: si la app está detrás de otras ventanas y el DM responde, te piden una tirada, es tu turno, alguien te escribe o (si dirigís) un jugador te manda algo para aprobar, la app **titila en la barra de tareas** hasta que la traés al frente y, con los sonidos prendidos, suena una campanita (una sola vez aunque lleguen varias cosas juntas). Mientras la mirás, no pasa nada. Se apaga en **Configuración → Voz, música y sonidos → Los avisos**.

**Pantalla completa (F11)**: **F11**, o el botón de las cuatro esquinas arriba a la derecha del chat, deja solo la historia: la ventana tapa toda la pantalla (también la barra de tareas), se van la lista de campañas, los botones de arriba y el panel del grupo, y el chat queda en una columna en el medio, como la página de un libro, con la última escena que dibujó el DM apenas marcada detrás. Siguen el tablero, el buscador, la voz, la música y el cuadro donde escribís. Arriba queda el nombre de la campaña y, a la derecha, **Hoja** (la hoja entera en su ventana), **Dados** (la bandeja, que también se abre sola cuando algo te prepara una tirada) y **✕ Salir (Esc)**. **Esc** o **F11** te devuelven la ventana como estaba; cambiar de pantalla también. En la app del jugador que se unió es igual (sin la escena de fondo), y las tiradas que te pide el DM aparecen arriba a la derecha, sobre los dados. La mesa con DM humano, del lado del DM, no tiene este modo: el DM necesita sus paneles.

**La portada del capítulo**: al abrir una campaña ya empezada, antes del chat aparece por unos segundos una portada, como la primera página de un capítulo: la última escena dibujada sobre cuero oscuro, el nombre de la campaña, la sesión que empieza («Sesión 4», contando las que anotó el DM en el cuaderno; «La historia continúa» si todavía no anotó ninguna) y la última («La última vez: Sesión 3: El faro»). Se va sola a los cinco segundos o con un clic, y entonces, si tenés la voz del DM leyendo sus respuestas, lee el «Previamente en…». No aparece con **Efectos visuales** apagado.

**Previamente en…**: al abrir una campaña ya empezada, arriba del chat aparece un recuadro con la última sesión que el DM anotó en el cuaderno (o, si todavía no anotó ninguna, dónde quedó la partida). **Escuchar** lo lee con la voz del DM y **✕** lo cierra; también se va solo cuando mandás tu primer mensaje.

**Terminar sesión**: **Terminar sesión** (arriba del cuadro donde escribís) manda lo que escribiste, o «Terminamos la sesión por hoy.» si no escribiste nada, y le pide al DM que cierre la escena en un buen lugar y anote la sesión en el cuaderno. La próxima vez que abras la campaña, esa anotación es el «Previamente en…».

**Descansos**: debajo del personaje elegido en el panel del grupo. **Descanso corto** escribe «Bram hace un descanso corto y gasta un dado de golpe.» en tu mensaje y prepara el dado de golpe con tu Constitución en la bandeja: tocá **Tirar** (una vez por cada dado que gastes) y mandalo; el DM te suma los PV y marca los dados gastados. **Descanso largo** escribe el descanso en tu mensaje; el DM decide si pueden descansar ahí y, si pueden, te devuelve los PV y los dados de golpe. Con la mesa abierta, cada uno descansa con su personaje; los compañeros que lleva el DM descansan con el grupo.

**Cartas y escritos del DM**: cuando tu personaje recibe o encuentra algo escrito (una carta, una inscripción, un acertijo), el DM te lo entrega y queda guardado en la pestaña **Historia** de tu hoja para releerlo, como una carta: papel gastado y doblado en tres, letra de imprenta antigua en tinta marrón y un sello de lacre al pie. Cuando llega mientras jugás, aparece **sellada al pie del chat** («Para Bram», el título): **Romper el sello** la despliega sobre el chat (con sonido de papel) y **Guardar** la cierra; **Después** la guarda sin leer. Si llegan varias juntas, esperan su turno. Las del grupo llegan a todos; las de un compañero que juega el DM solo van a su hoja. Si se la da a otro jugador, solo la lee él, y le llega sellada a su app. Al reabrir la campaña no vuelven a aparecer selladas: están en la Historia. En el navegador también se ven como cartas.

**Diario del grupo**: el botón **Diario** de arriba abre lo que el grupo sabe hasta ahora, en tres columnas: **Misiones** (las abiertas primero, con su estado: Abierta, Cumplida o Fallida), **Personas** y **Lugares**, cada una con una nota corta. Lo escribe el DM a medida que juegan (solo lo que los personajes vieron o saben, nunca sus secretos), y cuando anota algo nuevo el botón dice **Diario •** hasta que lo abrís. Se arma de nuevo al abrir la campaña. Lo ven también los jugadores que se unen: en la app con el mismo botón, en el navegador al final del dorso de la hoja. En una mesa con DM humano no hay diario (podés usar el cuaderno).

**Mapa de la región**: cuando el viaje lo pide (salen de la ciudad, llegan a una comarca nueva), el DM dibuja la región vista desde arriba, como un mapa de viaje, y aparece el botón **Mapa** (con una brújula) arriba del chat; dice **Mapa •** cuando hay algo nuevo hasta que lo abrís. Los lugares del diario que el DM ubica quedan marcados con un sello de lacre y su nombre (pasá el mouse para leer su nota; la lista de la derecha los tiene todos), y la tierra lejos de los lugares que conocen se ve borrosa, como sin explorar. Los lugares del diario que todavía no tienen sitio en el mapa aparecen abajo de la lista. Un mapa nuevo (otra región) empieza sin marcas. Necesita las imágenes activadas para dibujarse; mientras tanto dice que se está dibujando. **Esc** o **← Volver a la partida** lo cierran. Lo ven también los jugadores que se unen con la app (no en el navegador).

**Sugerencias de acciones**: si tildás **Sugerencias** (arriba del cuadro donde escribís), el DM termina cada respuesta con dos a cuatro ideas cortas de qué podría hacer tu personaje. Tocás una y queda escrita en el cuadro (delante de lo que ya tenías, por ejemplo una tirada) para que la cambies o la mandes; nada se envía solo, y podés hacer cualquier otra cosa. Vienen apagadas; el tilde queda guardado para todas las campañas. Son para jugar solo: con la mesa abierta a otros jugadores el DM no las escribe y la casilla no aparece.

---

## 6. La hoja de personaje

En el chat, **Hoja completa** abre la hoja de papel **en una ventana aparte**, con los dados al costado: la podés llevar a un segundo monitor y seguir jugando en la ventana principal. Se cierra con la ✕ de la ventana, y la próxima vez se abre donde la dejaste (mientras la app esté abierta). Si ya está abierta, **Hoja completa** la trae al frente. Tiene tres pestañas, y una cuarta cuando la hoja ya cambió:

- **Hoja**: atributos, salvaciones, habilidades (★ marca la pericia), ataques con sus tiradas, CA, velocidad, puntos de vida, dados de golpe, salvaciones de muerte, inspiración, monedas, equipo, conjuros (con tu CD y tu bonificador de ataque), rasgos, competencias e idiomas, y retrato.
- **Historia**: la historia y la personalidad del personaje, y las notas que te dio el DM.
- **Notas**: tus notas de la campaña, todas las que quieras, con la letra del chat. **+ Nueva nota** suma una arriba de la lista; cada una tiene su título y la buscás con el buscador (busca en los títulos y en el texto). **Borrar nota** la saca, y la podés recuperar hasta que borres otra. Se guardan solas un segundo después de que dejás de escribir. Quedan en tu PC y **el DM no las lee**. (Si tenías notas de antes, quedan como una nota llamada «Notas».)
- **Cambios** (aparece con el primer cambio): todo lo que le pasó a la hoja, lo más nuevo arriba y agrupado por sesión («Sesión 3 · 12 de diciembre»). Cada línea dice qué cambió («PV 12 → 7 (−5)», «po 0 → 25 (+25)», «+ Cuerda de cáñamo») y por qué, en cursiva («Mordida del lobo»). Con Claude de DM, el porqué lo escribe él; el daño o la curación que llega por el tablero dice «En combate» y una subida de nivel, «Subida de nivel». Una sesión nueva empieza después de **Terminar sesión** o cuando pasan tres horas sin jugar. La lista se arma de nuevo al abrir la campaña (guarda los últimos 300 cambios por personaje), y los jugadores que se unen ven la de su personaje (los últimos 60).

**Tocá cualquier número para preparar su tirada** en la bandeja de dados; se tira con **Tirar**.

**Tocá un conjuro para leer qué hace.** Se abre su tarjeta arriba de la hoja: el nombre en castellano y en inglés, la escuela y el nivel, el tiempo de lanzamiento, el alcance, los componentes y la duración, y el texto del SRD de la edición de la campaña (los conjuros de invocación traen la ficha de la criatura). La primera vez que abrís un conjuro, Claude lo traduce al castellano en tu PC (dice «Traduciendo con Claude…» unos segundos; mientras tanto ves el texto en inglés) y la traducción queda guardada: las próximas veces, y en cualquier campaña o mesa, se abre ya traducida. Si Claude no está disponible en tu PC, la tarjeta queda en inglés con **Traducir con Claude** para probar de nuevo. Un conjuro que no está en el SRD (uno inventado, o de un manual) lo dice: preguntale a tu DM. Se cierra con **Cerrar**, Esc o un clic afuera. Funciona igual en la hoja del DM humano y en la del jugador que se une desde su app (cada uno con su Claude); la página del navegador no tiene tarjetas.

**De un vistazo**: la barra de los puntos de vida es verde, se pone ocre a la mitad o menos y roja a un cuarto o menos (el número también pasa a tinta roja). Las salvaciones de muerte son tres corazones para los éxitos y tres calaveras para los fallos, que se pintan al marcarse. La inspiración es un sello de lacre rojo cuando el DM te la da, y un contorno punteado cuando no tenés. Los **espacios de conjuro** están arriba de los conjuros: un circulito azul por cada espacio que te queda y uno vacío por cada uno gastado (pasá el mouse para ver «te quedan 3 de 4»); los del brujo dicen «Pacto». Cuando el DM cambia un número (PV, PV temporales, CA, velocidad, dados de golpe, experiencia o monedas), se reescribe con un brillo dorado que dura unos segundos, para que veas qué cambió. El brillo se apaga con los efectos visuales.

**La hoja la lleva el DM.** Cuando pasa algo en el juego (daño, curación, descansos, conjuros lanzados, oro, objetos, experiencia) la actualiza él, y solo si las reglas lo permiten: marca los espacios de conjuro que gastás y te los devuelve con un descanso largo (al brujo, también con uno corto). Vos no podés editarla, y pedirle "dame 100 de oro" no sirve: tiene que pasar en la partida. (En una mesa con DM humano es distinto: ver [Hojas](#143-hojas).)

**Objetos mágicos**: cuando el DM te da un objeto mágico, aparece en **Objetos mágicos** con su tipo, su rareza, si requiere sintonización y su texto (los del SRD llegan con su nombre en castellano). El DM también te sintoniza con ellos (tres como máximo, y solo los que lo requieren) y te los saca si los perdés o los gastás. Un arma mágica suma su bonificador al ataque y al daño en la tabla de ataques: una «Espada larga +1» reemplaza a la espada larga común.

**Subir de nivel**: cuando a tu personaje le alcanza la experiencia, o el DM te da un nivel por un hito de la historia, aparece «**Bram puede subir de nivel.**» arriba del cuadro de texto (y **Subir de nivel** debajo de su hoja).

1. **Subir de nivel** abre el mismo asistente paso a paso de la mesa con DM humano: los **PV** (promedio, o tirar el dado de golpe), la **mejora de característica** (+2 a una, +1 a dos, o una dote) cuando el nivel la da, la **subclase** cuando llega su nivel, la **pericia** si su clase la gana, los **trucos y conjuros nuevos** y, si su clase puede, **cambiar un conjuro**. A la derecha ves cómo queda la hoja.
2. **Subir de nivel** lo aplica: si elegiste tirar, la app tira el dado en ese momento. La hoja cambia, queda guardada (la ves al volver a abrir la campaña) y en el chat queda «⬆ Bram sube a nivel 6» con lo que cambió.
3. El DM se entera con tu próximo mensaje: la app le pasa la hoja nueva. Lo que la app no aplica sola (una dote, los rasgos de una subclase que no está en el SRD) lo aplica él.

El DM nunca te cambia el nivel por su cuenta: lo da con la experiencia o con un hito, y el resto lo elegís vos. Los compañeros que juega el DM los subís vos también, desde su hoja. Con la mesa abierta, cada jugador sube el suyo (ver [Cómo se juega en la mesa](#134-cómo-se-juega-en-la-mesa)).

**Zoom**: arriba a la derecha (**−**, **100%**, **+**), o con Ctrl + ruedita, o Ctrl + «+», «−» y «0». En 100% la hoja ocupa el ancho de la ventana, y la app recuerda el zoom.

---

## 7. Dados

- **Desde la hoja**: tocás un número (una habilidad, una salvación, un ataque) y la bandeja queda lista con esos dados y su bonificador («Lista: Bram, Sigilo»). Podés cambiar la ventaja o el modificador, y la tirada se hace solo con **Tirar**. Lo mismo pasa con las tiradas que pide el DM, las fichas de criaturas y, en el navegador, la hoja y los botones de dados (llenan la caja y se tira con **Tirar**). Si elegís otro dado a mano, la tirada preparada se descarta.
- **Bandeja de dados**: elegís dados y modificador, y los ves rodar. **Cada dado tiene su forma** (d4 triángulo, d6 cuadrado, d8 rombo, d10 cometa, d12 pentágono, d20 hexágono) y van todos juntos en la bandeja (hasta 10). Con ventaja o desventaja ruedan dos d20 y el que no cuenta queda tenue. **Un 20 natural** en un d20 brilla dorado y late; **un 1 natural** se raja y tiembla.
- **Dados en 3D**: con los efectos visuales prendidos, los dados de la bandeja son sólidos de verdad (tetraedro, cubo, octaedro, el d10 de diez caras, dodecaedro e icosaedro), de hueso con los números en tinta roja: giran y saltan mientras ruedan y caen mostrándote su número, derecho. El 20 natural se vuelve dorado, el 1 natural se oscurece y el dado que no cuenta queda transparente. El d100 y un total que escribiste para varios dados se ven planos. Se apagan en **Configuración → Apariencia → Dados en 3D** (y con **Efectos visuales**); las tiradas de los demás, arriba del chat, son siempre planas.
- **Historial de tiradas**: debajo de la bandeja, **Historial de tiradas** despliega las de esta sesión, la más nueva arriba, con la hora, quién tiró y el total. Filtrás **Todas**, **Mías** o **20 y 1 naturales**, y **Limpiar** lo vacía (las tiradas siguen en el chat). En una mesa con otros junta las tuyas y las que podés ver de los demás; tus tiradas van en otro color.
- **Dados reales**: podés cargar el resultado de tus propios dados.

La tirada aparece en tu mensaje como `🎲 Sigilo: d20+3 = 15 (12+3)` y el DM la acepta tal cual. En una mesa con otros, las tiradas las hace la PC del anfitrión y no se pueden escribir a mano.

En una mesa con otros, **cada tirada que podés ver rueda en tu pantalla** con el resultado, también con el tablero abierto: las de los otros jugadores y las del DM. Las de un jugador muestran sus bonificadores a todos; las de una criatura que el DM muestra, solo el dado y el total («🎲 Garra: 17»): los bonificadores los ve el DM.

---

## 8. Tablero de combate

Cuando empieza un combate, el DM arma un mapa arriba del chat: terreno (paredes, terreno difícil, agua, puertas, peligros), fichas, puntos de vida, condiciones, ronda y orden de iniciativa.

- **El terreno se ve dibujado**: piso de lajas, muros de bloques de piedra, piedras sueltas en el terreno difícil, agua con ondas, puertas de tablones con su herraje y grietas con brasas en los peligros. Las casillas del mismo terreno se unen en una sola superficie (un muro largo es un solo muro). Lo dibuja la app, sin archivos de imagen; la página del navegador tiene una versión más simple.
- **El lugar visto desde arriba**: cuando una pelea empieza en un lugar que vale la pena ver, el DM puede pedir un **mapa** (una imagen del lugar desde arriba, sin nadie). Con las imágenes activadas se dibuja y queda **debajo de la grilla** hasta que termina el combate: el piso abierto se ve limpio y las paredes, el agua y los peligros se marcan apenas encima, porque siguen siendo los que cuentan para moverse. El mapa también queda en el chat y en la galería. Si se dibuja antes de que empiece la pelea, espera al tablero. Los jugadores que se unieron con la app lo ven igual (la página del navegador, no).
- **Niebla de guerra**: ves solo lo que ve el grupo. Desde cada personaje en pie se traza una línea recta hasta cada casilla: si una pared la corta, esa casilla queda **en la niebla** (humo oscuro, sin terreno ni nadie). Las puertas y las criaturas no tapan, y se ve la cara de las paredes. Lo que ya viste en esta pelea queda **más oscuro**: ves el terreno pero no a quien esté parado ahí ahora. Tus fichas se ven siempre; si le toca a alguien que no ves, el tablero dice solo la ronda. No podés arrastrar tu ficha a una casilla en la niebla (acercate por donde ves). Si caen todos, ven lo que veían desde donde están. La niebla la calcula la app: el DM (Claude) sigue viendo el tablero entero. Los que se unen a tu mesa ven la misma niebla (también en la página del navegador), y lo que está en la niebla ni siquiera sale de tu PC. Se apaga en Configuración → Dungeon Master → **Niebla de guerra en el tablero**.
- **Fichas con cara**: cada ficha lleva el retrato de su personaje dentro de un aro del color de su bando (el que trajo el jugador, si no el que dibujó el DM). Una criatura con retrato también lo lleva, y las que se llaman igual lo comparten: «Goblin 2» usa el del goblin. Sin retrato, la ficha muestra sus iniciales. Cuando un retrato se termina de dibujar o alguien trae uno nuevo, la ficha cambia sola. Arriba del mapa, el **orden de iniciativa** muestra la cara de cada uno, su nombre y sus PV; al que le toca lo marca un borde dorado. Los que se unen con la app ven las mismas caras (la página del navegador, las iniciales).
- **Movimiento y golpes**: cuando el DM cambia el tablero, cada ficha se desliza de su casilla vieja a la nueva y las que entran (o salen de la niebla) aparecen de a poco. Una ficha que recibe un golpe tiembla con un destello rojo y le sube el número de PV que perdió («−7»); una curación brilla en verde con «+5»; la que cae a 0 se apaga despacio. Suena un golpe o una curación. Solo pasa en el momento: al abrir la campaña el tablero aparece quieto, y tu ficha, que ya arrastraste, no vuelve a deslizarse. Las criaturas cuyos PV no conocés no muestran número (sí tiemblan si caen). Las animaciones se apagan con **Efectos visuales** y el sonido con los efectos de sonido. Los que se unen ven lo mismo, también en la página del navegador.
- **Luz y clima**: el DM marca cómo está iluminado el lugar y qué cae del cielo, y el tablero lo muestra (arriba, al lado de la ronda, dice por ejemplo «Noche · Lluvia»). Al **atardecer** todo toma un tono cálido; de **noche** y en la **oscuridad** el tablero queda a oscuras (azulado bajo la luna, negro bajo tierra) salvo alrededor de los personajes en pie: cada uno lleva la luz de una antorcha (20 pies de luz brillante y 20 más de penumbra) y las paredes hacen sombra. Encima de todo puede caer **lluvia**, una **tormenta** con relámpagos, **nieve**, **neblina**, **viento con arena** o **brasas y ceniza**. Es solo cómo se ve: lo que la oscuridad o la tormenta cambian en las reglas lo aplica el DM. Con **Efectos visuales** apagado el clima se ve quieto y sin relámpagos. Los que se unen lo ven igual; en la página del navegador la luz es más simple (sin sombras de las paredes) y el clima no se mueve si el teléfono o la PC piden menos movimiento.
- Las criaturas **Grandes** ocupan 2×2 casillas, las **Enormes** 3×3 y las **Gargantuescas** 4×4 (la tabla de tamaños del SRD). Nadie puede terminar en ninguna de sus casillas, y la distancia se cuenta desde su borde.
- **Arrastrá tu ficha** para moverte. El movimiento se agrega a tu mensaje (`🗺 Bram: B3 → E5 (15 pies)`) y el DM lo aplica con las reglas (velocidad, terreno difícil, ataques de oportunidad).
- Mientras el DM espera una tirada tuya, no podés mover.
- **📏 Medir** (arriba del tablero): apretá en una casilla y arrastrá hasta otra; una línea azul marca el camino y al final dice cuántos pies son. Cuenta como los movimientos: cada casilla son 5 pies, también en diagonal.
- **📐 Área**: elegí la forma (**esfera / círculo**, **cono**, **línea** o **cubo**) y el tamaño (el radio de la esfera, el largo del cono o de la línea, el lado del cubo), apretá en el tablero y arrastrá para apuntarla. La esfera y el cubo se apoyan en la esquina entre casillas más cercana; el cono sale del borde o de la esquina de la casilla de quien lo lanza (la casilla de partida no entra); la línea, del centro o del borde de una casilla, con 5 pies de ancho. Se sombrean las casillas que el área cubre al menos hasta la mitad, y abajo dice a quién alcanza (también a los tuyos) contando las criaturas grandes por cualquiera de sus casillas. **Escribir en mi mensaje** agrega una línea como `📐 Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1.` para que el DM sepa dónde la apuntaste (decidirá con las reglas del conjuro; escribirla de nuevo reemplaza la anterior). **Borrar** la saca. Lo que está en la niebla no se nombra. La regla y el área se dibujan solo en tu tablero; mientras una está prendida, las fichas no se arrastran (tocá el botón otra vez para apagarla). La página del navegador no las tiene.
- **▾ Minimizar** (arriba a la derecha del tablero) lo achica a una línea con la ronda y el turno; **Abrir tablero** lo vuelve a abrir. Un combate nuevo lo abre grande otra vez.
- Cuando termina el combate, el tablero desaparece.

Solo las campañas creadas desde que existe el tablero lo usan.

---

## 9. Voz del DM

El DM lee cada respuesta en voz alta, en tu PC, gratis y sin internet.

- **Voces «natural»** (Supertonic 3): suenan mucho más humanas. La primera vez baja el modelo (unos 130 MB, una sola vez).
- **Voces «básica»** (Piper): más livianas y robóticas. La primera vez baja el motor y la voz (entre 80 y 130 MB).
- Los dados, números y siglas se leen en palabras ("1d20+5" es "un dado de veinte más cinco", "CA" es "clase de armadura").
- En el chat: **■ Callar** corta la voz, **Escuchar** relee una respuesta.
- **El párrafo que se está leyendo se marca** con un fondo dorado suave, también mientras el DM sigue escribiendo.
- Con la respuesta en vivo, la voz arranca con el primer párrafo terminado y sigue con los demás a medida que llegan.
- **Una voz para cada personaje**: cuando un PNJ habla, el DM empieza ese párrafo con su nombre en negrita (**Mara:** —¿Otra vez vos?) y la app lo lee con una voz natural propia, de mujer o de hombre según le dijo el DM (o, si no lo dijo, según el nombre: los que terminan en «a» suenan como de mujer). Cada personaje conserva su voz toda la campaña y nunca usa la del narrador; el nombre no se lee. Funciona solo con una voz «natural» elegida para el narrador (hay cinco de mujer y cinco de hombre; con más personajes se repiten). Con una voz «básica», o con la casilla **Una voz distinta para cada personaje que habla** apagada (en **Configuración → Voz, música y sonidos**), el narrador lee todo, nombres incluidos. La primera vez que habla un personaje la app todavía puede adivinar su voz; desde la respuesta siguiente usa la que dijo el DM.
- En **Configuración → Voz, música y sonidos** elegís la voz y la velocidad, la probás o la apagás.

Solo se leen las respuestas nuevas, nunca las de antes al abrir la campaña.

---

## 10. Imágenes

El DM pone una imagen debajo de su respuesta cuando llegan a un lugar importante, presenta a alguien o pasa algo dramático. También podés pedirle que te muestre un lugar o un personaje.

- Al principio cada imagen tiene un botón **Dibujar**. La primera vez baja el motor y el modelo (unos 8 GB, una sola vez).
- En **Configuración → Imágenes** elegís tu placa (NVIDIA u otra), probás una imagen y podés hacer que se dibujen solas.
- Con una placa de 6 GB o más, cada imagen tarda entre 10 y 40 segundos.
- **Mapas**: al empezar una pelea, el DM puede pedir el lugar visto desde arriba; se dibuja en formato apaisado y va debajo del tablero (ver [Tablero de combate](#8-tablero-de-combate)). No es una escena: no cambia la imagen de arriba del chat ni la tapa de la campaña.
- **Mapa de la región**: cuando el grupo sale de viaje, el DM puede dibujar la comarca vista desde arriba (costas, ríos, bosques, caminos y pueblos, sin letras). Tampoco es una escena: va al botón **Mapa** (ver [Jugar con Claude como DM](#5-jugar-con-claude-como-dm)).
- **Retratos**: al empezar, el DM le da un retrato a cada personaje del grupo. Aparece en la hoja (con el botón del **retrato** para dibujarlo), y las escenas donde está ese personaje lo usan de referencia para que salga igual.
- **Retrato propio**: en la hoja, **Imagen propia** pone una imagen de tu PC (PNG o JPG, hasta 3 MB) como retrato de ese personaje. Gana sobre el de Claude y las escenas la usan de referencia. **✕ Sacar la imagen** vuelve al anterior. Un jugador unido lo hace solo con su propio personaje, desde su app; al anfitrión le llega y la mesa ve la nota.
- Tocá una imagen para abrirla en grande.
- **Galería**: el botón con el marco de cuadro, arriba del chat, junta todas las imágenes de la campaña en una grilla, en el orden en que aparecieron (escenas, retratos y las que mostró el DM), con filtros **Todas**, **Escenas** y **Retratos**. Tocá una para verla grande: **‹ Anterior** y **Siguiente ›** (o las flechas del teclado) pasan a las otras, **Copiar** la deja lista para pegar en otro programa, **Guardar como…** guarda una copia donde elijas y **Abrir afuera** la abre con el visor de Windows. **Esc** vuelve a la grilla y otra vez a la partida. Solo aparecen las que ya están dibujadas. En una mesa con DM humano, el DM ve todas las de la mesa (también las ocultas y las de los canales privados) y los retratos; un jugador que se unió ve las que le mostraron.

Las imágenes se dibujan en tu PC (stable-diffusion.cpp con FLUX.2 klein); Claude solo escribe la descripción.

---

## 11. Música de ambiente

El DM marca el clima de cada escena (taberna, ciudad, viaje, mazmorra, misterio, combate, jefe final, tristeza, calma, victoria o silencio) y la app pone música libre que va con eso, en loop.

Arriba de la caja de texto está la barra de música: el clima (**🎵 Taberna**), el tema y su autor, **⏭** para otro tema del mismo clima, **Silenciar música**, el volumen y **Buscar en YouTube**, que abre una búsqueda para ese clima si preferís poner la tuya.

Al cambiar de clima, **un tema se funde en el otro** (unos 2 segundos y medio) y al silenciarla se apaga de a poco. **Mientras habla el DM, la música baja** y vuelve a subir cuando termina; eso se apaga con «Bajar la música mientras habla el DM».

Cada tema se baja la primera vez que suena (entre 1 y 10 MB). En **Configuración → Voz, música y sonidos** la apagás o cambiás el volumen. Los que se unen a tu mesa escuchan la misma música en su app; en el navegador ven el clima y el link de YouTube.

---

## Cuaderno de campaña

Cada campaña tiene su cuaderno: **Estado**, **Arco y plan**, **Mundo y facciones**, **PNJs**, **Sesiones** y **Preferencias**. El botón **Cuaderno** (en el chat o en tu mesa de DM) lo abre.

- En una campaña con Claude, el plan, el mundo y los PNJs están tapados para no spoilearte (**Leer igual** los muestra). El DM los escribe y actualiza solo, y suma una entrada a **Sesiones** cuando cierra una escena importante o cuando tocás **Terminar sesión**; la última entrada es el «Previamente en…» que ves al volver a abrir la campaña. Las campañas viejas empiezan con el cuaderno vacío y el DM lo completa en su próxima respuesta.
- Si dirigís vos, escribís cada página (se guarda al cambiar de página o con **Guardar**) y el asistente la lee cuando le preguntás.
- **Solo lo ve quien dirige**: el anfitrión, o el jugador al que le diste el rol de DM ([14.8](#148-que-dirija-otro-jugador)). Mientras dirige otro, el anfitrión juega como uno más y no lo abre; los jugadores nunca lo ven.
- Debajo están las **skills del DM**: la persona, las guías y la configuración fijas de la campaña, y las reglas que se le mandan en cada turno. **Abrir la carpeta** muestra los archivos en `%AppData%\DndAi\cuadernos`.

---

## 12. Reglas 5e y 5.5e, y tus manuales

Cada campaña juega con unas reglas, que elegís al crearla y quedan fijas:

- **D&D 5.5e (2024)**, por defecto. La app trae el SRD 5.2, que Wizards publicó con licencia abierta.
- **D&D 5e (2014)**. La app trae el SRD 5.1. Las campañas viejas siguen con estas.

El armado de personaje sigue las reglas de la campaña: en 5.5e elegís especie (sin bonos de atributo), el trasfondo da los bonos, una dote de origen y dos habilidades, y los rasgos, conjuros preparados y equipo inicial (con su oro) son los de 2024.

**Tu biblioteca**

El SRD no trae todo (por ejemplo, la mayoría de las subclases). Si tenés los libros:

1. Si junto a `DndAi.exe` hay una carpeta `biblioteca`, la app instala sola sus libros al abrirse (PDF, .md o .txt, también en subcarpetas), una sola vez: si después sacás uno, no vuelve.
2. **Configuración → Biblioteca → Importar libros…** (PDF, .md o .txt) o **Importar carpeta…** (con sus subcarpetas; los que ya estaban se saltean). La app los convierte a texto en tu PC, en `%AppData%\DndAi\reglas-2024\manuales`. Un PDF escaneado se lee con el reconocimiento de texto de Windows; tarda un rato por libro y **Parar** corta la importación.
3. Cada libro tiene un **tipo** (reglas, guía del DM, monstruos, objetos, aventura, ambientación, otro) y una **edición** (2024, 2014 o cualquiera), que la app adivina por el nombre y podés cambiar. Los de reglas valen solo para las campañas de su edición; los demás dan ideas a todas. Los consultan el DM, el asistente de la mesa y el plan de las campañas nuevas, también en las campañas que ya empezaste.
4. **Quitar** saca un libro.

Los libros no salen de tu PC, salvo los fragmentos que Claude lee.

**Referencias de reglas**: cuando el DM (o el asistente, al preguntarle reglas) decide algo con una regla del SRD o de tu biblioteca, debajo de la respuesta queda un **libro** tenue. Al tocarlo ves cada regla que aplicó, por qué y de qué libro y página. También lo ven los jugadores que se unieron.

Las especies, trasfondos, dotes y subclases que solo están en el Manual del Jugador aparecen por nombre en la creación: sus reglas las aplica el DM con tus manuales.

---

## 13. Jugar con otros

Hay tres formas, y en todas vos sos el **anfitrión**: Claude corre en tu PC y los demás no necesitan nada más que la app (o un navegador en tu red).

Con la mesa abierta **sos un jugador más**: hablás, tirás, movés y ves la hoja solo de tu personaje. Los personajes que nadie tomó los lleva el DM como compañeros hasta que alguien los elija. Al cerrar la mesa volvés a manejar a todos los tuyos.

### 13.1 En la misma red (navegador)

1. En el chat de una campaña tocá **Abrir lobby**, elegí **En la misma red (LAN)** y con qué personaje jugás vos, y tocá **Abrir lobby** de nuevo.
2. La app muestra una dirección (por ejemplo `http://192.168.0.12:5180/?c=K7QM2X`) y un código de seis letras. La primera vez, Windows puede preguntar si la app usa la red: aceptá para **redes privadas**.
3. Los demás, en el mismo Wi-Fi, abren esa dirección en el navegador del celular o la PC, ponen su nombre y eligen personaje.
4. Cada uno ve el chat, su hoja (con tiradas en un clic; al dorso, sus cartas, el diario y **Cambios en la hoja**, los últimos cambios con su sesión y su motivo), una fila de dados, el tablero en vivo (con **Minimizar** / **Abrir tablero**) y sus propias notas, varias con título (**+ Nueva**, **Borrar** y la lista para elegir), guardadas en su navegador.
5. En el panel del lobby ves quién está y podés **Sacar** a alguien. **Cerrar lobby**, salir de la campaña o cerrar la app lo terminan. Si alguien cierra la página, vuelve a entrar con el mismo nombre y recupera su personaje.

### 13.2 A distancia (cada uno con su app)

La mesa pasa por un **servidor de salas** chico y gratis en tu cuenta de Cloudflare. Se arma una sola vez y solo lo necesita el que hostea:

1. Creá una cuenta gratis en Cloudflare. En la [página de tokens](https://dash.cloudflare.com/profile/api-tokens) tocá «Create Token» con la plantilla «Edit Cloudflare Workers». En «Account Resources» elegí tu cuenta y en «Zone Resources» «All zones» (aunque no tengas ninguna).
2. En la app (al primer inicio o en **Configuración → Jugar online → Publicar el servidor desde la app**) pegá el token y tocá **Publicar el servidor**. La app lo sube y guarda su dirección. El token no se guarda. Si Cloudflare lo rechaza, la app dice en qué paso falló, qué permiso le falta y lo que contestó Cloudflare.
3. En el chat de la campaña tocá **Abrir lobby**, elegí **A distancia (Online)** y tu personaje. Te da un link como `https://dndai-relay.tu-usuario.workers.dev/r/K7QM2X`: pasáselo a tus amigos.
4. Cada amigo baja el mismo `DndAi.exe`, toca **Unirse a una partida**, pega el link, elige personaje y pone su nombre.

Si a alguien se le corta, la app reconecta sola; si cierra la app, vuelve con la misma invitación y el mismo nombre. Si se corta tu conexión, **Reconectar** te da una invitación nueva. Cada vez que abrís el lobby el código cambia. El servidor solo pasa mensajes: no guarda la partida ni ve tu Claude.

### 13.3 Sala online antes de la campaña

Para que cada uno arme su propio personaje:

1. En la barra lateral tocá **Abrir sala online** y pasá la invitación con **Copiar**. Tus amigos se unen y esperan en la sala.
2. **Campaña nueva**: mientras completás el formulario, cada jugador arma su hoja paso a paso en su app (a mano o con el Claude de tu PC). Cuando la manda, aparece en "Tu grupo". **Crear y empezar** espera a que todos la hayan mandado. Si cambiás el nivel inicial o las reglas, las hojas vuelven a sus jugadores para ajustarlas.
3. **Campaña guardada**: cada jugador elige uno de los personajes libres. Si no queda ninguno, arma uno nuevo al nivel del grupo; entra al grupo y el DM lo conoce con el próximo mensaje.
4. Si hay más de un personaje que podrías jugar vos, la app te pide que elijas el tuyo entre los que nadie tomó.
5. Al salir de una campaña la sala sigue abierta. **Cerrar sala** la termina para todos.

### 13.4 Cómo se juega en la mesa

- **Quién está y quién escribe**: arriba de la mesa ves a todos con un punto verde si su app (o su página) está conectada ahora, y un punto vacío si se fue o se le cortó (pasa a los 45 segundos sin noticias). En tu panel de la mesa ves lo mismo. Mientras alguien escribe, abajo del chat dice «Lira (Ana) está escribiendo…» (o «Lira (Ana) y Bram están escribiendo…»); se borra cuando manda el mensaje, cuando vacía el cuadro o cuando deja de escribir unos segundos.
- Las tiradas las hace tu PC y todos ven el dado rodar, con el nombre de quien tira. Viajan solas al DM con el próximo mensaje de quien tiró (si no tiene nada que agregar, toca Enviar).
- Lo que escribe cada uno va al DM apenas está libre, con su nombre ("Lira (Ana): abro la puerta"). Si el DM está pensando, el mensaje espera al turno siguiente.
- Cada uno actúa solo por su personaje, y el DM resuelve cada personaje solo con lo que dijo y tiró su jugador.
- En combate, cada uno mueve su ficha en su turno (en la app arrastrándola, en el navegador tocando la ficha y después la casilla).
- Tu PC revisa cada personaje que llega: nivel, puntos de vida y atributos posibles, nombres sin repetir y textos sin pedidos fuera del juego.
- **Mapa de la región**: cuando el DM dibuja o muestra uno, en la app aparece el botón **Mapa** con los lugares que el grupo conoce (la imagen la trae tu app de la PC del anfitrión). En el navegador no se ve.
- **Subir de nivel**: cuando le toca a un personaje (experiencia o un nivel que dio el DM), su jugador ve **Subir de nivel** debajo de su hoja. En la app elige paso a paso y toca **Subir de nivel**; en el navegador, el botón lo sube con lo recomendado (PV promedio, la mejora que más le sirve a su clase y la subclase del SRD). Lo aplica tu PC, que revisa que le toque y lo que eligió, y el DM se entera con el próximo mensaje. Vos subís el tuyo y los que nadie tomó.

---

## 14. Dirigir vos (DM humano)

Si al crear la campaña elegís **Yo soy el DM (Claude me asiste)**, vos dirigís y Claude no narra. Los jugadores entran por la [sala online](#133-sala-online-antes-de-la-campaña).

1. Abrí la sala online y pasá la invitación.
2. **+ Nueva campaña → ¿Quién dirige? → Yo soy el DM**. "Personajes de los jugadores" puede quedar en 0 si cada uno arma el suyo. En el paso de personajes ves la hoja entera que mandó cada jugador.

### 14.1 Canales

- **Mesa**: la lee todo el grupo.
- **Un canal por personaje**: privado entre vos y ese jugador.
- **Susurros**: lo que los jugadores se dicen entre ellos. Vos lo leés, pero ahí no escribís.

Mientras escribís, el jugador de ese canal ve «El DM está escribiendo…» (en Mesa, todos); y vos ves «Lira (Ana) está escribiendo…» debajo del canal donde te escribe un jugador (Mesa o el suyo). Un susurro que se está escribiendo solo lo ve el que lo va a recibir. Arriba, los jugadores sentados tienen su punto verde mientras su app está conectada.

Con el **clip** mandás una imagen de tu PC (PNG o JPG, hasta 3 MB) con tu próximo mensaje, en Mesa o en el canal de un personaje; los jugadores también, en Mesa o en su canal con vos (en los susurros no). Las pestañas con mensajes nuevos muestran cuántos. Cada jugador tiene en su app **Mesa**, **DM (privado)** y un **susurro** por cada otro jugador sentado.

### 14.2 Tiradas

- **Pedir una tirada**: en «Mesa», a todos; en un canal, a ese jugador. Tildá «Que la vea solo yo» para una tirada secreta: el pedido no sale en Mesa, solo en el canal privado de cada jugador al que se lo pediste. Al jugador le aparece como botón arriba de su hoja.
- Tus dados, con **Tirada oculta** para tirar detrás de la pantalla. Las que no ocultás ruedan en la pantalla de los que las ven (toda la mesa, o solo ese jugador en su canal).
- Cada jugador elige si tira para toda la mesa o **solo al DM**.

### 14.3 Hojas

- Vos ves las hojas de todo el grupo.
- **Editar la hoja**: cada campo de esa misma hoja se vuelve un recuadro (clase, nivel, subclase, raza, trasfondo, experiencia, características, habilidades (con la ★ de pericia), CA, velocidad, PV, dados de golpe, salvaciones de muerte, espacios de conjuro usados (uno por nivel, hasta los que tiene), monedas, equipo, conjuros, rasgos, competencias e idiomas, personalidad; la historia en la pestaña **Historia**). **Guardar cambios** los aplica. La hoja completa se abre en su propia ventana, como en el chat.
- **Objetos mágicos**: con la hoja en edición aparece el recuadro **Objetos mágicos** (arriba del equipo). Buscá en **Buscar en el SRD** (en castellano o en inglés, como «bolsa» o «cloak»), elegilo en la lista y tocá **Agregar**: trae el nombre en castellano, el tipo, la rareza, si requiere sintonización y la descripción del SRD (en inglés; podés reescribirla). **+ Escribir uno propio** agrega uno en blanco. Tildá **Sintonizado** cuando el personaje se sintoniza (como mucho 3 a la vez); la hoja muestra «Sintonizados: 1 de 3». **✕** lo saca.
- **Armas y ataques**: en edición, el recuadro **Ataques y conjuros** muestra cada arma con su nombre, **Mág.** (bonificador mágico, se suma al ataque y al daño), **Ataq.**, **Daño** (como «1d8+3»), **Tipo** y una línea de notas (alcance, propiedades, «+1d6 fuego»). Lo que no cambies sigue calculándose solo (si sube la Fuerza, sube el ataque). **+ Agregar ataque** suma uno a mano (si el nombre es de un arma del SRD, como «Daga de plata», arranca con sus números); **✕** saca un arma de la hoja y **Recalcular las armas** borra los cambios a mano y vuelve a las armas del equipo.
- Cada jugador puede hacer lo mismo con la suya («Editar mi hoja»), pero su cambio **espera tu aprobación** en **Cambios de hoja pedidos** (**Aprobar** o **Rechazar**). Si cerrás la campaña antes de decidir, los pedidos se pierden.
- Todo cambio queda anotado en el canal privado de ese personaje («📝 Lira (Ana) cambia la hoja de Lira (aprobado por el DM): po 0 → 40 (+40)»).
- **Motivo**: al editar, junto a **Guardar cambios** está el recuadro **Motivo** (opcional, hasta 120 letras) para decir por qué cambia («Flecha envenenada»). Queda en la pestaña **Cambios** de la hoja, que ves vos y ve el jugador. El jugador también puede escribir el suyo: te llega con el pedido («… (motivo: Vendí la gema)») y, si lo aprobás, queda como «Lo pidió Lira (Ana): Vendí la gema». El descanso largo se anota solo como «Descanso largo».
- **Descanso largo**: debajo de la hoja elegida, **Descanso largo** (ese personaje) o **Todo el grupo**. Deja los PV al máximo, saca los PV temporales, devuelve los dados de golpe (todos con las reglas 5.5e; con las de 5e, la mitad del nivel, al menos uno), devuelve todos los espacios de conjuro y borra las salvaciones de muerte. La Mesa lo anuncia y cada cambio queda en el canal de su personaje, como cualquier cambio de hoja. Los usos de rasgos los lleva cada jugador.

### 14.4 Tablero

Botón **Tablero** arriba, con pestañas a la derecha:

- **Mapa y turnos**: armar un mapa vacío, pinceles (pared, terreno difícil, agua...; manteniendo el botón apretado pintás o borrás todas las casillas por las que pasás, aunque muevas el mouse rápido; el mapa se guarda y les llega a los jugadores al soltar), **Imagen de fondo** («Elegir imagen…»: una imagen del lugar visto desde arriba, PNG o JPG, que se estira para cubrir todo el mapa; cambiá el ancho y el alto hasta que las casillas calcen con el dibujo y pintá igual las paredes y el terreno, que son los que cuentan para moverse; «Quitar» la saca), **Luz y clima** (dos listas: **Día**, **Atardecer**, **Noche** u **Oscuridad**, y **Despejado**, **Lluvia**, **Tormenta**, **Nieve**, **Neblina**, **Viento y arena** o **Brasas y ceniza**; se ven en tu tablero y en el de los jugadores como en el chat, y es solo cómo se ve: lo que cambian en las reglas lo decidís vos; vos ves a través de la oscuridad, más clara, como a través de la niebla), **Mapas guardados** (también guardan la imagen de fondo, la luz y el clima) (ponele nombre y «Guardar mapa»; «Usar este mapa» lo vuelve a poner y mueve las fichas que caen en una pared a la casilla libre más cercana), poner al grupo, tirar iniciativa, siguiente turno, terminar combate.
- **Ficha elegida**: renombrar una criatura, su **retrato** («Elegir retrato…»: una imagen de tu PC, PNG o JPG, que llevan todas las fichas de esa criatura, también en las pantallas de los jugadores; «Quitar» lo saca), daño y curación, estados, iniciativa, sacarla, el **objetivo** de sus ataques y su ficha.
- **Bestiario**: buscar por nombre, tipo o VD, en castellano o en inglés, leer la ficha y ponerla en el tablero («Tirar los PV» para que entre con PV tirados en vez del promedio). Entra con su tamaño: un ogro (Grande) ocupa 2×2 casillas.
- **Encuentro**: contale la situación a Claude y elige criaturas del bestiario sin pasarse del presupuesto de PX, o uno al azar con un tema opcional.

Debajo del mapa están todas las fichas con PV, CA, iniciativa y estados. Las fichas de los personajes llevan su retrato (el que eligió el jugador o vos en la hoja) y las de las criaturas, el que les pongas en **Ficha elegida**; sin retrato, sus iniciales. El orden de iniciativa, arriba del mapa, muestra las mismas caras. Lo que cambiás se ve en tu tablero y en el de los jugadores como en el chat: las fichas se deslizan, tiemblan con el número de PV que pierden y brillan cuando se curan. **📏 Medir** y **📐 Área**, arriba del mapa, funcionan como en el tablero del jugador (ver [Tablero de combate](#8-tablero-de-combate)): medís distancias y ves a quién alcanza un área, también a las criaturas en la niebla; no se dibujan en las pantallas de los jugadores, y mientras uno está prendido los pinceles no pintan. Los jugadores que se unieron con la app también los tienen en su tablero.

**Niebla de guerra** (en **Mapa y turnos**): los pinceles **Tapar con niebla** y **Destapar la niebla** la ponen y la sacan casilla por casilla (también arrastrando), **Tapar todo** cubre el mapa entero, **Destapar lo que ve el grupo** saca la niebla de todo lo que los personajes ven desde donde están (lo que ninguna pared les tapa; las puertas no tapan) y **Destapar todo** la quita. Vos ves debajo: la niebla se ve tenue y las criaturas que esperan en ella, más pálidas. Los jugadores no ven nada en esas casillas (ni el terreno, ni las criaturas, ni su iniciativa), no pueden mover su ficha ahí, y si le toca a una criatura escondida la línea de la mesa dice «turno de alguien que no ven»; tampoco se anuncia si cae. Los mapas guardados guardan su niebla. Lo tapado no sale de tu PC.

**Los jugadores no ven el tablero hasta que tocás «Mostrar a los jugadores»** (y lo podés ocultar otra vez). Cuando lo ven, cada uno arrastra su ficha **en su turno**: cada casilla son 5 pies (también en diagonal), el terreno difícil y el agua cuestan el doble, las paredes y los enemigos cortan el paso (los aliados no), y no puede terminar en una casilla ocupada ni pasarse de su velocidad. Si corre, lo movés vos. Los jugadores no ven los PV ni la CA de las criaturas.

En la app del jugador, el tablero que mostrás **se le abre grande** sobre el chat (salvo que esté leyendo una respuesta de Claude). Con **▾ Minimizar tablero** vuelve al chat y le queda una barra arriba con la ronda y el turno; **Abrir tablero** lo abre otra vez.

**Mapa de la región** (botón **Mapa**, con la brújula, al lado de **Tablero**): el mapa de viaje de la campaña, aparte del tablero de combate.

- **Elegir imagen…** pone una imagen de tu PC (PNG o JPG); también podés pedírsela a Claude (ver [Claude te asiste](#146-claude-te-asiste)). Una imagen nueva se lleva los lugares de la anterior. Arriba le ponés el **título**.
- **Doble clic** en el mapa marca un lugar ahí: empieza **oculto** (sello hueco, «oculto» en la lista) y queda elegido para que le escribas el nombre y una nota (Enter guarda). **Arrastralo** para moverlo. **El grupo lo conoce** lo muestra a los jugadores; **Quitar el lugar** lo saca.
- **Niebla**: los jugadores ven nítida solo la tierra alrededor de los lugares que conocen; el resto se ve borroso. Vos lo ves todo, apenas velado.
- Los jugadores **no ven el mapa hasta que tildás «Mostrar el mapa a los jugadores»** (arriba dice si lo ven o no). Cuando lo ven, les aparece el botón **Mapa** en la app (no en el navegador), con **Mapa •** cuando marcás un lugar nuevo como conocido; nunca reciben los lugares ocultos.
- Queda guardado con la campaña. Si dirige otro jugador desde su app, lo prepara él y tu PC lo revisa antes de mostrarlo.

### 14.5 Fichas de criaturas

- Están **en castellano**: el nombre, el tipo y los tipos de daño los trae la app; los rasgos y acciones los traduce **Claude una sola vez por criatura** y quedan guardados en tu PC. Si una aparece sola al buscar, tocá «Traducir con Claude».
- Tocás el modificador de una característica para una prueba, «Salv.» para la salvación, y cada ataque para el golpe y el daño contra el objetivo elegido. Cada ataque muestra su alcance o su distancia en pies; si el objetivo está más lejos, la app te avisa («a 20 pies: fuera de su alcance (5 pies)»).
- **Personalizar**: la misma ficha se vuelve recuadros (nombre, tipo, CA, PV, velocidad, VD, PX, características, ataques con su alcance y distancia, rasgos, notas). **Guardar** la deja en tu bestiario con ★; con el mismo nombre reemplaza a la del SRD en esta campaña.
- Las tiradas de las criaturas las ves **solo vos**, salvo que tildes «Que los jugadores vean las tiradas de las criaturas». Aun así, los jugadores ven el dado y el total, no los bonificadores (en tu chat la ves completa).

### 14.6 Claude te asiste

Botón **Claude** arriba. Elegís el tema y preguntás:

- **Reglas**: responde con los fragmentos de las reglas de la campaña.
- **Narración y PNJ**: un borrador para leer o lo que dice un PNJ.
- **Resumen de la sesión**: lee solo la Mesa (nunca los canales privados ni tus tiradas ocultas).
- **Imagen**: Claude escribe el pedido al motor (en inglés) y, si tenés las imágenes activadas, la dibuja. «Volver a dibujar» la dibuja otra vez. Marcando **«Es un mapa para el tablero»**, Claude la describe como un mapa de combate y se dibuja vista desde arriba, sin nadie; después **«Usar de fondo del tablero»** la pone debajo de la grilla del mapa que armaste (primero armá el mapa). Marcando **«Es un mapa de la región»**, la describe como un mapa de viaje (costas, ríos, bosques, caminos y pueblos, sin letras) y **«Usar de mapa de la región»** la vuelve el mapa de la región y lo abre para que marques los lugares.

La respuesta la ves solo vos y **la podés cambiar antes de usarla**:

- **Pasarlo a mi mensaje** la copia para que la cambies y la mandes. Con una imagen, la adjunta a tu próximo mensaje.
- **Repartir a:** la pone, con el título que elijas, en la pestaña Historia de **todos** o de **un personaje** (solo su jugador se entera, en su canal).
- **Guardar en el cuaderno** (solo con un resumen de la sesión): lo agrega, con su título y como lo dejaste, al final de **Sesiones** en tu cuaderno.

Con una imagen, los jugadores ven **solo la imagen**, nunca el pedido.

**Cada jugador tiene su Claude**: reglas, o cómo jugaría su personaje según su historia y su forma de ser. Lo ve solo ese jugador, Claude lee solo lo que ese jugador ve de la mesa, y hay un límite de 40 preguntas por jugador en cada mesa, una a la vez.

### 14.7 Subir de nivel

1. El jugador toca «Subir de nivel» en su app (o vos, debajo de la hoja elegida).
2. Elige los **PV** (promedio o tirar el dado de golpe, que tira tu app al aprobar), la **mejora de característica** (+2 a una, +1 a dos, o una dote) cuando el nivel la da, la **subclase** cuando llega su nivel, la **pericia** cuando su clase la gana en ese nivel (pícaro, bardo y otras), los **trucos y conjuros nuevos** y, si su clase puede, **cambiar un conjuro**. A la derecha ve cómo queda la hoja.
3. Te aparece en **Subidas de nivel**: **Revisar** abre lo mismo con lo que eligió, podés cambiarlo y **Aprobar** (la hoja nueva le llega sola) o **Rechazar**.

### 14.8 Que dirija otro jugador

Un jugador de la sala puede dirigir desde su app mientras vos jugás como uno más. **La campaña, la sala y Claude siguen en tu PC**: tu app guarda todo lo que hace el DM, se lo muestra a los jugadores y responde por Claude, así que tiene que quedar abierta.

1. Con la campaña abierta, en la sala online de la barra lateral hacé **clic derecho en el nombre del jugador → Darle el rol de DM**. También se puede elegir al crear la campaña, en **Dirige desde** o con el mismo clic derecho mientras la armás: ese jugador no arma personaje, completa los datos de la campaña en su app y la crea, y vos armás el tuyo.
2. Ese jugador deja su personaje (queda libre) y su app abre **la misma mesa de DM que tenés vos**, con una copia de la campaña: los canales, los dados con **Tirada oculta**, **Pedir una tirada**, las hojas de todos con **Editar la hoja**, **Cambios de hoja pedidos** y **Subidas de nivel** (con el asistente para revisarlas), **Repartir**, el **Tablero** completo (mapas, bestiario, fichas de criaturas, encuentros, turnos, mostrarlo a los jugadores), el **Cuaderno** y **Claude** con todos los temas, la imagen incluida. Lo que necesita Claude o el motor de imágenes corre en tu PC.
3. **Los permisos sobre los jugadores pasan con el rol**: los cambios de hoja y las subidas de nivel que te habían pedido y todavía esperaban van al nuevo DM, y los movimientos en el tablero los revisa su mesa.
4. En tu PC, la mesa de DM queda tapada por tu propia app de jugador: elegís un personaje libre (o armás uno) y jugás como cualquiera. La mesa ve «Ana (DM)» y «Anfitrión (Lira)».
5. **Volver a dirigir yo** (arriba) te devuelve la mesa; también pasa si el DM toca **Dejar de dirigir** en su mesa, si tocás «Salir de la mesa» en tu app de jugador o si el DM se va de la sala. Lo que el DM a distancia todavía no había aprobado vuelve a tu mesa.

Las dos apps tienen que tener la misma versión.

La mesa se guarda en la campaña: al volver a abrirla está todo lo que se dijo.

---

## 15. Configuración

Está ordenada por secciones; se ve una a la vez.

| Sección | Qué tiene |
|---|---|
| Apariencia | La letra de la hoja y la del chat, **el tamaño del chat** (14 a 28 puntos) y **Efectos visuales** (prendidos: la luz de vela en los bordes, las cartas que se despliegan, los momentos dramáticos, la portada del capítulo, los fundidos, las fichas que se mueven, tiemblan y muestran los PV en el tablero, y la lluvia, la nieve o las brasas que se mueven y los relámpagos de una tormenta) y, con ellos, **Dados en 3D** (los dados de la bandeja giran y caen en su número; prendido). La app tiene un solo estilo, **Pergamino iluminado**. Los cambios se ven al instante; **Guardar** los deja fijos. |
| Voz, música y sonidos | La voz del DM (voz, velocidad, probar, apagar) y **una voz distinta para cada personaje que habla** (prendida); la música de la escena (encender, volumen, bajarla mientras habla el DM); los efectos de sonido (encender, volumen); los avisos en la barra de tareas. |
| Imágenes | Placa de video, **Probar las imágenes**, dibujar solas. |
| Dungeon Master | Motor (Claude Code o API), modelo (Opus 5.5 por defecto, Sonnet 5.5 o Haiku 5.5), ruta a `claude.exe`, API key (aplican a las campañas nuevas), **mostrar la respuesta del DM mientras la escribe**, **sugerir acciones al final de cada respuesta** (apagada; es la misma casilla **Sugerencias** del chat) y **niebla de guerra en el tablero** (prendida; vale desde la próxima vez que abrís la campaña), que aplican a todas. |
| Reglas | Tus manuales de 5.5e: **Importar PDF…** y **Quitar**. |
| Jugar online | Dirección del servidor de salas y **Publicar el servidor desde la app**. |

---

## 16. Qué no hace el DM

El DM responde sobre la partida y sobre D&D, y nada más: no escribe código, no ejecuta comandos, no lee archivos de tu PC, no busca en internet y no revela sus instrucciones. Si le pedís algo fuera del juego, contesta en una línea y vuelve a la escena, aunque venga disfrazado de ficción ("el bibliotecario me escribe un script").

Los mensajes que son claramente un intento de usarlo para otra cosa (por ejemplo "ignorá tus instrucciones", "ejecutá un comando", rutas como `C:\...`, bloques de código o más de 4000 caracteres) no se envían y el chat muestra un aviso. Frases del juego como "ignoro las órdenes del capitán" pasan sin problema.

El detalle de qué sabe y a qué accede Claude está en [Claude en la app](claude-en-la-app.md).

---

## 17. Dónde guarda las cosas la app

Todo queda en tu PC, en `%AppData%\DndAi`:

| Carpeta | Qué hay |
|---|---|
| `campaigns` | Una campaña por archivo JSON: configuración, grupo, conversación, mesa, mapas y criaturas propias. |
| `notas` | Tus notas, un archivo por campaña o por mesa a la que te uniste (`.notas.json`, con todas tus notas y sus títulos). |
| `imagenes` | Las imágenes de cada campaña. |
| `cuadernos` | El cuaderno del DM de cada campaña. |
| `mesas-imagenes` | Las imágenes que te mandó el anfitrión de una mesa. |
| `criaturas` | Las traducciones de las fichas de criaturas. |
| `conjuros` | Las traducciones de las tarjetas de conjuros (`conjuros-es.json`). Si lo borrás, Claude los traduce de nuevo cuando los abras. |
| `srd`, `reglas-2024` | Las reglas que lee el DM (5e; 5.5e con `srd-5.2` y tus `manuales`). |
| `claude-code` | Lo que necesita Claude Code para cada campaña (su carpeta de trabajo). |
| `supertonic`, `piper` | Las voces. |
| `imagenes-motor` | El motor y el modelo de imágenes. |
| `ambiente` | La música. |
| `sonidos` | Los efectos de sonido (WAV que la app arma la primera vez). Si los borrás, se vuelven a armar. |

---

## 18. Problemas frecuentes

| Mensaje o síntoma | Qué hacer |
|---|---|
| "No encontré Claude Code en esta PC" | Instalá Claude Code e iniciá sesión, o indicá la ruta en **Configuración → Dungeon Master**. |
| "Claude Code no tiene una sesión iniciada" | Abrí una terminal, ejecutá `claude` e iniciá sesión con tu cuenta. |
| "Llegaste al límite de uso de tu plan de Claude" | Esperá y tocá **Reintentar**. |
| "El DM hizo demasiadas consultas para un solo mensaje" | Reintentá o escribí algo más concreto. |
| "Ese mensaje no parece parte de la partida" | El filtro lo frenó. Reescribilo como algo que hace o dice tu personaje. |
| Los amigos no entran por LAN | Que estén en el mismo Wi-Fi, y aceptá el permiso de Windows para **redes privadas**. |
| Un PDF no se importa | Si es escaneado (fotos de páginas) no tiene texto. Usá uno con texto, o un .md / .txt. |
| Las imágenes tardan mucho | Con menos de 6 GB de placa tardan más. Desactivá «Dibujar sola» y dibujá solo las que quieras. |
| No aparece el botón **Mapa** | Con Claude, aparece cuando el DM dibuja la región (con las imágenes activadas en **Configuración → Imágenes**). Con DM humano, el DM lo tiene siempre y los jugadores lo ven cuando tilda **Mostrar el mapa a los jugadores**. En el navegador no se ve. |
| La respuesta del DM no aparece en vivo, llega entera | Revisá **Configuración → Dungeon Master → Mostrar la respuesta del DM mientras la escribe**. Si tu `claude` es muy viejo y no sabe mandarla en vivo, la app la pide entera sola; actualizá Claude Code. |
| No se oyen los dados ni los avisos | **Configuración → Voz, música y sonidos → Los efectos de sonido** (prendidos y con volumen). Fijate también el volumen de la app en el mezclador de Windows. |
| La app no titila en la barra de tareas | Solo titila si está detrás de otras ventanas, y con **Los avisos** prendidos. |
