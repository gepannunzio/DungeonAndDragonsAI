using System.Windows;
using System.Windows.Controls;

namespace DndAi.App.Views;

public partial class SheetBackView : UserControl
{
    /// <summary>The page's notes (a <see cref="Core.Notes.NotesViewModel"/>), written on the right half.</summary>
    public static readonly DependencyProperty NotesProperty =
        DependencyProperty.Register(nameof(Notes), typeof(object), typeof(SheetBackView));

    public SheetBackView()
    {
        InitializeComponent();
    }

    public object? Notes
    {
        get => GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }
}
