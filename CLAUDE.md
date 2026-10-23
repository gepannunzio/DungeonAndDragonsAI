# Notes for Claude

- Windows desktop app (WPF, .NET 8) for playing D&D 5e with Claude as DM. UI text and docs are in Spanish; code and comments in English.
- Keep all logic in `src/DndAi.Core` (net8.0, testable on Linux). `src/DndAi.App` is a thin WPF layer: XAML, code-behind for view-only behavior, DPAPI.
- The Ubuntu-packaged .NET SDK lacks the WindowsDesktop SDK, so `src/DndAi.App` only builds with Microsoft's SDK build (it ships `Sdks/Microsoft.NET.Sdk.WindowsDesktop`). The app cannot run on Linux; CI on `windows-latest` is the check.
- Conversations with the model are append-only: never rebuild `Campaign.SystemPrompt`, never edit or drop stored blocks, keep `DmTools.Specs` order and wording stable. Changing the tool list for existing campaigns needs a plan (thinking-block binding).
- The DM only plays the game. Three layers, keep all of them: `PlayerInputGuard` blocks obvious injection/agent requests before the model (keep its patterns narrow, every in-game phrase in `DmGuardrailsTests` must pass); `Content/Prompts/dm-guardrails.md` is appended at send time by `DmGuardrails.Apply` (not stored, so it reaches existing campaigns); the Claude Code engine runs with `--tools Read,Grep,Glob`, `--permission-mode dontAsk`, `--disallowedTools`, `--max-turns` and no `--allowedTools` (a blanket `Read` there opens every file on the PC).
- Two DM engines: `ClaudeCode` (default, runs `claude -p` with the user's subscription, session per campaign via `--session-id`/`--resume`) and `Api`. A campaign's engine is fixed at creation.
- The party (`Campaign.Party`) is made before the campaign starts and rendered into the frozen system prompt; changes during play must be sent as messages, not by rebuilding the prompt.
- The combat board is driven by a fenced ```board JSON block at the end of DM replies (`Combat/BoardBlock.cs`, format taught in `SystemPromptBuilder.BoardInstructions`). The chat strips it from the narration and replays the transcript to rebuild the board. Only campaigns created since the board exist know the format.
- Do not copy code or content from neuralinitiative/claude-dnd-skill (AGPL-3.0); ideas only.
- Tests never call the API or `claude`; use `FakeModelClient` / `FakeCliRunner` in `tests/DndAi.Core.Tests/Fakes.cs`.
