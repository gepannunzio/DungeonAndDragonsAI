using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DndAi.App.Views;

public partial class MiniSheetView : UserControl
{
    /// <summary>Runs a <see cref="Core.ViewModels.SheetRoll"/> when a number on the sheet is clicked. Without it the sheet is read-only.</summary>
    public static readonly DependencyProperty RollCommandProperty =
        DependencyProperty.Register(nameof(RollCommand), typeof(ICommand), typeof(MiniSheetView));

    public MiniSheetView()
    {
        InitializeComponent();
    }

    public ICommand? RollCommand
    {
        get => (ICommand?)GetValue(RollCommandProperty);
        set => SetValue(RollCommandProperty, value);
    }

    private void OnPortraitClick(object sender, MouseButtonEventArgs e) => PictureViewer.Open(sender);
}
