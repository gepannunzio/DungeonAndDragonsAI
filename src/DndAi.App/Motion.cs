using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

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

    // --- The board's tokens after a live change ---------------------------------------------------------------------------

    /// <summary>
    /// A board token as a change made now leaves it: it slides over from its old square, pops in when it just came onto the
    /// board, shakes when it is hurt and sinks when it falls. Bind it to the token (<c>app:Motion.Token="{Binding}"</c>); the
    /// board makes new tokens on every change, so each movement runs once.
    /// </summary>
    public static readonly DependencyProperty TokenProperty = DependencyProperty.RegisterAttached(
        "Token", typeof(DndAi.Core.ViewModels.BoardTokenViewModel), typeof(Motion), new PropertyMetadata(null, OnToken));

    public static DndAi.Core.ViewModels.BoardTokenViewModel? GetToken(DependencyObject element) =>
        (DndAi.Core.ViewModels.BoardTokenViewModel?)element.GetValue(TokenProperty);

    public static void SetToken(DependencyObject element, DndAi.Core.ViewModels.BoardTokenViewModel? value) => element.SetValue(TokenProperty, value);

    private static void OnToken(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not DndAi.Core.ViewModels.BoardTokenViewModel token)
            return;
        if (!token.Slides && !token.Appears && token.Pulse == DndAi.Core.ViewModels.TokenPulse.None)
            return;
        if (element.IsLoaded)
            MoveToken(element, token);
        else
            element.Loaded += TokenLoaded;
    }

    private static void TokenLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= TokenLoaded;
        if (GetToken(element) is { } token)
            MoveToken(element, token);
    }

    private static void MoveToken(FrameworkElement element, DndAi.Core.ViewModels.BoardTokenViewModel token)
    {
        if (!EffectsOn)
            return;
        if (token.Slides)
        {
            // Faster for a step, a little slower for a long way, never a crawl.
            var distance = Math.Sqrt(token.SlideX * token.SlideX + token.SlideY * token.SlideY);
            var seconds = Math.Clamp(0.2 + distance / 800, 0.25, 0.6);
            var shift = new TranslateTransform(token.SlideX, token.SlideY);
            element.RenderTransform = shift;
            var x = new DoubleAnimation(token.SlideX, 0, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease };
            var y = new DoubleAnimation(token.SlideY, 0, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease };
            // The transform goes when it ends, unless a drag already took it over.
            y.Completed += (_, _) =>
            {
                if (ReferenceEquals(element.RenderTransform, shift))
                    element.RenderTransform = Transform.Identity;
            };
            shift.BeginAnimation(TranslateTransform.XProperty, x);
            shift.BeginAnimation(TranslateTransform.YProperty, y);
        }
        else if (token.Appears)
        {
            var scale = new ScaleTransform(0.5, 0.5, element.ActualWidth / 2, element.ActualHeight / 2);
            element.RenderTransform = scale;
            var grow = new DoubleAnimation(0.5, 1, TimeSpan.FromSeconds(0.35)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } };
            grow.Completed += (_, _) =>
            {
                if (ReferenceEquals(element.RenderTransform, scale))
                    element.RenderTransform = Transform.Identity;
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, element.Opacity, TimeSpan.FromSeconds(0.3)) { FillBehavior = FillBehavior.Stop });
        }
        else if (token.Pulse == DndAi.Core.ViewModels.TokenPulse.Hurt)
        {
            // A blow: it shakes on its square.
            var shake = new TranslateTransform();
            element.RenderTransform = shake;
            var jolt = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.36) };
            foreach (var (offset, at) in new[] { (-4.0, 0.12), (4.0, 0.3), (-3.0, 0.5), (2.0, 0.7), (0.0, 1.0) })
                jolt.KeyFrames.Add(new LinearDoubleKeyFrame(offset, KeyTime.FromPercent(at)));
            jolt.Completed += (_, _) =>
            {
                if (ReferenceEquals(element.RenderTransform, shake))
                    element.RenderTransform = Transform.Identity;
            };
            shake.BeginAnimation(TranslateTransform.XProperty, jolt);
        }
        // A fall: it stays up a moment and then fades to where a fallen token stays, instead of all at once.
        if (token.JustFell)
        {
            var sink = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.15), FillBehavior = FillBehavior.Stop };
            sink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0)));
            sink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.25)));
            sink.KeyFrames.Add(new EasingDoubleKeyFrame(element.Opacity, KeyTime.FromPercent(1)) { EasingFunction = Ease });
            element.BeginAnimation(UIElement.OpacityProperty, sink);
        }
    }

    /// <summary>
    /// The flash over a token after a live change (bind it to <c>Pulse</c>): red for a blow or a fall, green-gold for hit points
    /// back. The element starts invisible and is only seen while it fades.
    /// </summary>
    public static readonly DependencyProperty PulseProperty = DependencyProperty.RegisterAttached(
        "Pulse", typeof(DndAi.Core.ViewModels.TokenPulse), typeof(Motion), new PropertyMetadata(DndAi.Core.ViewModels.TokenPulse.None, OnPulse));

    public static DndAi.Core.ViewModels.TokenPulse GetPulse(DependencyObject element) => (DndAi.Core.ViewModels.TokenPulse)element.GetValue(PulseProperty);

    public static void SetPulse(DependencyObject element, DndAi.Core.ViewModels.TokenPulse value) => element.SetValue(PulseProperty, value);

    private static void OnPulse(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Shape shape || e.NewValue is not DndAi.Core.ViewModels.TokenPulse pulse || pulse == DndAi.Core.ViewModels.TokenPulse.None)
            return;
        if (shape.IsLoaded)
            Pulse(shape, pulse);
        else
            shape.Loaded += PulseLoaded;
    }

    private static void PulseLoaded(object sender, RoutedEventArgs e)
    {
        var shape = (Shape)sender;
        shape.Loaded -= PulseLoaded;
        Pulse(shape, GetPulse(shape));
    }

    private static void Pulse(Shape shape, DndAi.Core.ViewModels.TokenPulse pulse)
    {
        if (!EffectsOn || pulse == DndAi.Core.ViewModels.TokenPulse.None)
            return;
        var key = pulse == DndAi.Core.ViewModels.TokenPulse.Heal ? "HealBrush" : "DamageBrush";
        shape.Fill = Application.Current?.TryFindResource(key) as Brush ?? Brushes.DarkRed;
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(pulse == DndAi.Core.ViewModels.TokenPulse.Heal ? 0.9 : 0.6) };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.7, KeyTime.FromPercent(0.15)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1)) { EasingFunction = Ease });
        shape.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>
    /// A number that rises over a token and fades (bind it to the text, like <c>HitPointsChangeText</c>): shown only while it
    /// moves, and not at all with the effects off.
    /// </summary>
    public static readonly DependencyProperty FloatUpProperty = DependencyProperty.RegisterAttached(
        "FloatUp", typeof(string), typeof(Motion), new PropertyMetadata(null, OnFloatUp));

    public static string? GetFloatUp(DependencyObject element) => (string?)element.GetValue(FloatUpProperty);

    public static void SetFloatUp(DependencyObject element, string? value) => element.SetValue(FloatUpProperty, value);

    private static void OnFloatUp(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not string { Length: > 0 })
            return;
        if (element.IsLoaded)
            FloatUp(element);
        else
            element.Loaded += FloatUpLoaded;
    }

    private static void FloatUpLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= FloatUpLoaded;
        FloatUp(element);
    }

    private static void FloatUp(FrameworkElement element)
    {
        if (!EffectsOn || GetFloatUp(element) is not { Length: > 0 })
            return;
        element.Visibility = Visibility.Visible;
        var rise = new TranslateTransform();
        element.RenderTransform = rise;
        rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, -26, TimeSpan.FromSeconds(1.6)) { EasingFunction = Ease });
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.6) };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.1)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.6)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        fade.Completed += (_, _) => element.Visibility = Visibility.Collapsed;
        element.BeginAnimation(UIElement.OpacityProperty, fade);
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
