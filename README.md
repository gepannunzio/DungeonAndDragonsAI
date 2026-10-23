# D&D con Claude

Aplicación de escritorio para Windows para jugar Dungeons & Dragons 5e como jugador, con Claude como Dungeon Master.

## Estado

Paso 1 de 5 del plan:

1. **Base y chat con el DM** (este paso): campañas configurables (duración, tono, dificultad, tamaño del grupo, nivel inicial), chat con el DM y guardado local.
2. Personajes (creados por el jugador o delegados a Claude, cada uno manejado por el jugador o por Claude) y dados animados o cargados a mano.
3. Tablero de combate.
4. Diseño visual del front.
5. Voz e imágenes.

## Cómo probarla

1. Bajá el ejecutable desde la pestaña **Actions** del repo: abrí la última corrida verde del workflow **CI** y descargá el artifact `DndAi-win-x64`. Adentro está `DndAi.exe`, que no necesita instalar .NET.
2. Al abrirla te pide una API key de Anthropic (se consigue en [console.anthropic.com](https://console.anthropic.com)). Se guarda cifrada con tu usuario de Windows. También toma la variable de entorno `ANTHROPIC_API_KEY` si existe.
3. Creá una campaña y jugá. Enter envía, Shift+Enter agrega una línea.

Las campañas se guardan en `%AppData%\DndAi\campaigns`, un archivo JSON por campaña.

Cada mensaje al DM usa la API de Claude y tiene costo. En **Configuración** podés elegir el modelo: Opus 5.5 (por defecto, mejor narración), Sonnet 5.5 o Haiku 5.5 (más baratos).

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
| `tests/DndAi.Core.Tests` | Tests xUnit de Core. No llaman a la API: usan un cliente falso. |

El workflow `.github/workflows/ci.yml` compila, corre los tests y publica el `.exe` en Windows en cada push y PR.

### Cómo habla con Claude

- SDK oficial `Anthropic` para C#, endpoint beta de Messages (para los fallbacks del servidor ante rechazos).
- El system prompt (persona del DM, guías del DM y la configuración de la campaña) se arma al crear la campaña y queda guardado en ella, así no cambia nunca durante una partida. Eso mantiene el caché de prompts y la validez de los bloques de pensamiento que se reenvían.
- El historial solo se agrega, nunca se edita. Las respuestas del modelo se guardan bloque por bloque (texto, pensamiento con firma, llamadas a herramientas) y se reenvían tal cual.
- El DM tiene una herramienta, `lookup_srd`, que busca en el SRD 5e embebido en la app.

## Créditos

- **D&D 5e SRD**: Wizards of the Coast, bajo la Open Gaming License v1.0a (`src/DndAi.Core/Content/Srd/LICENSE-OGL.txt`). Conversión a Markdown de [Ben Morton](https://github.com/BTMorton/dnd-5e-srd) (MIT).
- **Guías del DM** (`src/DndAi.Core/Content/DmInstructions`): del kit "Claude Dungeon Master", licencia MIT.
