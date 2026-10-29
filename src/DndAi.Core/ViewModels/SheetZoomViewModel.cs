using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>
/// How big the full sheet is drawn: 100% fits the window's width, more makes it bigger (and scrolls sideways), less leaves
/// room around it. Shared by the sheet, the story and the notes pages, and remembered between sessions.
/// </summary>
public sealed partial class SheetZoomViewModel : ObservableObject
{
    public const double Min = 0.5;
    public const double Max = 2.5;
    public const double Step = 0.1;

    private readonly ISettingsStore? _settings;

    public SheetZoomViewModel(ISettingsStore? settings = null)
    {
        _settings = settings;
        _level = Clamp(settings?.Load().SheetZoom ?? 1.0);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand), nameof(ResetCommand))]
    private double _level;

    /// <summary>"120%".</summary>
    public string Percent => $"{Level * 100:0}%";

    partial void OnLevelChanged(double value)
    {
        var clamped = Clamp(value);
        if (clamped != value)
        {
            Level = clamped;
            return;
        }
        if (_settings?.Load() is { } saved && saved.SheetZoom != value)
            _settings.Save(saved with { SheetZoom = value });
    }

    private bool CanZoomIn() => Level < Max;

    private bool CanZoomOut() => Level > Min;

    private bool CanReset() => Level != 1.0;

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => Level = Clamp(Level + Step);

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => Level = Clamp(Level - Step);

    [RelayCommand(CanExecute = nameof(CanReset))]
    private void Reset() => Level = 1.0;

    /// <summary>Ctrl + mouse wheel: one notch up zooms in one step, down zooms out.</summary>
    public void Wheel(int delta)
    {
        if (delta > 0)
            ZoomIn();
        else if (delta < 0)
            ZoomOut();
    }

    /// <summary>Rounded to the step, so repeated steps never drift (0.30000000000000004).</summary>
    private static double Clamp(double level) =>
        double.IsFinite(level) ? Math.Round(Math.Round(Math.Clamp(level, Min, Max) / Step) * Step, 2) : 1.0;
}
