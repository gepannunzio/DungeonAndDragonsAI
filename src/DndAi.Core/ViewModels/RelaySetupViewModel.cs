using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>
/// Setting up online play, once: the first start without a room server offers it, and Configuración → Jugar online can run
/// it again. The host pastes a Cloudflare API token and the app publishes the server and saves its address; nobody needs
/// Node or a terminal. Players who only join never need it.
/// </summary>
public sealed partial class RelaySetupViewModel : ObservableObject
{
    private readonly IRelayDeployer _deployer;
    private readonly ISettingsStore _settings;
    private readonly Action _onClose;

    public RelaySetupViewModel(IRelayDeployer deployer, ISettingsStore settings, Action onClose)
    {
        _deployer = deployer;
        _settings = settings;
        _onClose = onClose;
        _relayUrl = settings.Load().RelayUrl is { Length: > 0 } url ? url : null;
    }

    /// <summary>Where the host makes the token.</summary>
    public string TokenPage => CloudflareRelayDeployer.TokenPage;

    /// <summary>The token the host pasted. It is used once and never saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private string _token = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private bool _isWorking;

    /// <summary>What the setup is doing, or what went wrong.</summary>
    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private bool _failed;

    /// <summary>The server's address once it is published (or the one already saved).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDone))]
    private string? _relayUrl;

    public bool IsDone => RelayUrl is not null;

    private bool CanPublish() => !IsWorking && !string.IsNullOrWhiteSpace(Token);

    [RelayCommand(CanExecute = nameof(CanPublish))]
    private async Task PublishAsync()
    {
        IsWorking = true;
        Failed = false;
        Status = "Conectando con Cloudflare...";
        try
        {
            var url = await _deployer.DeployAsync(Token, new InlineProgress(message => Status = message));
            Token = "";
            _settings.Save(_settings.Load() with { RelayUrl = RelayInvite.Normalize(url) ?? url, RelaySetupOffered = true });
            RelayUrl = url;
            Status = "Listo: ya podés abrir una sala online. Cloudflare puede tardar uno o dos minutos en activar la dirección nueva.";
        }
        catch (RelaySetupException ex)
        {
            Failed = true;
            Status = ex.Message;
        }
        finally
        {
            IsWorking = false;
        }
    }

    /// <summary>"Ahora no": not asked again at start; it stays in Configuración → Jugar online.</summary>
    [RelayCommand]
    private void Skip()
    {
        _settings.Save(_settings.Load() with { RelaySetupOffered = true });
        _onClose();
    }

    [RelayCommand]
    private void Close() => _onClose();

    /// <summary>Reports right away, on the caller's thread, so the status follows each step.</summary>
    private sealed class InlineProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
