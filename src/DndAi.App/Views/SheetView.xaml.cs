using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DndAi.App.Views;

public partial class SheetView : UserControl
{
    /// <summary>Runs a <see cref="Core.ViewModels.SheetRoll"/> when a number on the sheet is clicked. Without it the sheet is read-only.</summary>
    public static readonly DependencyProperty RollCommandProperty =
        DependencyProperty.Register(nameof(RollCommand), typeof(ICommand), typeof(SheetView));

    /// <summary>The editor of this sheet (a <see cref="Core.ViewModels.SheetEditorViewModel"/>), at a table a person runs; null keeps it read-only.</summary>
    public static readonly DependencyProperty EditorProperty =
        DependencyProperty.Register(nameof(Editor), typeof(object), typeof(SheetView));

    public object? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    /// <summary>Opens a spell's card when its name is clicked (a <see cref="Core.ViewModels.SpellCardsViewModel"/>); null leaves the names as text.</summary>
    public static readonly DependencyProperty SpellCardsProperty =
        DependencyProperty.Register(nameof(SpellCards), typeof(object), typeof(SheetView));

    public object? SpellCards
    {
        get => GetValue(SpellCardsProperty);
        set => SetValue(SpellCardsProperty, value);
    }

    public SheetView()
    {
        InitializeComponent();
    }

    public ICommand? RollCommand
    {
        get => (ICommand?)GetValue(RollCommandProperty);
        set => SetValue(RollCommandProperty, value);
    }

    private void OnPortraitClick(object sender, MouseButtonEventArgs e) => PictureViewer.Open(sender);

    private void OnChooseOwnPortrait(object sender, RoutedEventArgs e)
    {
        if (DataContext is not Core.ViewModels.CharacterSheetViewModel sheet || !sheet.UseOwnPortraitCommand.CanExecute(null))
            return;
        if (ImagePicker.Pick(this, $"Retrato de {sheet.Name}") is { } path)
            sheet.UseOwnPortraitCommand.Execute(path);
    }
}
