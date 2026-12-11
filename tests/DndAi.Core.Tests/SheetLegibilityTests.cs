using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The sheet read at a glance: spell slots as circles, the hit points bar's color, and what a rest gives back.</summary>
public sealed class SheetLegibilityTests
{
    private static Character Lira => CharacterTests.Bram() with
    {
        Name = "Lira", Class = "wizard", Level = 3, MaxHitPoints = 18,
        Spells = ["Fire Bolt", "Magic Missile", "Shield"],
    };

    [Fact]
    public void Each_class_gets_the_slots_of_its_table()
    {
        var wizard = SpellSlots.Of(Lira);
        Assert.Equal([(1, 4), (2, 2)], wizard.Select(s => (s.Level, s.Total)));
        Assert.All(wizard, s => Assert.False(s.Pact));

        var warlock = Assert.Single(SpellSlots.Of(Lira with { Class = "warlock", Level = 5 }));
        Assert.Equal((3, 2, true), (warlock.Level, warlock.Total, warlock.Pact));

        Assert.Empty(SpellSlots.Of(CharacterTests.Bram()));
        // A 1st-level paladin casts only with the 2024 rules, which give them spells at that level.
        Assert.Empty(SpellSlots.Of(Lira with { Class = "paladin", Level = 1, Spells = [] }));
        Assert.Equal(2, Assert.Single(SpellSlots.Of(Lira with { Class = "paladin", Level = 1, Spells = ["Bless"] })).Total);
    }

    [Fact]
    public void The_dm_marks_spent_slots_and_a_long_rest_gives_them_back()
    {
        var change = Assert.Single(SheetBlock.Parse("""{"name": "Lira", "spell_slots_used": {"1": 3, "2st": 9, "7": 1}}"""));
        var spent = change.ApplyTo(Lira);

        // Kept inside each level's slots; a level the character has no slots of spends none.
        Assert.Equal([3, 2], spent.SpellSlotsUsed);
        Assert.Equal([1, 0], SpellSlots.Of(spent).Select(s => s.Left));
        Assert.Contains("espacios de 1.º usados 0 → 3", SheetChange.Describe(Lira, spent));

        // A list from 1st level works too, and a block naming one level keeps the others.
        var listed = Assert.Single(SheetBlock.Parse("""{"name": "Lira", "spell_slots_used": [1]}""")).ApplyTo(spent);
        Assert.Equal([1, 2], listed.SpellSlotsUsed);

        // A block without the field leaves them alone.
        Assert.Same(spent.SpellSlotsUsed, Assert.Single(SheetBlock.Parse("""{"name": "Lira", "hp": 3}""")).ApplyTo(spent).SpellSlotsUsed);

        var rested = DmTableViewModel.LongRestChange(spent, RulesEdition.Revised2024).ApplyTo(spent);
        Assert.Empty(rested.SpellSlotsUsed);
        Assert.Null(DmTableViewModel.LongRestChange(CharacterTests.Bram(), RulesEdition.Revised2024).SpellSlotsUsed);
    }

    [Fact]
    public void A_warlock_spends_pact_slots_by_their_level_or_by_name()
    {
        var warlock = Lira with { Class = "warlock", Level = 5 };
        var byName = Assert.Single(SheetBlock.Parse("""{"name": "Lira", "spell_slots_used": {"pact": 1}}""")).ApplyTo(warlock);
        Assert.Equal([0, 0, 1], byName.SpellSlotsUsed);
        var byLevel = Assert.Single(SheetBlock.Parse("""{"name": "Lira", "spell_slots_used": {"3": 2}}""")).ApplyTo(warlock);
        Assert.Equal(0, Assert.Single(SpellSlots.Of(byLevel)).Left);

        var row = Assert.Single(new CharacterSheetViewModel(byName).SpellSlots);
        Assert.Equal("Pacto 3.º", row.Label);
        Assert.Contains("descanso corto", row.Detail);
    }

