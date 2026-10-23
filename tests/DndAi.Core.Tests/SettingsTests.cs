using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "dndai-settings-" + Guid.NewGuid() + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Api_key_is_stored_encrypted_and_read_back()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);

        keys.SetApiKey(" sk-ant-123 ");

        Assert.Equal("enc:321-tna-ks", store.Current.ProtectedApiKey);
        Assert.Equal("sk-ant-123", keys.GetApiKey());
    }

    [Fact]
    public void Environment_variable_is_the_fallback()
    {
        var keys = new ApiKeyProvider(new InMemorySettingsStore(), new ReverseProtector(), () => "sk-ant-env");

        Assert.Equal("sk-ant-env", keys.GetApiKey());
    }

    [Fact]
    public void Unreadable_saved_key_falls_back_to_environment()
    {
        var store = new InMemorySettingsStore { Current = new AppSettings { ProtectedApiKey = "garbage" } };
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);

        Assert.Null(keys.GetApiKey());
    }

    [Fact]
    public void Json_settings_store_round_trips_and_tolerates_corruption()
    {
        var store = new JsonSettingsStore(_path);
        Assert.Equal(new AppSettings(), store.Load());

        store.Save(new AppSettings { ProtectedApiKey = "x", Model = "claude-sonnet-5-5" });
        Assert.Equal("claude-sonnet-5-5", store.Load().Model);

        File.WriteAllText(_path, "{oops");
        Assert.Equal(new AppSettings(), store.Load());
    }

    [Fact]
    public void Settings_view_model_saves_key_and_model()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var closed = false;
        var vm = new SettingsViewModel(store, keys, () => closed = true, _ => null) { ApiKey = "sk-ant-abc", Model = "claude-haiku-5-5" };

        vm.SaveCommand.Execute(null);

        Assert.True(closed);
        Assert.True(vm.HasApiKey);
        Assert.Equal("", vm.ApiKey);
        Assert.Equal("sk-ant-abc", keys.GetApiKey());
        Assert.Equal("claude-haiku-5-5", store.Current.Model);
    }

    [Fact]
    public void Settings_view_model_rejects_something_that_is_not_a_key()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var closed = false;
        var vm = new SettingsViewModel(store, keys, () => closed = true, _ => null) { ApiKey = "hola" };

        vm.SaveCommand.Execute(null);

        Assert.False(closed);
        Assert.Null(keys.GetApiKey());
        Assert.NotNull(vm.Status);
    }

    [Fact]
    public void Settings_view_model_saves_engine_and_claude_path()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var vm = new SettingsViewModel(store, keys, () => { }, path => path == @"D:\tools\claude.exe" ? path : null);
        Assert.True(vm.UsesClaudeCode);
        Assert.False(vm.ClaudeFound);

        vm.ClaudeExecutablePath = @"D:\tools\claude.exe";
        Assert.True(vm.ClaudeFound);
        Assert.Contains(@"D:\tools\claude.exe", vm.ClaudeStatus);

        vm.Engine = vm.EngineOptions.Single(o => o.Value == Dm.DmEngine.Api);
        Assert.True(vm.UsesApi);
        vm.SaveCommand.Execute(null);

        Assert.Equal(Dm.DmEngine.Api, store.Current.Engine);
        Assert.Equal(@"D:\tools\claude.exe", store.Current.ClaudeExecutablePath);
    }

    [Fact]
    public void New_installs_default_to_claude_code()
    {
        Assert.Equal(Dm.DmEngine.ClaudeCode, new AppSettings().Engine);
    }

    [Fact]
    public void Forget_api_key_removes_it()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        keys.SetApiKey("sk-ant-abc");
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null);

        vm.ForgetApiKeyCommand.Execute(null);

        Assert.False(vm.HasApiKey);
        Assert.Null(keys.GetApiKey());
    }
}
