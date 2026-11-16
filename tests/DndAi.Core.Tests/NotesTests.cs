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
        // Writing with no note open starts one (that is a change too), then each keystroke waits again.
        Assert.Equal(3, gate.Waiting.Count);
        Assert.True(gate.Waiting[0].Task.IsCanceled);
        Assert.True(gate.Waiting[1].Task.IsCanceled);
        Assert.Empty(store.LoadAll("k"));

        gate.Waiting[2].SetResult();
        await notes.Saving;
        Assert.Equal("Pistas", store.LoadAll("k").Single().Text);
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
        Assert.False(File.Exists(Path.Combine(_root, "k.notas.json")));

        notes.Text = "El mapa está en la torre.";
        notes.Flush();
        Assert.Equal("El mapa está en la torre.", store.LoadAll("k").Single().Text);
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

        Assert.Equal("Nadie confía en el alcalde.", store.LoadAll(NotesStore.CampaignKey(campaign.Id)).Single().Text);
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

        Assert.Equal("Lo de la vez pasada\nEl lobo era un druida.", store.LoadAll(NotesStore.TableKey("La cripta", "Lira")).Single().Text);
    }

    [Fact]
    public void The_old_single_text_becomes_the_first_note()
    {
        var store = new NotesStore(_root);
        store.Save("k", "Deuda: 5 po a Gruk.");

        var notes = new NotesViewModel(store, "k");

        Assert.Equal("Notas", notes.Title);
        Assert.Equal("Deuda: 5 po a Gruk.", notes.Text);
        Assert.Single(notes.Items);
    }

    [Fact]
    public async Task The_player_keeps_several_notes_finds_them_and_brings_back_a_deleted_one()
    {
        var store = new NotesStore(_root);
        var notes = new NotesViewModel(store, "k", (_, _) => Task.CompletedTask);
        Assert.False(notes.HasNotes);
        Assert.Equal("", notes.Text);

        notes.AddNoteCommand.Execute(null);
        notes.Title = "Pnjs";
        notes.Text = "El alcalde miente.\nGruk me debe 5 po.";
        notes.AddNoteCommand.Execute(null);
        notes.Title = "";
        notes.Text = "La torre del norte tiene una puerta secreta.";
        await notes.Saving;

        // The newest goes first; one without a title shows its first line.
        Assert.Equal(["La torre del norte tiene una puerta secr…", "Pnjs"], notes.Shown.Select(n => n.Label));
        Assert.Equal(2, store.LoadAll("k").Count);

        notes.Search = "alcalde";
        Assert.Equal(["Pnjs"], notes.Shown.Select(n => n.Label));
        // The open note stays open while it is not among the results.
        Assert.StartsWith("La torre", notes.Text);
        Assert.Null(notes.ListSelection);
        notes.ListSelection = notes.Shown[0];
        notes.ListSelection = null;
        Assert.Equal("Pnjs", notes.Title);

        notes.Search = "";
        notes.DeleteNoteCommand.Execute(null);
        Assert.Single(notes.Items);
        Assert.StartsWith("La torre", notes.Text);
        Assert.Contains("Pnjs", notes.UndoText);
        notes.UndoDeleteCommand.Execute(null);
        Assert.Equal("Pnjs", notes.Title);
        await notes.Saving;

        var again = new NotesViewModel(store, "k");
        Assert.Equal(["Pnjs", "La torre del norte tiene una puerta secr…"], again.Shown.Select(n => n.Label));
        Assert.Equal("El alcalde miente.\nGruk me debe 5 po.", again.Text);
    }

    [Fact]
    public void A_damaged_list_falls_back_to_the_old_notes()
    {
        var store = new NotesStore(_root);
        store.Save("k", "Lo viejo");
        File.WriteAllText(Path.Combine(_root, "k.notas.json"), "{ esto no es json");

        Assert.Equal("Lo viejo", store.LoadAll("k").Single().Text);
    }
}
