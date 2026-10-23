using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Dm;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _store;
    private readonly ApiKeyProvider _keys;
    private readonly Action _onClose;

    public SettingsViewModel(ISettingsStore store, ApiKeyProvider keys, Action onClose)
    {
        _store = store;
        _keys = keys;
        _onClose = onClose;
        _model = _store.Load().Model;
        HasApiKey = _keys.GetApiKey() is not null;
    }

    public IReadOnlyList<Option<string>> ModelOptions { get; } =
    [
        new("claude-opus-5-5", "Claude Opus 5.5 (mejor narración)"),
        new("claude-sonnet-5-5", "Claude Sonnet 5.5 (más barato)"),
        new("claude-haiku-5-5", "Claude Haiku 5.5 (el más barato)"),
    ];

    /// <summary>A new key typed by the player. Empty keeps the saved one.</summary>
    [ObservableProperty]
    private string _apiKey = "";

    [ObservableProperty]
    private string _model;

    [ObservableProperty]
    private bool _hasApiKey;

    [ObservableProperty]
    private string? _status;

    [RelayCommand]
    private void Save()
    {
        if (!string.IsNullOrWhiteSpace(ApiKey))
        {
            if (!ApiKey.Trim().StartsWith("sk-ant-", StringComparison.Ordinal))
            {
                Status = "Esa no parece una API key de Anthropic (empiezan con \"sk-ant-\").";
                return;
            }
            _keys.SetApiKey(ApiKey);
            ApiKey = "";
        }
        _store.Save(_store.Load() with { Model = Model });
        HasApiKey = _keys.GetApiKey() is not null;
        Status = "Guardado.";
        _onClose();
    }

    [RelayCommand]
    private void ForgetApiKey()
    {
        _keys.SetApiKey(null);
        HasApiKey = _keys.GetApiKey() is not null;
        Status = HasApiKey ? "Se borró la key guardada; se usa la variable ANTHROPIC_API_KEY." : "Se borró la API key.";
    }

    [RelayCommand]
    private void Cancel() => _onClose();
}
