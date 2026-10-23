namespace DndAi.Core.Dm;

/// <summary>A model call failed. <see cref="Exception.Message"/> is written for the player, in Spanish.</summary>
public sealed class DmModelException : Exception
{
    public DmModelException(string message, Exception? inner = null, bool retryable = false)
        : base(message, inner)
    {
        Retryable = retryable;
    }

    public bool Retryable { get; }
}