    [Fact]
    public void The_dm_sees_the_slots_in_the_app_note_and_learns_the_field()
    {
        var spent = Lira with { SpellSlotsUsed = [2] };
        var note = SheetBlock.StatusNote([spent, CharacterTests.Bram()])!;
        Assert.Contains("Lira: hp 18/18", note);
        Assert.Contains("| spell slots: 1st 2/4, 2nd 0/2 used", note);
        Assert.DoesNotContain("spell slots", note.Split('\n').Single(l => l.Contains("Bram:")));
        Assert.Contains("pact slots (3rd level) 0/2 used", SpellSlots.DmText(Lira with { Class = "warlock", Level = 5 }));

        // The rule the DM reads at every send, with an example the app reads.
        var rules = DmGuardrails.SheetRules.Replace("\n", "\r\n");
        Assert.Contains("`spell_slots_used`", rules);
        var example = rules.Split("`\"spell_slots_used\": ")[1].Split('`')[0];
        var change = Assert.Single(SheetBlock.Parse($$"""{"name": "Lira", "spell_slots_used": {{example}}}"""));
        Assert.Equal(new Dictionary<int, int> { [1] = 2, [2] = 0 }, change.SpellSlotsUsed);
    }

    [Fact]
    public void The_sheet_draws_a_circle_per_slot_full_while_it_is_there()
    {
        var sheet = new CharacterSheetViewModel(Lira with { SpellSlotsUsed = [1] });

        Assert.True(sheet.HasSpellSlots);
        var first = sheet.SpellSlots[0];
        Assert.Equal("1.º", first.Label);
        Assert.Equal([false, false, false, true], first.Pips.Select(p => p.Spent));
        Assert.Equal("Espacios de 1.º nivel: te quedan 3 de 4 (vuelven con un descanso largo)", first.Detail);
        Assert.False(new CharacterSheetViewModel(CharacterTests.Bram()).HasSpellSlots);

        // The web page gets them as numbers.
        var lobby = LobbySheet.From(sheet);
        Assert.Equal([new LobbySlots("1.º", 4, 1), new LobbySlots("2.º", 2, 0)], lobby.SpellSlots);
        Assert.Null(LobbySheet.From(new CharacterSheetViewModel(CharacterTests.Bram())).SpellSlots);
    }

    [Theory]
    [InlineData(44, HitPointsState.Healthy)]
    [InlineData(23, HitPointsState.Healthy)]
    [InlineData(22, HitPointsState.Wounded)]
    [InlineData(12, HitPointsState.Wounded)]
    [InlineData(11, HitPointsState.Critical)]
    [InlineData(1, HitPointsState.Critical)]
    [InlineData(0, HitPointsState.Down)]
    public void The_hit_points_bar_changes_color_as_they_drop(int hitPoints, HitPointsState state)
    {
        var bram = CharacterTests.Bram();
        Assert.Equal(state, new CharacterSheetViewModel(bram with { CurrentHitPoints = hitPoints }).HitPointsState);
    }

    [Fact]
    public void A_human_dm_types_the_spent_slots_on_the_sheet()
    {
        SheetChange? sent = null;
        var editor = new SheetEditorViewModel(c => { sent = c; return Task.FromResult<string?>(null); });
        editor.Load(Lira with { SpellSlotsUsed = [1] });

        Assert.True(editor.HasSpellSlotRows);
        Assert.Equal(["1.º", "2.º"], editor.SpellSlotRows.Select(r => r.Label));
        Assert.Equal("de 4", editor.SpellSlotRows[0].TotalText);
        Assert.Null(editor.Build());

        editor.SpellSlotRows[1].Used = 5;
        Assert.Equal(2, editor.SpellSlotRows[1].Used);
        var change = editor.Build()!;
        Assert.Equal(new Dictionary<int, int> { [2] = 2 }, change.SpellSlotsUsed);
        Assert.Equal([1, 2], change.ApplyTo(Lira with { SpellSlotsUsed = [1] }).SpellSlotsUsed);

        editor.Load(CharacterTests.Bram());
        Assert.False(editor.HasSpellSlotRows);
    }

    [Fact]
    public void Older_sheets_and_table_lines_load_with_every_slot()
    {
        var old = JsonSerializer.Deserialize<Character>("""{"Name": "Lira", "Race": "elf", "Class": "wizard", "Level": 3, "MaxHitPoints": 18}""")!;
        Assert.Empty(old.SpellSlotsUsed);
        Assert.Equal([4, 2], SpellSlots.Of(old).Select(s => s.Left));
        Assert.Null(JsonSerializer.Deserialize<SheetChange>("""{"Name": "Lira", "HitPoints": 3}""")!.SpellSlotsUsed);

        // A table line keeps the spent slots when it is saved and read back.
        var line = new SheetChange("Lira") { SpellSlotsUsed = new Dictionary<int, int> { [1] = 2 } };
        var back = JsonSerializer.Deserialize<SheetChange>(JsonSerializer.Serialize(line))!;
        Assert.Equal(new Dictionary<int, int> { [1] = 2 }, back.SpellSlotsUsed);
    }
}
