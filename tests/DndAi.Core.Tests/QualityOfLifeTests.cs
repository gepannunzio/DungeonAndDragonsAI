using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class QualityOfLifeTests
{
    private static MainViewModel NewMain(InMemoryCampaignStore store, InMemorySettingsStore settings) =>
        new(store, new CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under("srd")), settings, new ApiKeyProvider(settings, new ReverseProtector(), () => null),
            new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude");

    [Fact]
    public async Task A_campaign_gets_a_new_name_from_the_list_and_keeps_its_conversation()
    {
        var store = new InMemoryCampaignStore();
        var campaign = TestData.NewCampaign("Una");
        campaign.Transcript.Add(Conversation.StoredMessage.UserText("hola"));
        await store.SaveAsync(campaign);
        var main = NewMain(store, new InMemorySettingsStore());
        await main.RefreshAsync();

        Assert.Equal("La campaña necesita un nombre.", await main.RenameCampaignAsync(main.Campaigns[0], "   "));
        Assert.StartsWith("El nombre puede tener hasta", await main.RenameCampaignAsync(main.Campaigns[0], new string('a', 81)));
        Assert.Null(await main.RenameCampaignAsync(main.Campaigns[0], "  La   cripta  "));

        Assert.Equal("La cripta", Assert.Single(main.Campaigns).Name);
        var saved = (await store.LoadAsync(campaign.Id))!;
        Assert.Equal("La cripta", saved.Settings.Name);
        Assert.Equal(campaign.SystemPrompt, saved.SystemPrompt);
        Assert.Single(saved.Transcript);
    }

    [Fact]
    public async Task Renaming_the_open_campaign_changes_the_chat_title_so_its_next_save_keeps_the_name()
    {
        var store = new InMemoryCampaignStore();
        var campaign = TestData.NewCampaign("Una");
        campaign.Transcript.Add(Conversation.StoredMessage.UserText("hola"));
        await store.SaveAsync(campaign);
        var main = NewMain(store, new InMemorySettingsStore());
        await main.RefreshAsync();
        await main.OpenCampaignCommand.ExecuteAsync(main.Campaigns[0]);
        var chat = Assert.IsType<ChatViewModel>(main.CurrentPage);
        var titles = new List<string?>();
        chat.PropertyChanged += (_, e) => titles.Add(e.PropertyName);

        Assert.Null(await main.RenameCampaignAsync(main.Campaigns[0], "Otra"));

        Assert.Equal("Otra", chat.Title);
        Assert.Contains(nameof(ChatViewModel.Title), titles);
        Assert.Equal("Otra", chat.Campaign.Settings.Name);
        Assert.Equal("Otra", (await store.LoadAsync(campaign.Id))!.Settings.Name);
    }

    [Fact]
    public void The_sheet_zoom_steps_stays_in_range_and_is_remembered()
    {
        var settings = new InMemorySettingsStore();
        var zoom = new SheetZoomViewModel(settings);
        Assert.Equal(1.0, zoom.Level);
        Assert.Equal("100%", zoom.Percent);
        Assert.False(zoom.ResetCommand.CanExecute(null));

        zoom.Wheel(120);
        zoom.ZoomInCommand.Execute(null);
        Assert.Equal(1.2, zoom.Level);
        Assert.Equal("120%", zoom.Percent);
        Assert.Equal(1.2, settings.Current.SheetZoom);
        Assert.Equal(1.2, new SheetZoomViewModel(settings).Level);

        for (var i = 0; i < 40; i++)
            zoom.Wheel(-120);
        Assert.Equal(SheetZoomViewModel.Min, zoom.Level);
        Assert.False(zoom.ZoomOutCommand.CanExecute(null));
        zoom.Level = 99;
        Assert.Equal(SheetZoomViewModel.Max, zoom.Level);
        Assert.False(zoom.ZoomInCommand.CanExecute(null));

        zoom.ResetCommand.Execute(null);
        Assert.Equal(1.0, zoom.Level);
        Assert.Equal(1.0, new SheetZoomViewModel(new InMemorySettingsStore { Current = new AppSettings { SheetZoom = double.NaN } }).Level);
    }

    [Fact]
    public void Old_settings_without_a_zoom_open_the_sheet_at_its_width()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("""{"Theme":"pergamino"}""", JsonCampaignStore.JsonOptions)!;

        Assert.Equal(1.0, old.SheetZoom);
    }

    [Fact]
    public void Settings_are_split_into_groups_and_a_bad_value_shows_its_group()
    {
        var store = new InMemorySettingsStore();
        var vm = new SettingsViewModel(store, new ApiKeyProvider(store, new ReverseProtector(), () => null), () => { }, _ => null);

        Assert.Equal(["Apariencia", "Voz, música y sonidos", "Imágenes", "Dungeon Master", "Biblioteca", "Jugar online"], vm.Sections.Select(s => s.Name));
        Assert.True(vm.ShowLook);
        Assert.False(vm.ShowOnline);

        vm.RelayUrl = "no es una dirección";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.ShowOnline);
        Assert.False(vm.ShowLook);

        vm.RelayUrl = "";
        vm.ApiKey = "abc";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.ShowDungeonMaster);
    }

    [Fact]
    public async Task A_missing_claude_opens_the_dungeon_master_settings()
    {
        var settings = new InMemorySettingsStore();
        var main = new MainViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under("srd")), settings,
            new ApiKeyProvider(settings, new ReverseProtector(), () => null), new FakeDmFactory(() => null), new FakeGenerators(), _ => null);

        await main.InitializeAsync();

        Assert.True(Assert.IsType<SettingsViewModel>(main.CurrentPage).ShowDungeonMaster);
    }
}
