# Notes for Claude

- Windows desktop app (WPF, .NET 8) for playing D&D 5e with Claude as DM. UI text and docs are in Spanish; code and comments in English.
- Keep all logic in `src/DndAi.Core` (net8.0, testable on Linux). `src/DndAi.App` is a thin WPF layer: XAML, code-behind for view-only behavior, DPAPI.
- The Ubuntu-packaged .NET SDK lacks the WindowsDesktop SDK, so `src/DndAi.App` only builds with Microsoft's SDK build (it ships `Sdks/Microsoft.NET.Sdk.WindowsDesktop`). The app cannot run on Linux; CI on `windows-latest` is the check.
- Conversations with the model are append-only: never rebuild `Campaign.SystemPrompt`, never edit or drop stored blocks, keep `DmTools.Specs` order and wording stable. Changing the tool list for existing campaigns needs a plan (thinking-block binding).
- Tests never call the API; use `FakeModelClient` in `tests/DndAi.Core.Tests/Fakes.cs`.
