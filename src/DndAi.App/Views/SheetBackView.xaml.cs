using System.Windows;
using System.Windows.Controls;

namespace DndAi.App.Views;

public partial class SheetBackView : UserControl
{
    /// <summary>The editor of the sheet in play (a <see cref="Core.ViewModels.SheetEditorViewModel"/>): while it edits, the story is a box.</summary>
    public static readonly DependencyProperty EditorProperty =
        DependencyProperty.Register(nameof(Editor), typeof(object), typeof(SheetBackView));

    public object? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    public SheetBackView()
    {
        InitializeComponent();
    }
}
