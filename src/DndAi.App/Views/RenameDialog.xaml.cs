using System.Windows;

namespace DndAi.App.Views;

public partial class RenameDialog : Window
{
    public RenameDialog(string name)
    {
        InitializeComponent();
        NameBox.Text = name;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>What the player typed; the main view model checks and cleans it.</summary>
    public string NewName => NameBox.Text;

    private void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
}
