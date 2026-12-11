using System.Text.Json;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Look;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// The place's light and weather on the board: Claude's board block or the human DM's lists set them, they stay until changed,
/// they reach the players, and the board draws the dark (with the party's torchlight, stopped by walls) and the weather over it.
/// </summary>
public sealed class BoardAtmosphereTests
{
    // A wall down column E with a door in E3; Bram on the left with his torch, a wolf beyond the door, an ogre behind the wall.
    private const string Hall = """
        {"map": {"width": 12, "height": 8, "terrain": [{"kind": "wall", "area": "E1:E8"}, {"kind": "door", "area": "E3"}]},
         "light": "night", "weather": "rain",
         "tokens": [{"name": "Bram", "side": "party", "pos": "B3"},
                    {"name": "Lobo", "side": "enemy", "pos": "G3"},
                    {"name": "Ogro", "side": "enemy", "pos": "H7"}]}
        """;

    private static BoardState Board(string json, BoardState? previous = null) => BoardBlock.Parse(json, previous)!.State!;

    [Fact]
    public void The_block_names_them_in_English_or_Spanish_and_they_stay_until_changed()
    {
        Assert.Equal(BoardLight.Darkness, BoardAtmosphere.ReadLight("dark"));
        Assert.Equal(BoardLight.Darkness, BoardAtmosphere.ReadLight(" Oscuridad "));
        Assert.Equal(BoardLight.Dusk, BoardAtmosphere.ReadLight("anochecer"));
        Assert.Equal(BoardWeather.Snow, BoardAtmosphere.ReadWeather("NIEVE"));
        Assert.Equal(BoardWeather.Sand, BoardAtmosphere.ReadWeather("sandstorm"));
        Assert.Null(BoardAtmosphere.ReadLight("disco"));
        Assert.Null(BoardAtmosphere.ReadWeather(null));
        foreach (var light in Enum.GetValues<BoardLight>())
            Assert.Equal(light, BoardAtmosphere.ReadLight(BoardAtmosphere.Id(light)));
        foreach (var weather in Enum.GetValues<BoardWeather>())
            Assert.Equal(weather, BoardAtmosphere.ReadWeather(BoardAtmosphere.Id(weather)));
        Assert.Null(BoardAtmosphere.Describe(BoardLight.Day, BoardWeather.None));
        Assert.Equal("Oscuridad · Brasas y ceniza", BoardAtmosphere.Describe(BoardLight.Darkness, BoardWeather.Embers));

        var state = Board(Hall);
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (state.Light, state.Weather));
        // A later block that leaves them out keeps them, a word the app does not know changes nothing, null goes back to the default.
        var next = Board("""{"round": 2, "tokens": [{"name": "Bram", "side": "party", "pos": "C3"}]}""", state);
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (next.Light, next.Weather));
        next = Board("""{"round": 2, "light": "disco", "weather": "storm"}""", next);
        Assert.Equal((BoardLight.Night, BoardWeather.Storm), (next.Light, next.Weather));
        next = Board("""{"round": 3, "light": null, "weather": null}""", next);
        Assert.Equal((BoardLight.Day, BoardWeather.None), (next.Light, next.Weather));
        // A new fight starts in daylight.
        Assert.Equal((BoardLight.Day, BoardWeather.None), (Board("""{"map": {"width": 6, "height": 6}}""").Light, Board("""{"map": {"width": 6, "height": 6}}""").Weather));

        // Written only when not the default, and read back the same.
        var written = BoardBlock.Write(state)!;
        Assert.Contains("\"light\":\"night\"", written);
        Assert.Contains("\"weather\":\"rain\"", written);
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (Board(written).Light, Board(written).Weather));
        Assert.DoesNotContain("\"light\"", BoardBlock.Write(next)!);
        Assert.DoesNotContain("\"weather\"", BoardBlock.Write(next)!);
    }

    [Fact]
    public void They_reach_the_players_and_saved_maps_keep_them()
    {
        var state = Board(Hall);
        var board = LobbyBoard.From(state, fog: FogOfWar.Sight(state))!;
        Assert.Equal(("night", "rain"), (board.Light, board.Weather));
        var json = JsonSerializer.Serialize(board, LobbyRpc.Json);
        Assert.Contains("\"light\":\"night\"", json);
        var back = JsonSerializer.Deserialize<LobbyBoard>(json, LobbyRpc.Json)!.ToState();
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (back.Light, back.Weather));

        // By day with nothing in the air nothing is sent; a word from another version of the app reads as the default.
        var day = LobbyBoard.From(state with { Light = BoardLight.Day, Weather = BoardWeather.None })!;
        Assert.Null(day.Light);
        Assert.Null(day.Weather);
        Assert.Equal((BoardLight.Day, BoardWeather.None), ((board with { Light = "aurora", Weather = "frogs" }).ToState().Light, (board with { Weather = "frogs" }).ToState().Weather));
        Assert.Null(JsonSerializer.Deserialize<LobbyBoard>("""{"width": 4, "height": 4, "terrain": [], "tokens": [], "round": 1}""", LobbyRpc.Json)!.Light);

        var map = SavedMap.From("Cripta", state with { Light = BoardLight.Darkness }).ToState()!;
        Assert.Equal((BoardLight.Darkness, BoardWeather.Rain), (map.Light, map.Weather));
    }

    [Fact]
    public void At_night_only_the_partys_torches_light_the_board_and_walls_stop_them()
    {
        var state = Board(Hall);
        Assert.Null(LightMap.For(state with { Light = BoardLight.Day }));

        var night = LightMap.For(state)!;
        Assert.Equal((12 * LightMap.PerSquare, 8 * LightMap.PerSquare), (night.Width, night.Height));
        Assert.Equal(night.Width * night.Height * 4, night.Pixels.Length);
        // Bram (B3) stands in his torch's bright light; through the open door at 25 feet it is dim; just as far behind the wall,
        // and past 40 feet, it is dark.
        Assert.InRange(night.DarknessAt(1.5, 2.5), 0.15, 0.3);
        Assert.InRange(night.DarknessAt(6.5, 2.5), 0.45, 0.6);
        Assert.InRange(night.DarknessAt(6.5, 5.5), 0.64, 0.68);
        Assert.InRange(night.DarknessAt(11.5, 7.5), 0.64, 0.68);

        // Underground it is darker; at dusk there are no torches, an even warm wash deeper at the edges.
        Assert.True(LightMap.For(state with { Light = BoardLight.Darkness })!.DarknessAt(11.5, 7.5) > 0.85);
        var dusk = LightMap.For(state with { Light = BoardLight.Dusk })!;
        Assert.InRange(dusk.DarknessAt(6, 4), 0.15, 0.2);
        Assert.True(dusk.DarknessAt(0.1, 0.1) > dusk.DarknessAt(6, 4) + 0.1);
        Assert.Equal(dusk.DarknessAt(1.5, 2.5), LightMap.For(state with { Light = BoardLight.Dusk, Tokens = [] })!.DarknessAt(1.5, 2.5));

        // A fallen character's light goes out; nobody standing leaves the whole board dark.
        var fallen = LightMap.For(BoardEdits.Update(state, "bram", t => t with { HitPoints = 0 }))!;
        Assert.InRange(fallen.DarknessAt(1.5, 2.5), 0.64, 0.68);

        // The dark is drawn again only when what lights it changes: not when an enemy moves.
        var key = LightMap.KeyOf(state);
        Assert.Equal(key, LightMap.KeyOf(BoardEdits.Update(state, "ogro", t => t with { Pos = new GridPos(9, 6) })));
        Assert.NotEqual(key, LightMap.KeyOf(BoardEdits.Update(state, "bram", t => t with { Pos = new GridPos(2, 2) })));
        Assert.NotEqual(key, LightMap.KeyOf(BoardEdits.Update(state, "bram", t => t with { HitPoints = 0 })));
        Assert.NotEqual(key, LightMap.KeyOf(state with { Light = BoardLight.Darkness }));
        Assert.Equal("day", LightMap.KeyOf(state with { Light = BoardLight.Day }));
    }

    [Fact]
    public void The_weather_is_a_see_through_tile_that_loops_without_a_seam()
    {
        Assert.All(WeatherTiles.Tile(BoardWeather.None).Where((_, i) => i % 4 == 3), a => Assert.Equal(0, a));
        Assert.Equal((0, 0, 0), WeatherTiles.Drift(BoardWeather.None));
        foreach (var weather in Enum.GetValues<BoardWeather>().Where(w => w != BoardWeather.None))
        {
            var tile = WeatherTiles.Tile(weather);
            Assert.Equal(WeatherTiles.Size * WeatherTiles.Size * 4, tile.Length);
            var alphas = tile.Where((_, i) => i % 4 == 3).Select(a => (int)a).ToList();
            // Something to see, and the board still shows through it.
            Assert.True(alphas.Max() > 60, $"{weather}: {alphas.Max()}");
            Assert.True(alphas.Average() < 0.35 * 255, $"{weather}: {alphas.Average()}");
            // The same drawing every time, moving by whole tiles so the loop has no seam.
            Assert.Equal(tile, WeatherTiles.Tile(weather));
            var (x, y, seconds) = WeatherTiles.Drift(weather);
            Assert.True(seconds > 0);
            Assert.True(x != 0 || y != 0);
            Assert.Equal(0, x % WeatherTiles.Size);
            Assert.Equal(0, y % WeatherTiles.Size);
        }
    }

    [Fact]
    public void The_board_lays_the_dark_under_the_tokens_and_the_weather_over_them()
    {
        var board = new CombatBoardViewModel(t => t.Side == TokenSide.Party, (_, _) => { });
        Assert.Null(board.Darkness);
        Assert.False(board.HasWeather);

        board.Apply(new BoardUpdate(Board(Hall), false));
        Assert.NotNull(board.Darkness);
        Assert.Equal(BoardWeather.Rain, board.Weather);
        Assert.True(board.HasWeather);
        Assert.False(board.IsStorm);
        Assert.Equal("Noche · Lluvia", board.AtmosphereText);
        var dark = board.Darkness;

        // An enemy moving leaves the same dark (not drawn again); the party moving carries the light with it.
        var state = BoardEdits.Update(Board(Hall), "lobo", t => t with { Pos = new GridPos(7, 2) });
        board.Apply(new BoardUpdate(state, false));
        Assert.Same(dark, board.Darkness);
        board.Apply(new BoardUpdate(BoardEdits.Update(state, "bram", t => t with { Pos = new GridPos(2, 3) }), false));
        Assert.NotSame(dark, board.Darkness);

        board.Apply(new BoardUpdate(state with { Light = BoardLight.Day, Weather = BoardWeather.Storm }, false));
        Assert.Null(board.Darkness);
        Assert.True(board.IsStorm);
        Assert.Equal("Tormenta", board.AtmosphereText);

        board.Apply(BoardUpdate.End);
        Assert.Null(board.Darkness);
        Assert.False(board.HasWeather);
        Assert.Null(board.AtmosphereText);
    }

    [Fact]
    public void Claudes_board_block_sets_them_for_the_host_and_the_whole_table()
    {
        var campaign = TestData.NewCampaign("La cripta");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("Entro."));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText($"Llueve sobre el patio.\n```board\n{Hall}\n```")] });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), settings: () => new AppSettings());
        Assert.Equal("Noche · Lluvia", chat.Board.AtmosphereText);
        Assert.NotNull(chat.Board.Darkness);

        // Through the fog of war too, and the joined player's board draws the same from it.
        var table = LobbySnapshot.From(chat).Board!;
        Assert.NotNull(table.Fog);
        Assert.Equal(("night", "rain"), (table.Light, table.Weather));
        var joined = new CombatBoardViewModel(t => t.Name == "Bram", (_, _) => { });
        joined.Apply(new BoardUpdate(table.ToState(), false));
        Assert.Equal("Noche · Lluvia", joined.AtmosphereText);
        Assert.NotNull(joined.Darkness);
    }

    [Fact]
    public void The_human_DM_picks_them_from_two_lists_and_saved_maps_bring_them_back()
    {
        var changes = new List<BoardState?>();
        var dm = new DmBoardViewModel(RulesEdition.Revised2024, null, new DiceRoller(_ => 10), () => [], (state, _, _) => changes.Add(state), _ => { });
        Assert.Equal(BoardLight.Day, dm.SelectedLight.Value);
        Assert.Equal(BoardWeather.None, dm.SelectedWeather.Value);
        Assert.Equal(["Día", "Atardecer", "Noche", "Oscuridad"], dm.Lights.Select(l => l.Name));
        Assert.Equal(Enum.GetValues<BoardWeather>().Length, dm.Weathers.Count);

        // Without a map there is nothing to light: the list goes back.
        dm.SelectedLight = dm.Lights.Single(l => l.Value == BoardLight.Night);
        Assert.Equal(BoardLight.Day, dm.SelectedLight.Value);
        Assert.Equal("Primero armá el mapa.", dm.Status);
        Assert.Empty(changes);

        dm.ResizeMapCommand.Execute(null);
        changes.Clear();
        dm.SelectedLight = dm.Lights.Single(l => l.Value == BoardLight.Night);
        dm.SelectedWeather = dm.Weathers.Single(w => w.Value == BoardWeather.Snow);
        Assert.Equal(2, changes.Count);
        Assert.Equal((BoardLight.Night, BoardWeather.Snow), (dm.State!.Light, dm.State.Weather));
        Assert.Equal("Noche · Nieve", dm.Board.AtmosphereText);
        Assert.Contains("\"weather\":\"snow\"", BoardBlock.Write(dm.State));

        // Kept with the map. Another board (the remote DM's) moves the lists without setting the board again.
        dm.MapName = "Paso nevado";
        dm.SaveMapCommand.Execute(null);
        changes.Clear();
        dm.Load(Board(Hall), shown: true);
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (dm.SelectedLight.Value, dm.SelectedWeather.Value));
        Assert.Empty(changes);
        dm.SelectedSavedMap = dm.SavedMaps.Single();
        dm.LoadMapCommand.Execute(null);
        Assert.Equal((BoardLight.Night, BoardWeather.Snow), (dm.State!.Light, dm.State.Weather));
        Assert.Equal(BoardWeather.Snow, dm.SelectedWeather.Value);

        // The fight ends: the lists go back to daylight.
        dm.EndCombatCommand.Execute(null);
        Assert.Equal((BoardLight.Day, BoardWeather.None), (dm.SelectedLight.Value, dm.SelectedWeather.Value));
    }

    [Fact]
    public void The_DM_learns_every_light_and_weather_beside_the_music_rules()
    {
        // Windows checks the prompt files out with CRLF.
        var rules = DmGuardrails.AmbienceRules.Replace("\n", "\r\n");
        var at = rules.IndexOf("# The board's light and weather", StringComparison.Ordinal);
        Assert.True(at > rules.IndexOf("# Background music", StringComparison.Ordinal));
        var section = rules[at..];
        foreach (var light in Enum.GetValues<BoardLight>())
            Assert.Contains($"`{BoardAtmosphere.Id(light)}`", section);
        foreach (var weather in Enum.GetValues<BoardWeather>())
            Assert.Contains($"`{BoardAtmosphere.Id(weather)}`", section);

        // The example reads as the app expects inside the board block the DM already writes.
        var example = Regex.Match(section, "`(\"light\": [^`]+)`").Groups[1].Value;
        var state = Board("{\"map\": {\"width\": 6, \"height\": 6}, " + example + "}");
        Assert.Equal((BoardLight.Night, BoardWeather.Rain), (state.Light, state.Weather));

        // It reaches campaigns that already exist: sent with every request.
        Assert.Contains("# The board's light and weather", DmGuardrails.Apply("CAMPAIGN"));
    }
}
