using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class SheetPagesView : UserControl
{
    /// <summary>The character whose sheet and story are shown (a <see cref="CharacterSheetViewModel"/>).</summary>
    public static readonly DependencyProperty SheetProperty =
        DependencyProperty.Register(nameof(Sheet), typeof(object), typeof(SheetPagesView), new PropertyMetadata(null, OnSheetChanged));

    /// <summary>Another character's sheet with no changes yet hides the «Cambios» tab: back to the sheet if it was open.</summary>
    private static void OnSheetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SheetPagesView { ChangesTab.IsChecked: true } view && e.NewValue is not CharacterSheetViewModel { HasHistory: true })
            view.SheetTab.IsChecked = true;
    }

    /// <summary>The player's notes for this campaign (a <see cref="Core.Notes.NotesViewModel"/>).</summary>
    public static readonly DependencyProperty NotesProperty =
        DependencyProperty.Register(nameof(Notes), typeof(object), typeof(SheetPagesView));

    /// <summary>Runs a <see cref="SheetRoll"/> when a number on the sheet is clicked.</summary>
    public static readonly DependencyProperty RollCommandProperty =
        DependencyProperty.Register(nameof(RollCommand), typeof(ICommand), typeof(SheetPagesView));

    /// <summary>The editor of the sheet in play (a <see cref="SheetEditorViewModel"/>), at a table a person runs.</summary>
    public static readonly DependencyProperty EditorProperty =
        DependencyProperty.Register(nameof(Editor), typeof(object), typeof(SheetPagesView));

    public object? Editor
    {
        get => GetValue(EditorProperty);
        set => SetValue(EditorProperty, value);
    }

    /// <summary>The spells' cards (a <see cref="SpellCardsViewModel"/>): a click on a spell opens its card over the sheet.</summary>
    public static readonly DependencyProperty SpellCardsProperty =
        DependencyProperty.Register(nameof(SpellCards), typeof(object), typeof(SheetPagesView));

    public object? SpellCards
    {
        get => GetValue(SpellCardsProperty);
        set => SetValue(SpellCardsProperty, value);
    }

    public static readonly DependencyProperty ZoomProperty =
        DependencyProperty.Register(nameof(Zoom), typeof(SheetZoomViewModel), typeof(SheetPagesView));

    public SheetPagesView()
    {
        InitializeComponent();
    }

    public object? Sheet
    {
        get => GetValue(SheetProperty);
        set => SetValue(SheetProperty, value);
    }

    public object? Notes
    {
        get => GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    public ICommand? RollCommand
    {
        get => (ICommand?)GetValue(RollCommandProperty);
        set => SetValue(RollCommandProperty, value);
    }

    public SheetZoomViewModel? Zoom
    {
        get => (SheetZoomViewModel?)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>Ctrl + mouse wheel zooms the page instead of scrolling it.</summary>
    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Zoom is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;
        Zoom.Wheel(e.Delta);
        e.Handled = true;
    }

    /// <summary>A click on the shade around a spell's card closes it.</summary>
    private void OnSpellShadeDown(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, sender) || SpellCards is not SpellCardsViewModel cards)
            return;
        cards.CloseCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>Ctrl + «+», «−» and «0», as in a browser; Esc closes a spell's card.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SpellCards is SpellCardsViewModel { HasCard: true } cards)
        {
            cards.CloseCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (Zoom is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;
        var command = e.Key switch
        {
            Key.OemPlus or Key.Add => Zoom.ZoomInCommand,
            Key.OemMinus or Key.Subtract => Zoom.ZoomOutCommand,
            Key.D0 or Key.NumPad0 => Zoom.ResetCommand,
            _ => null,
        };
        if (command is null)
            return;
        if (command.CanExecute(null))
            command.Execute(null);
        e.Handled = true;
    }
}
