using System.Windows;

namespace DndAi.App.Views;

public partial class SheetWindow : Window
{
    public SheetWindow(object viewModel, DataTemplate template, string title)
    {
        InitializeComponent();
        Title = title;
        Panel.ContentTemplate = template;
        Panel.Content = viewModel;
        // The sheet slides in like a page put on the desk.
        Loaded += (_, _) => Motion.SlideIn(Panel);
    }
}
