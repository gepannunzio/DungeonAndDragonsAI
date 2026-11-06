using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace DndAi.App.Views;

/// <summary>A faint button that opens a popup with the rules Claude cited (which rule, why, and from which book and page).</summary>
public partial class RuleReferencesButton : UserControl
{
    public static readonly DependencyProperty ReferencesProperty =
        DependencyProperty.Register(nameof(References), typeof(IEnumerable), typeof(RuleReferencesButton), new PropertyMetadata(null, OnReferencesChanged));

    public IEnumerable? References
    {
        get => (IEnumerable?)GetValue(ReferencesProperty);
        set => SetValue(ReferencesProperty, value);
    }

    // The popup closes on the click outside it, which may be this very button: don't open it again on that click.
    private DateTime _closedAt;

    public RuleReferencesButton()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
    }

    private static void OnReferencesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var button = (RuleReferencesButton)d;
        var count = (e.NewValue as IEnumerable)?.Cast<object>().Count() ?? 0;
        button.CountText.Text = count > 1 ? count.ToString() : "";
        button.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (button.Visibility != Visibility.Visible)
            button.RulesPopup.IsOpen = false;
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        if (DateTime.UtcNow - _closedAt < TimeSpan.FromMilliseconds(250))
            return;
        RulesPopup.IsOpen = !RulesPopup.IsOpen;
    }

    private void OnClosed(object? sender, EventArgs e) => _closedAt = DateTime.UtcNow;
}
