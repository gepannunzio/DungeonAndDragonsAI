namespace DndAi.Core.Dm;

/// <summary>How the app talks to Claude. Fixed per campaign, because each engine keeps its own conversation history.</summary>
public enum DmEngine
{
    /// <summary>The Anthropic API with an API key; billed per use.</summary>
    Api,

    /// <summary>The local Claude Code CLI (<c>claude -p</c>), signed in with the player's Claude subscription.</summary>
    ClaudeCode,
}
