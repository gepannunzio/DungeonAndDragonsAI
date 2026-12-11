using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Combat;
using DndAi.Core.Look;

namespace DndAi.Core.ViewModels;

// The place's light and weather over the board (BoardState.Light and Weather): the dark laid over the terrain, with the pools
// of the party's torches, and the rain, snow, mist, sand or embers in the air over everything. Only how the board looks.
public sealed partial class CombatBoardViewModel
{
    /// <summary>The board's dark at dusk, at night or in darkness, laid over the terrain under the tokens; null in daylight.</summary>
    [ObservableProperty]
    private LightMap? _darkness;

    // What the dark was drawn for: the same light, walls and torches draw the same, so it is not drawn again.
    private string? _lightKey;

    /// <summary>What falls or blows over the board, drawn over everything on it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWeather), nameof(IsStorm))]
    private BoardWeather _weather;

    public bool HasWeather => Weather != BoardWeather.None;

    /// <summary>Lightning flashes over the board now and then.</summary>
    public bool IsStorm => Weather == BoardWeather.Storm;

    /// <summary>"Noche · Lluvia" beside the round; null in daylight with nothing in the air.</summary>
    public string? AtmosphereText => State is { } state ? BoardAtmosphere.Describe(state.Light, state.Weather) : null;

    private void RefreshAtmosphere(BoardState? state)
    {
        var key = state is null ? null : LightMap.KeyOf(state);
        if (key != _lightKey)
        {
            _lightKey = key;
            Darkness = state is null ? null : LightMap.For(state);
        }
        Weather = state?.Weather ?? BoardWeather.None;
        OnPropertyChanged(nameof(AtmosphereText));
    }
}
