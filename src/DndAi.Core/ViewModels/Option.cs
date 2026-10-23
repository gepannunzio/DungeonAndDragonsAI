namespace DndAi.Core.ViewModels;

/// <summary>A value with the Spanish label shown for it in a combo box.</summary>
public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
