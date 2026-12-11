using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DndAi.App;

/// <summary>
/// The app's small movements, all behind the visual effects setting (<c>EffectsVisibility</c>): a new chat line fades in, a
/// page fades in when the screen changes, a panel unfolds when it appears, the sheet window slides in and a value the DM
/// changes on a sheet glows. Without effects everything simply shows.
/// </summary>
public static class Motion
{
    /// <summary>Whether the player keeps the visual effects on (Configuración → Apariencia).</summary>
    public static bool EffectsOn => Application.Current?.TryFindResource("EffectsVisibility") is not Visibility.Collapsed;

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>A new chat line: it fades in and rises a little the first time it is shown.</summary>
    public static readonly DependencyProperty FadeInProperty = DependencyProperty.RegisterAttached(
        "FadeIn", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFadeIn));

    public static bool GetFadeIn(DependencyObject element) => (bool)element.GetValue(FadeInProperty);

    public static void SetFadeIn(DependencyObject element, bool value) => element.SetValue(FadeInProperty, value);

    private static void OnFadeIn(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
            return;
        if (element.IsLoaded)
            Rise(element);
        else
            element.Loaded += RiseOnce;
    }

    private static void RiseOnce(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= RiseOnce;
        Rise(element);
    }

    /// <summary>Fades the element in from below; does nothing with the effects off.</summary>
    public static void Rise(FrameworkElement element, double distance = 10, double seconds = 0.45)
    {
        if (!EffectsOn)
            return;
        var shift = new TranslateTransform(0, distance);
        element.RenderTransform = shift;
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease });
        var move = new DoubleAnimation(distance, 0, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease };
        // The transform goes when it ends, so the line is laid out like the others.
        move.Completed += (_, _) => element.RenderTransform = Transform.Identity;
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }

    /// <summary>A screen that changes its content (the main page): the new one fades in.</summary>
    public static readonly DependencyProperty FadeOnChangeProperty = DependencyProperty.RegisterAttached(
        "FadeOnChange", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFadeOnChange));

    public static bool GetFadeOnChange(DependencyObject element) => (bool)element.GetValue(FadeOnChangeProperty);

    public static void SetFadeOnChange(DependencyObject element, bool value) => element.SetValue(FadeOnChangeProperty, value);

    private static void OnFadeOnChange(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContentControl control || e.NewValue is not true)
            return;
        DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl))
            .AddValueChanged(control, (_, _) =>
            {
                if (!EffectsOn)
                    return;
                control.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3)) { EasingFunction = Ease });
            });
    }

    /// <summary>An element that fades in each time it becomes visible again (the home page, when a campaign is closed).</summary>
    public static readonly DependencyProperty FadeWhenShownProperty = DependencyProperty.RegisterAttached(
        "FadeWhenShown", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFadeWhenShown));

    public static bool GetFadeWhenShown(DependencyObject element) => (bool)element.GetValue(FadeWhenShownProperty);

    public static void SetFadeWhenShown(DependencyObject element, bool value) => element.SetValue(FadeWhenShownProperty, value);

    private static void OnFadeWhenShown(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
            return;
        element.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true && EffectsOn)
                element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.35)) { EasingFunction = Ease });
        };
    }

    /// <summary>A panel that unfolds from its top edge each time it becomes visible (the board, a letter).</summary>
    public static readonly DependencyProperty UnfoldProperty = DependencyProperty.RegisterAttached(
        "Unfold", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnUnfold));

    public static bool GetUnfold(DependencyObject element) => (bool)element.GetValue(UnfoldProperty);

    public static void SetUnfold(DependencyObject element, bool value) => element.SetValue(UnfoldProperty, value);

    private static void OnUnfold(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
            return;
        element.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true)
                Unfold(element);
        };
        if (element.IsVisible)
            element.Loaded += UnfoldOnce;
    }

    private static void UnfoldOnce(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= UnfoldOnce;
        Unfold(element);
    }

    /// <summary>Opens the element like a folded paper, from its top edge; does nothing with the effects off.</summary>
    public static void Unfold(FrameworkElement element, double seconds = 0.5)
    {
        if (!EffectsOn)
            return;
        var scale = new ScaleTransform(1, 0.04);
        element.RenderTransformOrigin = new Point(0.5, 0);
        element.RenderTransform = scale;
        var open = new DoubleAnimation(0.04, 1, TimeSpan.FromSeconds(seconds)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 } };
        open.Completed += (_, _) => element.RenderTransform = Transform.Identity;
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, open);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(seconds * 0.6)));
    }

    /// <summary>
    /// A value the DM changes on a sheet: bind it here (<c>app:Motion.Flash="{Binding HitPoints}"</c>) and, when it changes on
    /// a sheet already shown, the text is written again with a gold wash that fades in a few seconds. Opening a sheet,
    /// switching to another one or a value that stays the same never glows.
    /// </summary>
    public static readonly DependencyProperty FlashProperty = DependencyProperty.RegisterAttached(
        "Flash", typeof(object), typeof(Motion), new PropertyMetadata(null, OnFlash));

    public static object? GetFlash(DependencyObject element) => element.GetValue(FlashProperty);

    public static void SetFlash(DependencyObject element, object? value) => element.SetValue(FlashProperty, value);

    /// <summary>The sheet the flashing value last came from, so a value that changes because the sheet did stays quiet.</summary>
    private static readonly DependencyProperty FlashSourceProperty = DependencyProperty.RegisterAttached(
        "FlashSource", typeof(object), typeof(Motion), new PropertyMetadata(null));

    private static void OnFlash(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;
        var source = element.DataContext;
        var same = source is not null && ReferenceEquals(element.GetValue(FlashSourceProperty), source);
        element.SetValue(FlashSourceProperty, source);
        if (same && element.IsLoaded && e.OldValue is not null && !Equals(e.OldValue, e.NewValue))
            Glow(element);
    }

    /// <summary>The text comes back in with a gold wash that fades; does nothing with the effects off.</summary>
    public static void Glow(FrameworkElement element, double seconds = 3.2)
    {
        if (!EffectsOn)
            return;
        var color = Application.Current?.TryFindResource("ChangeGlowColor") is Color c ? c : Color.FromArgb(0x99, 0xE8, 0xB8, 0x4A);
        var wash = new SolidColorBrush(color);
        switch (element)
        {
            case TextBlock text:
                text.Background = wash;
                break;
            case Border border:
                border.Background = wash;
                break;
            case Panel panel:
                panel.Background = wash;
                break;
            default:
                return;
        }
        var fade = new ColorAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds) };
        fade.KeyFrames.Add(new LinearColorKeyFrame(color, KeyTime.FromPercent(0.35)));
        fade.KeyFrames.Add(new EasingColorKeyFrame(Color.FromArgb(0, color.R, color.G, color.B), KeyTime.FromPercent(1)) { EasingFunction = Ease });
        fade.Completed += (_, _) => element.ClearValue(element switch
        {
            TextBlock => TextBlock.BackgroundProperty,
            Border => Border.BackgroundProperty,
            _ => Panel.BackgroundProperty,
        });
        wash.BeginAnimation(SolidColorBrush.ColorProperty, fade);
        // Written again: the new number fades in over the old one's place.
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromSeconds(0.45)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Slides the element in from the right (the sheet window's page); does nothing with the effects off.</summary>
    public static void SlideIn(FrameworkElement element, double distance = 36, double seconds = 0.35)
    {
        if (!EffectsOn)
            return;
        var shift = new TranslateTransform(distance, 0);
        element.RenderTransform = shift;
        var move = new DoubleAnimation(distance, 0, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease };
        move.Completed += (_, _) => element.RenderTransform = Transform.Identity;
        shift.BeginAnimation(TranslateTransform.XProperty, move);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease });
    }
}
