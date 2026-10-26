using DndAi.Core.Characters;
using DndAi.Core.Lobby;
using DndAi.Core.Notes;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class NotesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-notes-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>A delay that waits until the test lets it go, so the debounce can be seen.</summary>
    private sealed class Gate
    {
        public readonly List<TaskCompletionSource> Waiting = [];

        public Task Delay(TimeSpan _, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ct.Register(() => tcs.TrySetCanceled(ct));
            Waiting.Add(tcs);
            return tcs.Task;
        }
    }

    [Fact]
    public void The_store_keeps_each_tables_notes_apart()
    {
        var store = new NotesStore(_root);
        Assert.Equal("", store.Load("campania-x"));

        store.Save("campania-x", "El posadero miente.\nDeuda: 5 po a Gruk.");
        store.Save("mesa-y", "Otra mesa");

        Assert.Equal("El posadero miente.\nDeuda: 5 po a Gruk.", new NotesStore(_root).Load("campania-x"));
        Assert.Equal("Otra mesa", store.Load("mesa-y"));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    [Fact]
    public void Very_long_notes_are_cut_at_the_limit()
    {
        var store = new NotesStore(_root);
        store.Save("k", new string('a', NotesStore.MaxLength + 50));
        Assert.Equal(NotesStore.MaxLength, store.Load("k").Length);
    }

    [Fact]
    public void A_table_key_is_stable_and_names_the_character()
    {
        Assert.Equal(NotesStore.TableKey("La cripta", "Lira"), NotesStore.TableKey(" la cripta ", "LIRA"));
        Assert.NotEqual(NotesStore.TableKey("La cripta", "Lira"), NotesStore.TableKey("La cripta", "Bram"));
        Assert.Matches("^mesa-[0-9a-f]{24}$", NotesStore.TableKey("La cripta", null));
        Assert.Equal("campania-" + Guid.Empty.ToString("N"), NotesStore.CampaignKey(Guid.Empty));
    }

    [Fact]
    public async Task Notes_are_saved_a_moment_after_the_player_stops_writing()
    {
        var store = new NotesStore(_root);
        var gate = new Gate();
        var notes = new NotesViewModel(store, "k", gate.Delay);

        notes.Text = "Pis";
        notes.Text = "Pistas";
        Assert.Equal(2, gate.Waiting.Count);
        Assert.True(gate.Waiting[0].Task.IsCanceled);
        Assert.Equal("", store.Load("k"));

        gate.Waiting[1].SetResult();
        await notes.Saving;
        Assert.Equal("Pistas", store.Load("k"));
        Assert.Null(notes.Error);
        Assert.Equal("Pistas", new NotesViewModel(store, "k").Text);
    }

    [Fact]
    public void Flush_saves_what_is_still_waiting()
    {
        var store = new NotesStore(_root);
        var gate = new Gate();
        var notes = new NotesViewModel(store, "k", gate.Delay);

        notes.Flush();
        Assert.False(File.Exists(Path.Combine(_root, "k.txt")));

        notes.Text = "El mapa está en la torre.";
        notes.Flush();
        Assert.Equal("El mapa está en la torre.", store.Load("k"));
        Assert.True(gate.Waiting[0].Task.IsCanceled);
    }

    [Fact]
    public async Task A_failed_save_says_so()
    {
        var file = Path.Combine(Path.GetTempPath(), "dndai-notes-file-" + Guid.NewGuid());
        File.WriteAllText(file, "not a folder");
        try
        {
            var notes = new NotesViewModel(new NotesStore(file), "k", (_, _) => Task.CompletedTask);
            notes.Text = "algo";
            await notes.Saving;
            Assert.StartsWith("No pude guardar las notas", notes.Error);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task The_host_keeps_notes_per_campaign_and_saves_them_on_leaving()
    {
        var store = new NotesStore(_root);
        var campaign = TestData.NewCampaign();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), notes: store);
        Assert.Equal("", chat.Notes.Text);

        chat.Notes.Text = "Nadie confía en el alcalde.";
        await chat.LeaveAsync();

        Assert.Equal("Nadie confía en el alcalde.", store.Load(NotesStore.CampaignKey(campaign.Id)));
        Assert.Equal("Nadie confía en el alcalde.", new ChatViewModel(campaign, new FakeDmFactory(() => null), notes: store).Notes.Text);
    }

    [Fact]
    public async Task A_joined_player_keeps_notes_for_that_table_and_character()
    {
        var store = new NotesStore(_root);
        store.Save(NotesStore.TableKey("La cripta", "Lira"), "Lo de la vez pasada");
        var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM2X");
        host.Publish(new LobbySnapshot([new LobbyEntry("dm", "La niebla cubre el valle.")], new Dictionary<string, LobbySheet>(), false, null,
            new Dictionary<string, Character> { ["Lira"] = CharacterTests.Bram() with { Name = "Lira" } }));
        var lobby = new FakeRemoteLobby(host);
        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var table = new RemoteTableViewModel(lobby, token, await lobby.StateAsync(token, null),
            _ => throw new LobbyException("Sin internet."), delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, notes: store);

        Assert.Equal("Lo de la vez pasada", table.Notes.Text);
        table.Notes.Text = "Lo de la vez pasada\nEl lobo era un druida.";
        await table.LeaveCommand.ExecuteAsync(null);

        Assert.Equal("Lo de la vez pasada\nEl lobo era un druida.", store.Load(NotesStore.TableKey("La cripta", "Lira")));
    }
}
