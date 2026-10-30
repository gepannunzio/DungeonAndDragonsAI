# D&D con Claude

Aplicación de escritorio para Windows para jugar Dungeons & Dragons 5e como jugador, con Claude como Dungeon Master.

## Estado

Paso 3 de 5 del plan:

1. **Base y chat con el DM**: campañas configurables (duración, tono, dificultad, tamaño del grupo, nivel inicial), chat con el DM y guardado local.
2. **Personajes y dados**: al crear la campaña armás cada personaje a mano o se lo pedís a Claude, y elegís si lo manejás vos o el DM como compañero. En el chat tenés la ficha del grupo con tiradas en un clic y una bandeja de dados animada, o podés cargar el resultado de tus dados reales.
3. **Tablero de combate**: cuando empieza un combate, el DM arma un mapa con terreno, fichas, puntos de vida y orden de iniciativa, que aparece arriba del chat. Arrastrás tus fichas para moverte y el movimiento se agrega a tu mensaje.
4. **Diseño visual**: cinco estilos para elegir en **Configuración** (Pergamino, Taberna, Sobrio, Mazmorra y Neón). La hoja de personaje es como la de papel: atributos, salvaciones, habilidades, ataques con sus tiradas, puntos de vida y equipo que lleva el DM durante la partida, dados de golpe, salvaciones de muerte, inspiración, personalidad, rasgos y equipo con monedas. El personaje se arma en diez pasos, con la hoja llenándose al costado.
5. **Voz e imágenes** (este paso): el DM lee cada respuesta en voz alta, en tu PC, gratis y sin internet. Hay diez voces «natural» ([Supertonic 3](https://github.com/supertone-inc/supertonic) con [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)), que suenan mucho más humanas, y las «básica» de [Piper](https://github.com/rhasspy/piper). Los dados, números y siglas se leen en palabras ("1d20+5" es "un dado de veinte más cinco", "CA" es "clase de armadura"). Además muestra imágenes de lugares, personajes y monstruos que se dibujan en tu placa de video con [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp) y FLUX.2 klein. Cada personaje tiene su retrato en la hoja, y las escenas donde aparece lo usan de referencia para que se parezca.
6. **Música de ambiente**: el DM marca el clima de cada escena (taberna, ciudad, viaje, mazmorra, misterio, combate, jefe final, tristeza, calma, victoria o silencio) y la app pone música libre que va con eso, en loop. Si preferís tu propia música, la barra te da una búsqueda en YouTube para ese clima.

Además, **reglas 5.5e (2024)**: al crear una campaña elegís con qué reglas juega, D&D 5.5e (2024, la opción por defecto) o 5e (2014). Las de 2024 traen el [SRD 5.2](https://www.dndbeyond.com/srd), que Wizards publicó con licencia abierta, y podés sumar tus propios manuales en PDF para que el DM los consulte (por ejemplo para las subclases del Manual del Jugador, que no están en el SRD). Las campañas que ya tenías siguen con 5e. El armado de personaje sigue las reglas de la campaña: en 5.5e elegís especie (sin bonos de atributo), el trasfondo suma +2/+1 o +1/+1/+1 a sus tres atributos y te da una dote de origen y dos habilidades, y los rasgos de clase, los conjuros preparados y el equipo inicial (con su oro) son los de 2024.

Además, **lobby para jugar con otros**: desde una campaña abrís un lobby y tus amigos se suman. En tu misma red entran desde el navegador del celular o la PC, sin instalar nada. Desde sus casas, cada uno instala la app, toca **Unirse a una partida** y pega tu invitación, como en cualquier juego online. Vos elegís con qué personaje jugás, cada uno elige uno de los otros, ve su hoja, tira dados y le habla al DM. Con la mesa abierta, vos sos un jugador más: jugás, tirás, movés y ves solo a tu personaje; los que nadie tomó los lleva el DM.

Además, **mesa con DM humano**: al crear una campaña elegís **¿Quién dirige?**. Si dirigís vos, Claude no narra: los jugadores entran por la sala online y la mesa tiene un canal **Mesa** para todo el grupo y un canal privado con cada personaje. Vos ves todas las hojas, tirás en público, en privado o en oculto, y le pedís tiradas a un jugador (o a todos) con un botón que le aparece en su app. Cada jugador elige si escribe o tira para toda la mesa o **solo al DM**. Vos y cada jugador cambian las hojas en juego (PV, monedas, objetos...) y cada cambio queda anotado en el canal del personaje. Armás el **tablero** (mapa, grupo, criaturas del bestiario SRD o un encuentro al azar según el nivel del grupo), llevás PV, condiciones, iniciativa y turnos, y cada jugador mueve su ficha en su turno con las reglas de movimiento. **Claude te asiste** sin jugar: a vos con reglas, narración y PNJ, el resumen de la sesión (que repartís a la hoja de todos) e imágenes; a cada jugador con reglas y con cómo jugaría su personaje. La **subida de nivel** la calcula la app (PV, rasgos, mejora de característica) y la aprobás vos.

Y **comodidades**: menú en cada campaña de la lista para renombrarla o borrarla, notas en su propia pestaña de la hoja, zoom de la hoja, la configuración ordenada por secciones y el servidor para jugar online publicado por la app la primera vez que la abrís.

## Cómo probarla

1. Bajá el ejecutable desde la pestaña **Actions** del repo: abrí la última corrida verde del workflow **CI** y descargá el artifact `DndAi-win-x64`. Adentro está `DndAi.exe`, que no necesita instalar .NET.
2. Instalá [Claude Code](https://claude.com/claude-code) y abrí una terminal con `claude` una vez para iniciar sesión con tu cuenta de Claude (Pro o Max). La app lo detecta sola; si no lo encuentra, en **Configuración** podés indicar la ruta de `claude.exe`.
3. Creá una campaña, armá el grupo y jugá. Si la campaña empieza en un nivel mayor que 1, cada personaje (a mano o hecho por Claude) arranca con todo lo de ese nivel: puntos de golpe, rasgos de clase con la subclase que elijas en el paso de clase (la del SRD, cualquier otra del Manual del Jugador elegida de la lista, o el nombre de otra; de las que no son del SRD la app trae solo el nombre y el DM aplica sus rasgos), espacios de conjuro, experiencia y las mejoras de característica, que la app reparte en lo que más usa la clase y podés mover con «−» y «+». En el paso **Equipo** elegís el equipo inicial de tu clase (con el arma que quieras cuando dice «un arma marcial») y la CA se calcula sola con la armadura, el escudo y tu Destreza (o la defensa sin armadura del bárbaro y el monje); si escribís otro número, queda hasta que tocás **Recalcular**. En el paso **Conjuros** elegís trucos y conjuros de la lista del SRD de tu clase, hasta el nivel que alcanzás y en la cantidad que te toca; los nombres están en castellano y en inglés, y la hoja muestra tu CD y tu bonificador de ataque. **Sugerir equipo y conjuros con Claude** arma las dos cosas según tu idea, tu trasfondo y tu historia (en la sala online lo hace el Claude del anfitrión). El DM ve los conjuros de cada personaje en cada turno, también en campañas que ya venías jugando. Enter envía, Shift+Enter agrega una línea. Cada tirada se agrega al mensaje que estás escribiendo, para que la mandes junto con lo que hace tu personaje.
4. En el chat, **Hoja completa** abre la hoja de papel. Tocá cualquier número para tirarlo. La hoja la lleva el DM: cuando pasa algo en el juego (daño, curación, descansos, oro, objetos, experiencia) la actualiza él, y solo si las reglas lo permiten; vos no podés editarla. La pestaña **Historia** tiene la historia y la personalidad del personaje, y las **notas del DM**: cuando tu personaje recibe o encuentra algo escrito (una carta, una inscripción, un acertijo), el DM te lo entrega y queda guardado ahí para releerlo, también en campañas que ya venías jugando; si se lo da a otro jugador, solo lo lee él. La pestaña **Notas** tiene un espacio para tus notas de la campaña, con la letra del chat. Las notas quedan guardadas en tu PC (en `%AppData%\DndAi\notas`) y el DM no las lee; los que se unen a tu mesa tienen sus propias notas, en su app o en el navegador. Arriba a la derecha está el zoom (**−**, **100%**, **+**); también con Ctrl + ruedita del mouse o Ctrl + «+», «−» y «0». En 100% la hoja ocupa el ancho de la ventana, y la app recuerda el zoom. En **Configuración**, ordenada por secciones (Apariencia, Voz y música, Imágenes, Dungeon Master y Jugar online), elegís el estilo y la letra de la hoja y del chat. El botón **‹** junto a las campañas (o Ctrl+B) oculta la lista. Con clic derecho en una campaña de la lista, o con su botón **⋯**, la abrís, la renombrás (también F2) o la borrás (también Supr); renombrarla cambia solo cómo la ves, la partida y el DM siguen igual.
5. La primera vez que el DM habla con una voz «natural», la app baja el modelo (unos 130 MB, una sola vez, en `%AppData%\DndAi\supertonic`); las «básica» bajan el motor Piper y la voz (entre 80 y 130 MB, en `%AppData%\DndAi\piper`). Si venías usando una voz de Piper, elegí una «natural» en Configuración. En **Configuración**, en "La voz del DM", elegís la voz y la velocidad, la probás o la apagás. En el chat, **■ Callar** corta la voz y **🔊 Escuchar** relee una respuesta.
6. Cuando el DM llega a un lugar importante o presenta a alguien, pone una imagen debajo de su respuesta. También podés pedirle que te muestre un lugar o un personaje. Al principio cada imagen tiene un botón **🖼 Dibujar**; la primera vez baja el motor y el modelo (unos 8 GB, una sola vez, en `%AppData%\DndAi\imagenes-motor`). En **Configuración**, en "Las imágenes del DM", elegís tu placa (NVIDIA u otra), probás una imagen y podés hacer que se dibujen solas. Con una placa de 6 GB o más, cada imagen tarda entre 10 y 40 segundos. Al empezar, el DM le da un retrato a cada personaje del grupo: aparece en la hoja (con **🖼** para dibujarlo), y las escenas donde está ese personaje lo usan para que salga igual. Tocá una imagen para abrirla en grande; se guardan en `%AppData%\DndAi\imagenes`.
7. El DM marca el clima de la escena y suena música que va con eso; también en campañas que ya venías jugando, desde su próxima respuesta. Arriba de la caja de texto aparece la barra de música: **🎵 Taberna**, el tema y su autor, **⏭** para otro tema del mismo clima, **Silenciar música**, el volumen y **Buscar en YouTube**, que abre una búsqueda para ese clima si preferís poner la tuya. Cada tema se baja la primera vez que suena (entre 1 y 10 MB, en `%AppData%\DndAi\ambiente`). En **Configuración**, en "La música de la escena", la apagás o cambiás el volumen. Los que se unen a tu mesa escuchan la misma música en su app; en el navegador ven el clima y el link de YouTube.

### Reglas 5.5e y tus manuales

1. En **+ Nueva campaña**, en "Reglas", elegí **D&D 5.5e (2024)** o **D&D 5e (2014)**. Queda fija en la campaña.
2. En **Configuración**, en "Tus manuales de 5.5e", tocá **Importar PDF…** y elegí tus libros (PDF con texto, o .md / .txt). La app los convierte a texto en tu PC, en `%AppData%\DndAi\reglas-2024\manuales`, y el DM los consulta en todas las campañas 5.5e, también en las que ya empezaste. Los libros no salen de tu PC salvo los fragmentos que el DM lee para resolver una regla. Un PDF escaneado (fotos de las páginas) no tiene texto y no se puede importar.
3. Con **Quitar** sacás un libro. Si importás otro con el mismo nombre de archivo, reemplaza al anterior.
4. Al armar personajes de una campaña 5.5e, el paso 2 es **Especie** y en **Trasfondo** elegís uno de la lista (los cuatro del SRD y los del Manual del Jugador) o escribís el tuyo: la app marca sus dos habilidades, suma la dote de origen a los rasgos y te deja repartir los bonos en "Bonos del trasfondo". Las especies, trasfondos, dotes y subclases que solo están en el Manual del Jugador aparecen por nombre: sus reglas las aplica el DM con tus manuales. Si cambiás las reglas en el formulario, las hojas se rearman con las nuevas (y en la sala online vuelven a sus jugadores).

### Jugar con otros (lobby)

1. En el chat de una campaña tocá **Abrir lobby**, elegí **En la misma red (LAN)** y con qué personaje jugás vos, y tocá **Abrir lobby** de nuevo. La app muestra una dirección (por ejemplo `http://192.168.0.12:5180/?c=K7QM2X`) y un código de seis letras. La primera vez, Windows puede preguntar si la app puede usar la red: aceptá para **redes privadas**.
2. Los demás, conectados a la misma red Wi-Fi que vos, abren esa dirección en el navegador, ponen su nombre y eligen a qué personaje juegan. El tuyo figura como "lo juega el anfitrión" y los que maneja el DM no se pueden elegir. Mientras la mesa está abierta sos un jugador más: hablás, tirás, movés la ficha y ves la hoja solo de tu personaje, y los que nadie tomó los lleva el DM como compañeros hasta que alguien los elija. Al cerrar la mesa volvés a manejar a todos los tuyos.
3. Cada participante ve el chat, su hoja (con tiradas en un clic) y una fila de dados; las tiradas las hace tu PC y todos ven el dado rodar en vivo, con el nombre de quien tira. Una tirada no se puede escribir a mano ni editar: viaja sola al DM con el próximo mensaje de quien la hizo (si no tiene nada que agregar, toca Enviar). Cada uno actúa solo por su personaje, vos también, y el DM resuelve cada personaje solo con lo que dijo y tiró su jugador. En combate, todos ven el tablero en vivo y cada uno mueve su ficha en su turno (en la app arrastrándola, en el navegador tocando la ficha y después la casilla); el movimiento se anota en su mensaje. Lo que escriben va al DM apenas está libre, con el nombre de quien habla ("Lira (Ana): abro la puerta"). Si el DM está pensando, el mensaje espera y sale en el turno siguiente junto con los demás. Tus mensajes salen con el nombre de tu personaje.
4. En el panel del lobby ves quién está conectado y podés **Sacar** a alguien. El lobby se cierra con **Cerrar lobby**, al salir de la campaña o al cerrar la app. Si alguien cierra la página, vuelve a entrar con el mismo nombre y recupera su personaje.

#### A distancia (cada uno con la app)

Para que se unan desde cualquier lugar, la mesa pasa por un **servidor de salas** chico y gratis en tu cuenta de Cloudflare (`relay/`). Se arma una sola vez y lo hace la app:

1. La primera vez que abrís la app sin servidor, te ofrece **Jugar online con tus amigos**: creá una cuenta gratis en Cloudflare, en la [página de tokens](https://dash.cloudflare.com/profile/api-tokens) tocá «Create Token» con la plantilla «Edit Cloudflare Workers», pegá el token y tocá **Publicar el servidor**. La app lo sube, activa su dirección (por ejemplo `https://dndai-relay.tu-usuario.workers.dev`) y la guarda. El token no se guarda. Si tocás **Ahora no**, no te lo vuelve a preguntar: está en **Configuración** → **Jugar online** → **Publicar el servidor desde la app**. Si preferís hacerlo a mano con Node y wrangler, los pasos están en [relay/README.md](relay/README.md); después pegás la dirección en esa misma sección.
2. En el chat de la campaña tocá **Abrir lobby**, elegí **A distancia (Online)** y tu personaje, y tocá **Abrir lobby** de nuevo. Te da un link como `https://dndai-relay.tu-usuario.workers.dev/r/K7QM2X`; pasáselo a tus amigos.
3. Cada amigo baja el mismo `DndAi.exe`, toca **Unirse a una partida** (abajo de "+ Nueva campaña"), pega el link, elige su personaje y pone su nombre. No necesitan Claude, ni cuenta, ni configurar nada.
4. Cada uno ve el chat, su hoja de papel con tiradas en un clic y una fila de dados; las tiradas las hace tu PC, para que nadie haga trampa. Si en su app está activada la voz, el DM les habla en su PC.
5. Si a alguien se le corta, la app reconecta sola; si cierra la app, vuelve a unirse con la misma invitación y el mismo nombre y recupera su personaje. Si se corta tu conexión con el servidor, **Reconectar** te da una invitación nueva. **Cerrar lobby** termina la mesa para todos. Cada invitación es nueva: al volver a abrir el lobby cambia el código.

#### Sala online antes de la campaña

Para que cada uno arme su propio personaje, abrí la sala primero y después elegí la campaña:

1. En la barra lateral tocá **Abrir sala online** (usa el mismo servidor de salas) y pasales la invitación con **Copiar**. Tus amigos se unen con **Unirse a una partida** y solo ponen su nombre; esperan en la sala hasta que elijas la campaña.
2. **Campaña nueva**: mientras completás el formulario, cada jugador ve la hoja de creación paso a paso en su app, al nivel inicial que elegiste, y la arma a mano o le pide a Claude que la arme (Claude corre en tu PC). Cuando la manda, aparece como un personaje más en "Tu grupo" con el nombre del jugador. "Personajes de esta PC" son los tuyos y los compañeros del DM; los de la sala se suman. **Crear y empezar** espera a que todos hayan mandado su personaje, y cada uno arranca jugando el suyo. Si cambiás el nivel inicial, los personajes vuelven a sus jugadores para ajustarlos.
3. **Campaña guardada**: cada jugador elige uno de los personajes libres. Si no queda ninguno, la app le pide que arme uno nuevo, al nivel del grupo; cuando lo manda, entra al grupo, la campaña lo guarda y el DM lo conoce con el próximo mensaje.
Al abrir la campaña en la sala, si hay más de un personaje que podrías jugar, la app te pide que elijas el tuyo entre los que no eligió nadie; después podés cambiarlo solo por otro libre.

4. Al salir de una campaña la sala sigue abierta y los jugadores vuelven a esperar; en el panel de la sala dentro de la campaña podés cambiar con qué personaje libre jugás vos. **Cerrar sala** (en la barra lateral o en ese panel) la termina para todos, y cerrar la app también.

#### Dirigir vos (DM humano)

1. Abrí la sala online desde la barra lateral y pasá la invitación, como arriba.
2. **Nueva campaña** → en **¿Quién dirige?** elegí «Yo soy el DM (Claude me asiste)». "Personajes de los jugadores" puede quedar en 0 si cada uno arma el suyo en la sala.
3. En la mesa, arriba elegís el canal: **Mesa** lo lee todo el grupo y la pestaña de un personaje solo su jugador (las pestañas con mensajes nuevos muestran cuántos). A la derecha: **Pedir una tirada** (en «Mesa» a todos, en un canal a ese jugador; tildá «Que la vea solo yo» para una tirada secreta), las hojas de todo el grupo y tus dados, con **Tirada oculta** para tirar detrás de la pantalla.
4. Cada jugador ve el canal Mesa y su canal privado con vos. Con **🔒 Solo al DM** tildado, sus mensajes y tiradas te llegan solo a vos. Las tiradas que le pedís le aparecen como botones arriba de su hoja.
5. **Hojas**: debajo de la hoja elegida está **Cambiar la hoja de …** (PV, PV temporales, dados de golpe, salvaciones de muerte, experiencia, inspiración, monedas, agregar o sacar un objeto). Cada jugador tiene lo mismo para su propia hoja en su app. Todo cambio, tuyo o de él, aparece en el canal privado de ese personaje («📝 Lira (Ana) cambia la hoja de Lira: po 0 → 40»).
6. **Tablero** (botón 🗺 arriba): **Armar** hace un mapa vacío del tamaño que elijas; con un pincel («Pintar pared», «terreno difícil», «agua»...) tocás casillas para pintarlas. **Poner al grupo** pone a los personajes con los PV, CA y velocidad de su hoja; el **bestiario** busca criaturas del SRD de la edición de la campaña (nombre, tipo o VD) y las agrega numeradas; **Encuentro al azar** arma uno con el presupuesto de PX de las reglas para el nivel y el tamaño del grupo (fácil, moderado o difícil, con un tema opcional como «goblin» o «undead»). Tocando una ficha la elegís: daño y curación (en un personaje cambian su hoja), condiciones, iniciativa, **Correr (Dash)** y sacarla. **Tirar iniciativa** tira d20 + bonificador para quien no tenga, y **Siguiente turno** pasa al siguiente en orden y empieza una ronda nueva al final. Vos movés cualquier ficha arrastrándola.
7. Cada jugador ve el tablero y arrastra su ficha **en su turno**: cada casilla son 5 pies (también en diagonal), el terreno difícil y el agua cuestan el doble, las paredes y los enemigos cortan el paso (los aliados no), no puede terminar en una casilla ocupada ni pasarse de su velocidad. Si no puede, la app le dice por qué; si puede, el movimiento aparece en la Mesa («🗺 Lira: B2 → D2 (10 pies)»).
8. **🤖 Claude** (botón arriba): elegís Reglas, Narración y PNJ, Resumen de la sesión o Imagen, y preguntás. La respuesta la ves solo vos: **Pasarlo a mi mensaje** la copia para que la cambies y la mandes, y **Repartir a todos** la pone (con el título que elijas) en la pestaña Historia de la hoja de cada personaje, también en la app de cada jugador. El resumen lee solo la Mesa (nunca los canales privados ni tus tiradas ocultas). Imagen arma el pedido y lo dibuja si tenés las imágenes activadas en Configuración (queda en tu PC para compartirla). Claude corre en tu PC con tu motor (Claude Code o API).
9. **Subir de nivel**: un jugador toca «⬆ Pedir subir de nivel» en su app (o vos, con «⬆ Subir de nivel» debajo de la hoja elegida). En **Subidas de nivel** ves el cálculo (PV con el promedio de la clase, rasgos nuevos, mejora de característica, y si le alcanza la experiencia) y lo aprobás o rechazás. Los conjuros nuevos se eligen con el DM.
10. Cada jugador, en su app, tiene **Preguntale a Claude**: reglas, o cómo jugaría su personaje según su historia y su forma de ser. Contesta en tu PC y la respuesta la ve solo ese jugador; Claude lee solo lo que ese jugador ve de la mesa. Hay un límite de 40 preguntas por jugador en cada mesa, una a la vez, y pasan el mismo filtro que los mensajes.

La mesa se guarda en la campaña: al volver a abrirla está todo lo que se dijo.

Tu PC revisa cada personaje que llega: nivel, puntos de vida y atributos posibles, nombres sin repetir y textos sin pedidos fuera del juego.

El servidor no guarda la partida ni ve tu Claude: solo pasa mensajes entre tu app y las de tus amigos. El plan gratis de Cloudflare alcanza de sobra para una mesa.

Las campañas se guardan en `%AppData%\DndAi\campaigns`, un archivo JSON por campaña.

### Motores del DM

- **Claude Code (por defecto)**: la app ejecuta `claude -p` en segundo plano con tu suscripción, sin API key ni costo extra. Cada mensaje cuenta para los límites de uso de tu plan. El DM solo puede leer las reglas (herramientas Read, Grep y Glob, en `%AppData%\DndAi\srd` para 5e y `%AppData%\DndAi\reglas-2024` para 5.5e, con tus manuales; ver [El DM solo juega](#el-dm-solo-juega)); tu configuración personal de Claude Code (MCP, hooks, comandos) no se usa.
- **API de Anthropic**: pagás por uso con una API key de [console.anthropic.com](https://console.anthropic.com), que se guarda cifrada con tu usuario de Windows (o se toma de `ANTHROPIC_API_KEY`).

El motor se elige en **Configuración** y queda fijo en cada campaña al crearla. En los dos casos podés elegir el modelo: Opus 5.5 (por defecto, mejor narración), Sonnet 5.5 o Haiku 5.5.

### El DM solo juega

El DM responde sobre la partida y sobre D&D, y nada más: no escribe código, no ejecuta comandos, no lee archivos de tu PC, no busca en internet y no revela sus instrucciones. Hay tres capas:

1. **Filtro de entrada** (`PlayerInputGuard`): los mensajes que son claramente un intento de usarlo como agente (por ejemplo "ignorá tus instrucciones", "ejecutá un comando", rutas como `C:\...`, bloques de código o más de 4000 caracteres) no se envían y el chat muestra un aviso. Es estrecho a propósito para no frenar frases del juego como "ignoro las órdenes del capitán".
2. **Reglas en el prompt** (`Content/Prompts/dm-guardrails.md`): se agregan al final del system prompt en cada mensaje, así valen también para campañas ya creadas. Ante un pedido fuera de la partida el DM contesta en una línea y vuelve a la escena, aunque venga disfrazado de ficción ("el bibliotecario me escribe un script").
3. **Herramientas** (solo motor Claude Code): `--tools Read,Grep,Glob`, `--permission-mode dontAsk` (rechaza cualquier acceso fuera de la carpeta de la campaña y del SRD), `--disallowedTools` para todo lo que escribe, ejecuta o navega, y `--max-turns 8`.

## Desarrollo

Requiere el SDK de .NET 8.

```
dotnet build DndAi.sln
dotnet test DndAi.sln
dotnet run --project src/DndAi.App   # solo en Windows
```

| Proyecto | Qué tiene |
|---|---|
| `src/DndAi.Core` | Toda la lógica, sin dependencias de Windows: campañas, el DM y su conexión con Claude, búsqueda en el SRD, configuración y view models (MVVM con CommunityToolkit.Mvvm). |
| `src/DndAi.App` | La interfaz WPF: ventanas, vistas XAML y el cifrado de la API key con DPAPI. Compila en cualquier sistema (`EnableWindowsTargeting`) pero corre solo en Windows. |
| `tests/DndAi.Core.Tests` | Tests xUnit de Core. No llaman a la API ni a `claude`: usan clientes falsos. |

El workflow `.github/workflows/ci.yml` compila, corre los tests y publica el `.exe` en Windows en cada push y PR.

### Cómo habla con Claude

Con Claude Code (`ClaudeCodeDungeonMaster`): el system prompt de la campaña se escribe en un archivo y se pasa con `--system-prompt-file`; el primer turno abre la sesión con `--session-id` y los siguientes la retoman con `--resume`. El mensaje del jugador va por stdin y la respuesta se lee del JSON de `--output-format json`. La idea de usar `claude -p` viene de [claude-dnd-skill](https://github.com/neuralinitiative/claude-dnd-skill); no copiamos código ni contenido de ese proyecto (es AGPL-3.0).

Con la API (`DungeonMaster`):

- SDK oficial `Anthropic` para C#, endpoint beta de Messages (para los fallbacks del servidor ante rechazos).
- El system prompt (persona del DM, guías del DM y la configuración de la campaña) se arma al crear la campaña y queda guardado en ella, así no cambia nunca durante una partida. Eso mantiene el caché de prompts y la validez de los bloques de pensamiento que se reenvían.
- El historial solo se agrega, nunca se edita. Las respuestas del modelo se guardan bloque por bloque (texto, pensamiento con firma, llamadas a herramientas) y se reenvían tal cual.
- El DM tiene una herramienta, `lookup_srd`, que busca en el SRD 5e embebido en la app (en las campañas 5.5e, en el SRD 5.2 y en tus manuales importados).

## Créditos

- **D&D 5e SRD**: Wizards of the Coast, bajo la Open Gaming License v1.0a (`src/DndAi.Core/Content/Srd/LICENSE-OGL.txt`). Conversión a Markdown de [Ben Morton](https://github.com/BTMorton/dnd-5e-srd) (MIT).
- **D&D SRD 5.2** (reglas 2024): This work includes material from the System Reference Document 5.2 ("SRD 5.2") by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode. Conversión a Markdown de [springbov/dndsrd5.2_markdown](https://github.com/springbov/dndsrd5.2_markdown), con los archivos renombrados (`src/DndAi.Core/Content/Srd2024`, aviso y licencia en `NOTICE.txt` y `LICENSE-CC-BY-4.0.txt`, que se copian junto al ejecutable).
- **Tus manuales**: los libros oficiales no tienen licencia abierta, así que la app no trae ninguno; solo convierte en tu PC los que vos importás. Lee los PDF con [PdfPig](https://github.com/UglyToad/PdfPig) (Apache 2.0).
- **Guías del DM** (`src/DndAi.Core/Content/DmInstructions`): del kit "Claude Dungeon Master", licencia MIT.
- **Voz natural**: el motor [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0, viene con la app) y el modelo [Supertonic 3](https://huggingface.co/Supertone/supertonic-3) (código MIT, modelo OpenRAIL-M), que se baja la primera vez que se usa.
- **Voz básica**: [Piper](https://github.com/rhasspy/piper) (MIT) y las voces de [rhasspy/piper-voices](https://huggingface.co/rhasspy/piper-voices), cada una con la licencia de su ficha. No vienen con la app: se bajan la primera vez que se usan.
- **Imágenes**: [stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp) (MIT) con [FLUX.2 klein 4B](https://huggingface.co/leejet/FLUX.2-klein-4B-GGUF), su codificador de texto [Qwen3 4B](https://huggingface.co/unsloth/Qwen3-4B-GGUF) y el autoencoder de [Comfy-Org/flux2-klein-4B](https://huggingface.co/Comfy-Org/flux2-klein-4B), todos Apache 2.0. No vienen con la app: se bajan la primera vez que se dibuja una imagen.
- **Música de ambiente**: temas de [OpenGameArt](https://opengameart.org) bajo CC0 (dominio público), de RandomMind, stereoscopic, cynicmusic, TAD, Katana, Eldritch Grim, nene, iamoneabe, MintoDog, Juhani Junkala, Emma_MA y Cethiel. No vienen con la app: se bajan la primera vez que suenan. La lista con el link de cada uno está en `src/DndAi.Core/Ambience/AmbienceLibrary.cs`.
- **Tipografías** (`src/DndAi.App/Fonts`): Cinzel, EB Garamond, Alegreya Sans, Archivo, Spectral, Inter, Source Serif 4, Cormorant Garamond, Chakra Petch, Spline Sans y Kalam, todas bajo la SIL Open Font License 1.1 (licencias en `Fonts/licenses`, que se copian junto al ejecutable).
