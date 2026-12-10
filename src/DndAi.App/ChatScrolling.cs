using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace DndAi.App;

/// <summary>
/// Scrolling a transcript: <c>Focus</c> on an ItemsControl brings the message it names into view (a search result), and
/// <c>Follow</c> on a ScrollViewer keeps it at the bottom while the value grows (the DM's reply being written), unless the
/// player scrolled up to read.
/// </summary>
public static class ChatScrolling
{
    public static readonly DependencyProperty FocusProperty = DependencyProperty.RegisterAttached(
        "Focus", typeof(object), typeof(ChatScrolling), new PropertyMetadata(null, OnFocusChanged));

    public static object? GetFocus(DependencyObject element) => element.GetValue(FocusProperty);

    public static void SetFocus(DependencyObject element, object? value) => element.SetValue(FocusProperty, value);

    public static readonly DependencyProperty FollowProperty = DependencyProperty.RegisterAttached(
        "Follow", typeof(object), typeof(ChatScrolling), new PropertyMetadata(null, OnFollowChanged));

    public static object? GetFollow(DependencyObject element) => element.GetValue(FollowProperty);

    public static void SetFollow(DependencyObject element, object? value) => element.SetValue(FollowProperty, value);

    /// <summary>
    /// On a «Ver anteriores» button: the older messages come in above without moving what the player was reading. The value is
    /// the transcript's ScrollViewer.
    /// </summary>
    public static readonly DependencyProperty KeepPlaceProperty = DependencyProperty.RegisterAttached(
        "KeepPlace", typeof(ScrollViewer), typeof(ChatScrolling), new PropertyMetadata(null, OnKeepPlaceChanged));

    public static ScrollViewer? GetKeepPlace(DependencyObject element) => (ScrollViewer?)element.GetValue(KeepPlaceProperty);

    public static void SetKeepPlace(DependencyObject element, ScrollViewer? value) => element.SetValue(KeepPlaceProperty, value);

    private static void OnKeepPlaceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase button)
            return;
        // Click comes before the button's command, which brings the older messages in.
        button.Click -= OnKeepPlaceClick;
        if (e.NewValue is ScrollViewer)
            button.Click += OnKeepPlaceClick;
    }

    private static void OnKeepPlaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ButtonBase button || GetKeepPlace(button) is not { } scroller)
            return;
        var fromBottom = scroller.ExtentHeight - scroller.VerticalOffset;
        scroller.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => scroller.ScrollToVerticalOffset(scroller.ExtentHeight - fromBottom));
    }

    /// <summary>How close to the bottom counts as "at the bottom", in pixels.</summary>
    private const double Near = 80;

    private static void OnFocusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list || e.NewValue is not { } item)
            return;
        // The message may have just come into the list: wait for its container.
        list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (list.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement container)
                container.BringIntoView();
        });
    }

    private static void OnFollowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer scroller)
            return;
        var atBottom = scroller.VerticalOffset >= scroller.ScrollableHeight - Near;
        if (atBottom)
            scroller.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, scroller.ScrollToEnd);
    }
}
