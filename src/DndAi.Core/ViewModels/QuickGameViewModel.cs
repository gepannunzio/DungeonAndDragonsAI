using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// «Partida rápida»: pick a ready-made hero and a hook, and play a one-shot with Claude as DM right away, without making
/// characters or drafting a plan.
/// </summary>
public sealed partial class QuickGameViewModel : ObservableObject
{
    private readonly CampaignFactory _factory;
    private readonly Func<Campaign, Task> _start;
    private readonly Action _back;

    /// <param name="start">Saves the new campaign and opens it.</param>
    /// <param name="pick">Picks the hook shown first (random by default), given how many there are.</param>
    public QuickGameViewModel(CampaignFactory factory, Func<Campaign, Task> start, Action back, Func<int, int>? pick = null)
    {
        _factory = factory;
        _start = start;
        _back = back;
        _hero = Heroes[0];
        // A different story each time, unless the player picks one (the last hook is the DM's choice).
        _hook = Hooks[(pick ?? Random.Shared.Next)(Hooks.Count - 1)];
    }

    public IReadOnlyList<QuickGame.Hero> Heroes => QuickGame.Heroes;

    public IReadOnlyList<QuickGame.Hook> Hooks => QuickGame.Hooks;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private QuickGame.Hero? _hero;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private QuickGame.Hook? _hook;

    /// <summary>The other three heroes come along, played by the DM (a level 3 one-shot is hard alone).</summary>
    [ObservableProperty]
    private bool _withCompanions = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private bool _isStarting;

    [ObservableProperty]
    private string? _status;

    private bool CanStart() => Hero is not null && Hook is not null && !IsStarting;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        IsStarting = true;
        Status = null;
        try
        {
            await _start(QuickGame.Create(_factory, Hero!, Hook!, WithCompanions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"No pude guardar la partida: {e.Message}";
        }
        finally
        {
            IsStarting = false;
        }
    }

    [RelayCommand]
    private void Back() => _back();
}
