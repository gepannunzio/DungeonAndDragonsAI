using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// German's observations of 2026-11-06: the creatures' reach and range, painting the map with the button held down, the
/// players' own portraits, and pictures from the player's PC in the chat of a table a person runs.
/// </summary>
public class ObservationsTests
{
    private const string Code = "K7QM2X";

    // A real PNG and JPEG start like this; the rest does not matter to the checks.
    private static byte[] Png(int size = 64)
    {
        var bytes = new byte[size];
        new Random(size).NextBytes(bytes);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Jpeg(int size = 64)
    {
        var bytes = new byte[size];
        new Random(size + 1).NextBytes(bytes);
        new byte[] { 0xFF, 0xD8, 0xFF }.CopyTo(bytes, 0);
        return bytes;
    }

    private static Campaign HumanCampaign()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 3, Dm = DmKind.Human, Edition = RulesEdition.Revised2024 },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        campaign.Party.Add(CharacterTests.Bram());
        return campaign;
    }

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "dndai-test-" + Guid.NewGuid().ToString("N"));

    // --- Reach ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Attacks_keep_their_reach_and_range_in_both_editions()
    {
        var goblin = Bestiary.For(RulesEdition.Classic2014).Single(m => m.Name == "Goblin");
        var scimitar = goblin.Attacks.Single(a => a.Name == "Scimitar");
        Assert.Equal(5, scimitar.Reach);
        Assert.Null(scimitar.Range);
        Assert.Equal("alcance 5 pies", scimitar.ReachLabel);
        var bow = goblin.Attacks.Single(a => a.Name == "Shortbow");
        Assert.Null(bow.Reach);
        Assert.Equal("80/320", bow.Range);
        Assert.Equal("distancia 80/320 pies", bow.ReachLabel);

        var dragon = Bestiary.For(RulesEdition.Classic2014).Single(m => m.Name == "Adult Black Dragon");
        Assert.Equal(10, dragon.Attacks.Single(a => a.Name == "Bite").Reach);

        var warrior = Bestiary.For(RulesEdition.Revised2024).Single(m => m.Name == "Goblin Warrior");
        Assert.Contains(warrior.Attacks, a => a.Reach == 5);
        Assert.Contains(warrior.Attacks, a => a.Range == "80/320");
        // A weapon both thrown and swung: "reach 5 ft. or range 20/60 ft.".
        Assert.Contains(Bestiary.For(RulesEdition.Classic2014).SelectMany(m => m.Attacks), a => a.Reach is not null && a.Range is not null);
    }

    [Fact]
    public void An_attack_says_when_its_target_is_too_far()
    {
        var bite = new MonsterAttack("Mordisco", 5, "1d8+3", "piercing", Reach: 10);
        Assert.Null(bite.DistanceProblem(10));
        Assert.Contains("fuera de su alcance (10 pies)", bite.DistanceProblem(15));
        var bow = new MonsterAttack("Arco", 4, "1d6+2", "piercing", Range: "80/320");
        Assert.Null(bow.DistanceProblem(80));
        Assert.Contains("desventaja", bow.DistanceProblem(100));
        Assert.Contains("fuera de su distancia", bow.DistanceProblem(330));
        Assert.Null(new MonsterAttack("Golpe", 3, null, "").DistanceProblem(100));
        Assert.Equal(15, BoardRules.Distance(new GridPos(0, 0), new GridPos(3, 2)));
    }

    [Fact]
    public void Creatures_kept_before_reach_existed_still_load()
    {
        var json = """{"name":"Scimitar","bonus":4,"damage":"1d6+2","damageType":"slashing"}""";
        var attack = JsonSerializer.Deserialize<MonsterAttack>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Null(attack.Reach);
        Assert.False(attack.HasReach);
    }

    [Fact]
    public async Task The_creature_sheet_warns_when_the_target_on_the_board_is_out_of_reach()
    {
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, save: _ => Task.CompletedTask);
        var board = table.BoardEditor;
        board.ResizeMapCommand.Execute(null);
        board.MonsterFilter = "goblin warrior";
        board.MonsterCount = 1;
        board.AddMonstersCommand.Execute(null);
        board.AddPartyCommand.Execute(null);
        var goblin = board.State!.Tokens.First(t => t.Side == TokenSide.Enemy);
        var lira = board.State.Tokens.First(t => t.Side == TokenSide.Party);
        Assert.True(BoardRules.Distance(goblin.Pos, lira.Pos) > 5);

        board.SelectedToken = board.Tokens.Single(t => t.Id == goblin.Id);
        board.AttackTarget = board.Tokens.Single(t => t.Id == lira.Id);
        var sheet = board.TokenSheet!;
        var melee = sheet.Attacks.First(a => a.Reach == 5 && a.Range is null);
        await sheet.AttackCommand.ExecuteAsync(melee);
        await table.Dice.RollCommand.ExecuteAsync(null);
        Assert.Contains("fuera de su alcance", sheet.Status);
        Assert.Contains(table.Campaign.Table, m => m.Text.Contains("fuera de su alcance"));
    }

    [Fact]
    public void The_dm_changes_an_attacks_reach_and_range()
    {
        var sheet = new CreatureSheetViewModel(Bestiary.For(RulesEdition.Classic2014).Single(m => m.Name == "Goblin"), save: _ => null);
        sheet.StartEditingCommand.Execute(null);
        sheet.EditAttacks[0].Reach = 10;
        sheet.EditAttacks[1].Range = "100/400";
        sheet.SaveEditingCommand.Execute(null);
        Assert.Equal(10, sheet.Monster.Attacks[0].Reach);
        Assert.Equal("100/400", sheet.Monster.Attacks[1].Range);

        sheet.StartEditingCommand.Execute(null);
        sheet.EditAttacks[1].Range = "lejos";
        sheet.SaveEditingCommand.Execute(null);
        Assert.Contains("80/320", sheet.Status);
    }

    // --- Painting --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Holding_the_button_paints_every_square_the_mouse_goes_over()
    {
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, save: _ => Task.CompletedTask);
        var board = table.BoardEditor;
        board.ResizeMapCommand.Execute(null);
        board.SelectedTool = board.Tools.Single(t => t.Kind == TerrainKind.Wall);
        board.Board.ClickCell(2, 2);
        board.Board.DragCell(3, 2);
        board.Board.DragCell(3, 2);
        board.Board.DragCell(4, 2);
        board.Board.EndStroke();
        Assert.All(new[] { 2, 3, 4 }, col => Assert.Equal(TerrainKind.Wall, board.State!.TerrainAt(new GridPos(col, 2))));
        // After letting go, passing over squares paints nothing.
        board.Board.DragCell(5, 2);
        Assert.Equal(TerrainKind.Open, board.State!.TerrainAt(new GridPos(5, 2)));

        // A stroke that starts on a wall takes walls away, and never puts them back.
        board.Board.ClickCell(3, 2);
        board.Board.DragCell(4, 2);
        board.Board.DragCell(5, 2);
        board.Board.EndStroke();
        Assert.Equal(TerrainKind.Wall, board.State.TerrainAt(new GridPos(2, 2)));
        Assert.Equal(TerrainKind.Open, board.State.TerrainAt(new GridPos(3, 2)));
        Assert.Equal(TerrainKind.Open, board.State.TerrainAt(new GridPos(4, 2)));
        Assert.Equal(TerrainKind.Open, board.State.TerrainAt(new GridPos(5, 2)));
    }

    // --- Own portraits ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Pictures_are_checked_by_their_bytes_and_kept_by_the_characters_name()
    {
        Assert.Equal(".png", ImageFiles.Check(Png()));
        Assert.Equal(".jpg", ImageFiles.Check(Jpeg()));
        Assert.Throws<ImageImportException>(() => ImageFiles.Check("GIF89a not this"u8.ToArray()));
        Assert.Throws<ImageImportException>(() => ImageFiles.Check(Png(ImageFiles.MaxBytes + 1)));
        Assert.Equal("propio-lira-de-vado", ImageFiles.OwnPortraitStem("Lira de Vado"));
        Assert.Equal("propio-noemi-nunez", ImageFiles.OwnPortraitStem("  Noemí Núñez "));
        Assert.Equal("propio-personaje", ImageFiles.OwnPortraitStem("¿¿??"));
        Assert.Matches(ImageFiles.FileName(), ImageFiles.OwnPortraitStem("Noemí Núñez el Grande de las Montañas del Norte y del Sur de Faerûn") + ".jpg");

        var folder = TempFolder();
        Assert.Equal("propio-lira.png", ImageFiles.SaveOwnPortrait(folder, "Lira", Png()));
        Assert.EndsWith("propio-lira.png", ImageFiles.FindOwnPortrait(folder, "Lira"));
        // A JPEG replaces the PNG.
        ImageFiles.SaveOwnPortrait(folder, "Lira", Jpeg());
        Assert.EndsWith("propio-lira.jpg", ImageFiles.FindOwnPortrait(folder, "Lira"));
        Assert.False(File.Exists(Path.Combine(folder, "propio-lira.png")));
        Assert.Matches(ImageFiles.FileName(), ImageFiles.SaveUpload(folder, Png()));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void A_big_picture_is_made_smaller_when_the_app_can()
    {
        var folder = TempFolder();
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "foto.png");
        File.WriteAllBytes(path, Png(ImageFiles.ShrinkAbove + 10));
        var before = ImageFiles.Shrink;
        try
        {
            ImageFiles.Shrink = null;
            Assert.Equal(ImageFiles.ShrinkAbove + 10, ImageFiles.Read(path).Length);
            ImageFiles.Shrink = _ => Jpeg(100);
            Assert.Equal(100, ImageFiles.Read(path).Length);
            // A shrinker that fails or gives back garbage keeps the picture as it is.
            ImageFiles.Shrink = _ => throw new InvalidOperationException();
            Assert.Equal(ImageFiles.ShrinkAbove + 10, ImageFiles.Read(path).Length);
            ImageFiles.Shrink = _ => [1, 2, 3];
            Assert.Equal(ImageFiles.ShrinkAbove + 10, ImageFiles.Read(path).Length);
        }
        finally
        {
            ImageFiles.Shrink = before;
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_host_uses_their_own_picture_as_a_portrait_and_claude_draws_scenes_from_it()
    {
        var folder = TempFolder();
        var studio = new ImageStudio(null, () => new Settings.AppSettings(), folder);
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), images: studio);
        var sheet = chat.Party.First(p => !p.IsCompanion);
        Assert.True(sheet.CanChooseOwnPortrait);
        var picture = Path.Combine(TempFolder(), "yo.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
        File.WriteAllBytes(picture, Jpeg(500));

        sheet.UseOwnPortraitCommand.Execute(picture);
        Assert.Null(sheet.PortraitStatus);
        Assert.NotNull(sheet.Portrait);
        Assert.True(sheet.Portrait!.HasImage);
        Assert.Equal(ImageFiles.FindOwnPortrait(folder, sheet.Name), sheet.Portrait.Path);
        // Scenes with the character are drawn from it.
        Assert.Equal(sheet.Portrait.Path, studio.PortraitOf(sheet.Name)!.Path);

        // A portrait the DM draws later does not replace it, and it is there when the campaign opens again.
        Assert.Equal(sheet.Portrait.Path, new ChatViewModel(chat.Campaign, new FakeDmFactory(() => null), images: studio).Party.First(p => p.Name == sheet.Name).Portrait!.Path);

        File.WriteAllBytes(picture, "no es una imagen"u8.ToArray());
        sheet.UseOwnPortraitCommand.Execute(picture);
        Assert.Equal("Solo se pueden usar imágenes PNG o JPG.", sheet.PortraitStatus);
        Directory.Delete(folder, true);
        Directory.Delete(Path.GetDirectoryName(picture)!, true);
    }

    private static async Task<(DmTableViewModel Table, LobbyHost Host, string Ana, string Leo, string Folder)> Seated()
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var leo = host.Join("Leo", Code, null).Token!;
        var folder = TempFolder();
        Directory.CreateDirectory(folder);
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, room,
            save: _ => Task.CompletedTask, images: new ImageStudio(null, () => new Settings.AppSettings(), Path.Combine(folder, "dm")));
        Assert.True(host.ChooseSeat(ana, "Lira").Ok);
        Assert.True(host.ChooseSeat(leo, "Bram").Ok);
        return (table, host, ana, leo, folder);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task A_joined_player_brings_their_own_portrait_and_sees_it_on_their_sheet()
    {
        var (table, host, ana, leo, folder) = await Seated();
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: Path.Combine(folder, "ana"));
        Assert.True(remote.Sheet!.CanChooseOwnPortrait);
        var picture = Path.Combine(folder, "lira.png");
        // Bigger than one piece, so it goes up in several.
        File.WriteAllBytes(picture, Png(LobbyHost.UploadChunkBytes * 2 + 77));
        remote.Start();

        await remote.Sheet.UseOwnPortraitCommand.ExecuteAsync(picture);
        Assert.Contains("Retrato enviado", remote.Sheet.PortraitStatus);
        var lira = table.Party.Single(p => p.Name == "Lira");
        await WaitFor(() => lira.Portrait is not null);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(lira.Portrait!.Path));
        await WaitFor(() => table.Campaign.Table.Any(m => m.Text.Contains("Ana puso un retrato nuevo para Lira")));

        await WaitFor(() => remote.Sheet.Portrait?.HasImage == true);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(remote.Sheet.Portrait!.Path));
        // Leo cannot fetch Lira's portrait (his sheet is Bram's), nor anything outside the folder.
        Assert.Null(host.ImageChunk(leo, "propio-lira.png", 0));
        Assert.Null(host.ImageChunk(ana, "../propio-lira.png", 0));

        // A new portrait is a new version: Ana's app brings it again.
        var first = remote.Sheet.Portrait.Path;
        File.WriteAllBytes(picture, Jpeg(300));
        await remote.Sheet.UseOwnPortraitCommand.ExecuteAsync(picture);
        await WaitFor(() => remote.Sheet.Portrait?.Path != first && remote.Sheet.Portrait?.HasImage == true);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(remote.Sheet.Portrait!.Path));
        await remote.LeaveCommand.ExecuteAsync(null);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Uploads_come_in_order_and_only_as_pictures()
    {
        var (_, host, ana, _, folder) = await Seated();
        var piece = Convert.ToBase64String(Png(100));
        Assert.False(host.Upload(ana, "virus", 0, 100, piece).Ok);
        Assert.False(host.Upload("nadie", "chat", 0, 100, piece).Ok);
        Assert.False(host.Upload(ana, "chat", 0, ImageFiles.MaxBytes + 1, piece).Ok);
        Assert.False(host.Upload(ana, "chat", 0, 100, "no es base64!").Ok);
        // A piece out of order starts over.
        Assert.True(host.Upload(ana, "chat", 0, 200, piece).Ok);
        Assert.False(host.Upload(ana, "chat", 150, 200, piece).Ok);
        // Not a picture.
        Assert.Equal("Solo se pueden usar imágenes PNG o JPG.", host.Upload(ana, "chat", 0, 9, Convert.ToBase64String("123456789"u8.ToArray())).Error);
        var done = host.Upload(ana, "chat", 0, 100, piece);
        Assert.True(done.Ok);
        Assert.Matches(ImageFiles.FileName(), done.Key!);
        Directory.Delete(folder, true);
    }

    // --- Private rolls --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_private_roll_asked_in_the_table_channel_is_told_only_in_each_players_channel()
    {
        var (table, host, ana, leo, folder) = await Seated();
        table.SelectedChannel = table.Channels.Single(c => c.IsPublic);
        table.SelectedAsk = table.RollAsks.Single(a => a.Kind == RollAskKind.Skill && a.Name == "Percepción");
        table.AskPrivately = true;
        table.RequestRollCommand.Execute(null);

        Assert.Equal(2, host.RollRequests.Count);
        var notes = table.Campaign.Table.Where(m => m.Text.Contains("Percepción")).ToList();
        Assert.Equal(["Lira", "Bram"], notes.Select(n => n.Channel));
        Assert.DoesNotContain(table.Campaign.Table, m => m.Channel is null && m.Text.Contains("Percepción"));
        // Each player reads only their own, in their channel with the DM.
        Assert.Single(host.View(ana)!.Entries, e => e.Text.Contains("Percepción") && e.Channel == "Lira");
        Assert.DoesNotContain(host.View(leo)!.Entries, e => e.Text.Contains("Percepción") && e.Channel != "Bram");

        // An open roll asked of everyone is still said in «Mesa».
        table.AskPrivately = false;
        table.RequestRollCommand.Execute(null);
        Assert.Contains(table.Campaign.Table, m => m.Channel is null && m.Text == "El DM pide a todos: Percepción.");
        Directory.Delete(folder, true);
    }

    // --- Pictures in the chat --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_dm_sends_a_picture_from_their_pc()
    {
        var (table, host, ana, _, folder) = await Seated();
        var picture = Path.Combine(folder, "mapa.jpg");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(picture, Jpeg(400));
        table.AttachFileCommand.Execute(picture);
        Assert.True(table.HasAttachedImage);
        table.SendCommand.Execute(null);
        var line = table.Campaign.Table.Last();
        Assert.StartsWith(ImageFiles.UploadPrefix, line.Image);
        Assert.Equal(File.ReadAllBytes(picture), File.ReadAllBytes(Path.Combine(folder, "dm", line.Image!)));
        Assert.NotNull(host.ImageChunk(ana, line.Image, 0));

        File.WriteAllText(picture, "texto");
        table.AttachFileCommand.Execute(picture);
        Assert.Equal("Solo se pueden usar imágenes PNG o JPG.", table.Status);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task A_joined_player_sends_a_picture_to_the_table()
    {
        var (table, host, ana, leo, folder) = await Seated();
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: Path.Combine(folder, "ana"));
        Assert.True(remote.CanAttachImage);
        var picture = Path.Combine(folder, "dibujo.png");
        File.WriteAllBytes(picture, Png(LobbyHost.UploadChunkBytes + 5));

        await remote.AttachFileCommand.ExecuteAsync(picture);
        Assert.True(remote.HasAttachedImage);
        Assert.True(remote.SendCommand.CanExecute(null));
        await remote.SendCommand.ExecuteAsync(null);
        Assert.False(remote.HasAttachedImage);

        await WaitFor(() => table.Campaign.Table.Any(m => m.Image is not null));
        var line = table.Campaign.Table.Last(m => m.Image is not null);
        Assert.Equal("🖼", line.Text);
        Assert.NotNull(line.Image);
        Assert.Contains(table.Entries, e => e.Image?.Path.EndsWith(line.Image!) == true);
        // Everyone at the table sees it and can bring it.
        Assert.NotNull(host.ImageChunk(leo, line.Image, 0));
        // Leo cannot send Ana's picture as his.
        Assert.False(host.Say(leo, "mirá", image: line.Image).Ok);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void Claude_run_tables_take_no_pictures_in_the_chat()
    {
        var host = new LobbyHost("Mesa", [new LobbySeat("Lira", "")], roller: new DiceRoller(_ => 10));
        var ana = host.Join("Ana", host.Code, "Lira").Token!;
        Assert.False(host.Upload(ana, "chat", 0, 100, Convert.ToBase64String(Png(100))).Ok);
        Assert.False(host.Say(ana, "hola", image: "subido-abc.png").Ok);
    }
}
