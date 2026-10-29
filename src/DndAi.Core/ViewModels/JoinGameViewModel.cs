using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>A character at someone else's table, as the join page offers it.</summary>
public sealed record JoinSeatOption(string Name, string Subtitle, string? TakenBy)
{
    public string Detail => TakenBy is null ? Subtitle : $"{Subtitle} · lo juega {TakenBy}";
}

/// <summary>
/// "Unirse a una partida": paste the host's invite, pick a character and a name, and sit at their table. The DM runs on
/// the host's PC, so this player needs neither Claude nor a campaign.
/// </summary>
public sealed partial class JoinGameViewModel : ObservableObject
{
    private readonly RemoteLobbyConnector _connect;
    private readonly ISettingsStore _settings;
    private readonly Func<NarratorViewModel>? _narrator;
    private readonly Func<AmbienceViewModel>? _ambience;
    private IRemoteLobby? _lobby;
    private string _relay = "";
    private string _code = "";
    private volatile bool _lost;

    private readonly Notes.NotesStore? _notes;

    public JoinGameViewModel(RemoteLobbyConnector connect, ISettingsStore settings, Func<NarratorViewModel>? narrator = null, Notes.NotesStore? notes = null,
        Func<AmbienceViewModel>? ambience = null)
    {
        _ambience = ambience;
        _notes = notes;
        _connect = connect;
        _settings = settings;
        _narrator = narrator;
        var saved = settings.Load();
        _invite = saved.LastInvite;
        _name = saved.PlayerName;
    }

    /// <summary>Raised with the table once the player sat down.</summary>
    public event Action<RemoteTableViewModel>? Joined;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindCommand))]
    private string _invite;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(JoinCommand))]
    private string _name;

    /// <summary>The table's name once it was found.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFound))]
    private string? _tableTitle;

    public bool IsFound => TableTitle is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeats))]
    private IReadOnlyList<JoinSeatOption> _seats = [];

    public bool HasSeats => Seats.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(JoinCommand))]
    private JoinSeatOption? _selectedSeat;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindCommand), nameof(JoinCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _error;

    partial void OnInviteChanged(string value)
    {
        // Another invite is another table.
        if (IsFound)
            _ = ForgetTableAsync();
    }

    private bool CanFind() => !IsBusy && !string.IsNullOrWhiteSpace(Invite);

    /// <summary>Connects to the table in the invite and shows its characters.</summary>
    [RelayCommand(CanExecute = nameof(CanFind))]
    private async Task FindAsync()
    {
        Error = null;
        if (!RelayInvite.TryParse(Invite, _settings.Load().RelayUrl, out var relay, out var code, out var problem))
        {
            Error = problem;
            return;
        }
        IsBusy = true;
        try
        {
            await ForgetTableAsync();
            var lobby = await _connect(relay, code, CancellationToken.None);
            LobbyInfo info;
            try
            {
                info = await lobby.InfoAsync();
            }
            catch
            {
                await lobby.DisposeAsync();
                throw;
            }
            _lobby = lobby;
            _lost = false;
            lobby.Closed += () => _lost = true;
            _relay = relay;
            _code = code;
            Seats = info.Seats.Select(s => new JoinSeatOption(s.Name, s.Subtitle, s.TakenBy)).ToList();
            SelectedSeat = Seats.FirstOrDefault(s => s.TakenBy is null) ?? Seats.FirstOrDefault();
            TableTitle = info.Title;
            if (!info.IsOpen)
                Error = "El anfitrión cerró el lobby.";
        }
        catch (LobbyException ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanJoin() => !IsBusy && IsFound && !string.IsNullOrWhiteSpace(Name) && (!HasSeats || SelectedSeat is not null);

    [RelayCommand(CanExecute = nameof(CanJoin))]
    private async Task JoinAsync()
    {
        if (_lobby is not { } lobby)
            return;
        Error = null;
        IsBusy = true;
        try
        {
            var token = await lobby.JoinAsync(Name.Trim(), _code, SelectedSeat?.Name);
            var state = await lobby.StateAsync(token, null);
            _settings.Save(_settings.Load() with { PlayerName = Name.Trim(), LastInvite = Invite.Trim() });
            var (relay, code) = (_relay, _code);
            var table = new RemoteTableViewModel(lobby, token, state, ct => _connect(relay, code, ct), _narrator?.Invoke(), notes: _notes,
                ambience: _ambience?.Invoke(), sheetZoom: new SheetZoomViewModel(_settings));
            _lobby = null;
            Joined?.Invoke(table);
        }
        catch (LobbyException ex)
        {
            Error = ex.Message;
            // Without a connection, "Buscar la mesa" connects again.
            if (_lost)
                await ForgetTableAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ForgetTableAsync()
    {
        var lobby = _lobby;
        _lobby = null;
        TableTitle = null;
        Seats = [];
        SelectedSeat = null;
        if (lobby is not null)
            await lobby.DisposeAsync();
    }

    /// <summary>Called when the player leaves this page without joining.</summary>
    public Task CloseAsync() => ForgetTableAsync();
}
