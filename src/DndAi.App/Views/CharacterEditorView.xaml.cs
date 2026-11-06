using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DndAi.App.Views;

/// <summary>
/// One character's creation sheet. The page around it says what the button on the last step does: the next character on
/// the host's new campaign, or sending the character to the host from a joined table.
/// </summary>
public partial class CharacterEditorView : UserControl
{
    public static readonly DependencyProperty FinishCommandProperty =
        DependencyProperty.Register(nameof(FinishCommand), typeof(ICommand), typeof(CharacterEditorView));

    public static readonly DependencyProperty FinishLabelProperty =
        DependencyProperty.Register(nameof(FinishLabel), typeof(string), typeof(CharacterEditorView), new PropertyMetadata(""));

    public static readonly DependencyProperty FinishVisibleProperty =
        DependencyProperty.Register(nameof(FinishVisible), typeof(bool), typeof(CharacterEditorView), new PropertyMetadata(false));

    public static readonly DependencyProperty ReviewHintProperty =
        DependencyProperty.Register(nameof(ReviewHint), typeof(string), typeof(CharacterEditorView), new PropertyMetadata(""));

    public CharacterEditorView()
    {
        InitializeComponent();
    }

    private void OnChoosePortrait(object sender, RoutedEventArgs e)
    {
        if (DataContext is Core.ViewModels.CharacterEditorViewModel editor && ImagePicker.Pick(this, "Retrato del personaje") is { } path)
            editor.ChoosePortraitCommand.Execute(path);
    }

    /// <summary>The button on the last step.</summary>
    public ICommand? FinishCommand
    {
        get => (ICommand?)GetValue(FinishCommandProperty);
        set => SetValue(FinishCommandProperty, value);
    }

    public string FinishLabel
    {
        get => (string)GetValue(FinishLabelProperty);
        set => SetValue(FinishLabelProperty, value);
    }

    public bool FinishVisible
    {
        get => (bool)GetValue(FinishVisibleProperty);
        set => SetValue(FinishVisibleProperty, value);
    }

    /// <summary>The line under the review step: what to do once the sheet looks right.</summary>
    public string ReviewHint
    {
        get => (string)GetValue(ReviewHintProperty);
        set => SetValue(ReviewHintProperty, value);
    }
}
