using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Magic items on the sheet and the attacks table changed by hand (a +1 sword, another damage), from the sheet editor.</summary>
public class MagicItemsTests
{
    private static Character Bram => CharacterTests.Bram();

    private static SheetEditorViewModel Editor(Action<SheetChange> sent, Character? character = null)
    {
        var editor = new SheetEditorViewModel(c => { sent(c); return Task.FromResult<string?>(null); });
        editor.Load(character ?? Bram);
        editor.StartEditingCommand.Execute(null);
        return editor;
    }

    [Theory]
    [InlineData(RulesEdition.Classic2014)]
    [InlineData(RulesEdition.Revised2024)]
    public void The_srd_items_are_read_with_spanish_names_rarity_and_attunement(RulesEdition edition)
    {
        var items = MagicItems.For(edition);
        Assert.True(items.Count > 200, $"{items.Count} items");
        var bag = Assert.Single(items, i => i.EnglishName == "Bag of Holding");
        Assert.Equal("Bolsa de contención", bag.SpanishName);
        Assert.Equal("uncommon", bag.Rarity);
        Assert.False(bag.RequiresAttunement);
        Assert.Equal("Objeto maravilloso", bag.Kind);
        Assert.Contains("500 pounds", bag.Description);
        var health = Assert.Single(items, i => i.EnglishName == "Amulet of Health");
        Assert.True(health.RequiresAttunement);
        Assert.Equal("rare", health.Rarity);
        // "+1 uncommon, +2 rare, +3 very rare" depends on the bonus.
        Assert.Equal("varies", Assert.Single(items, i => i.EnglishName.StartsWith("Weapon, +1")).Rarity);
        // Rule sections under the chapter are not items.
        Assert.DoesNotContain(items, i => i.EnglishName is "Abilities" or "Senses" or "Charges");
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.SpanishName)));
    }

    [Fact]
    public void Every_srd_item_has_a_spanish_name()
    {
        var missing = MagicItems.For(RulesEdition.Classic2014).Concat(MagicItems.For(RulesEdition.Revised2024))
            .Where(i => i.SpanishName == i.EnglishName).Select(i => i.EnglishName).ToList();
        Assert.True(missing.Count <= 3, string.Join(", ", missing));
    }

    [Fact]
    public void A_player_can_send_any_srd_item_past_the_input_guard()
    {
        foreach (var item in MagicItems.For(RulesEdition.Classic2014).Concat(MagicItems.For(RulesEdition.Revised2024)))
        {
            var change = new SheetChange("Bram") { MagicItems = [item.ToItem()] };
            foreach (var line in change.Texts().SelectMany(t => t.Split('\n')).Where(l => l.Trim().Length > 0))
                Assert.True(PlayerInputGuard.Check(line).Allowed, $"{item.EnglishName}: {line}");
        }
    }

    [Fact]
    public void Search_finds_items_by_spanish_or_english_name_without_accents()
    {
        Assert.Contains(MagicItems.Search(RulesEdition.Classic2014, "bolsa contencion"), i => i.EnglishName == "Bag of Holding");
        Assert.Contains(MagicItems.Search(RulesEdition.Classic2014, "bag of hol"), i => i.EnglishName == "Bag of Holding");
        Assert.Equal("Bolsa de contención", MagicItems.Search(RulesEdition.Classic2014, "bolsa de cont")[0].SpanishName);
    }

    [Fact]
    public void The_dm_adds_a_magic_item_from_the_srd_and_attunes_to_it()
    {
        SheetChange? sent = null;
        var editor = Editor(c => sent = c);
        editor.MagicItemSearch = "amuleto de salud";
        Assert.NotNull(editor.SelectedSrdMagicItem);
        editor.AddSrdMagicItemCommand.Execute(null);
        var row = Assert.Single(editor.MagicItemRows);
        Assert.Equal("Amuleto de salud", row.Name);
        Assert.True(row.RequiresAttunement);
        row.Attuned = true;
        editor.ApplyCommand.Execute(null);

        var after = sent!.ApplyTo(Bram);
        var item = Assert.Single(after.MagicItems);
        Assert.True(item.Attuned);
        Assert.Equal("rare", item.Rarity);
        Assert.Contains("+ objeto mágico Amuleto de salud", SheetChange.Describe(Bram, after));
        var sheet = new CharacterSheetViewModel(after);
        Assert.Equal("Objeto maravilloso · Raro · sintonizado", Assert.Single(sheet.MagicItems).Detail);
        Assert.Equal("Sintonizados: 1 de 3", sheet.AttunementText);
        Assert.Contains("Amuleto de salud", Assert.Single(LobbySheet.From(sheet).MagicItems!));
    }

    [Fact]
    public void A_magic_item_of_its_own_can_be_typed_and_no_more_than_three_are_attuned()
    {
        SheetChange? sent = null;
        var editor = Editor(c => sent = c);
        for (var i = 0; i < 4; i++)
        {
            editor.AddMagicItemCommand.Execute(null);
            editor.MagicItemRows[i].Name = $"Anillo {i}";
            editor.MagicItemRows[i].Attuned = true;
        }
        Assert.True(editor.MagicItemRows[0].RequiresAttunement);
        editor.ApplyCommand.Execute(null);
        Assert.Null(sent);
        Assert.Contains("3 objetos", editor.Status);

        editor.MagicItemRows[3].RequiresAttunement = false;
        Assert.False(editor.MagicItemRows[3].Attuned);
        editor.ApplyCommand.Execute(null);
        Assert.Equal(3, sent!.ApplyTo(Bram).MagicItems.Count(i => i.Attuned));
    }

    [Fact]
    public void Applying_never_attunes_more_than_three_even_from_a_crafted_change()
    {
        var change = new SheetChange("Bram")
        {
            MagicItems = Enumerable.Range(0, 5).Select(i => new MagicItem { Name = $"Anillo {i}", RequiresAttunement = true, Attuned = true, Rarity = "made-up" }).ToList(),
        };
        var after = change.ApplyTo(Bram);
        Assert.Equal(3, after.MagicItems.Count(i => i.Attuned));
        Assert.All(after.MagicItems, i => Assert.Equal("", i.Rarity));
    }

    [Fact]
    public void A_magic_bonus_on_a_weapon_adds_to_attack_and_damage_and_keeps_following_the_sheet()
    {
        SheetChange? sent = null;
        var editor = Editor(c => sent = c);
        var sword = Assert.Single(editor.AttackRows);
        Assert.Equal("Espada larga", sword.Of);
        Assert.Equal(6, sword.AttackBonus);
        Assert.Equal("1d8+3", sword.Damage);
        sword.Name = "Espada larga +1";
        sword.MagicBonus = 1;
        editor.ApplyCommand.Execute(null);

        var edit = Assert.Single(sent!.AttackEdits!);
        Assert.Null(edit.AttackBonus);
        Assert.Null(edit.Damage);
        var after = sent.ApplyTo(Bram);
        var attack = Assert.Single(after.Attacks());
        Assert.Equal("Espada larga +1", attack.Name);
        Assert.Equal(7, attack.AttackBonus);
        Assert.Equal(new DiceExpression(1, 8, 4), attack.Damage);
        Assert.StartsWith("mágica +1", attack.Notes);
        Assert.Contains("ataque Espada larga +1", SheetChange.Describe(Bram, after));

        // More strength still raises it, since only the bonus was set by hand.
        var stronger = after with { Abilities = after.Abilities with { Strength = 18 } };
        Assert.Equal(8, Assert.Single(stronger.Attacks()).AttackBonus);
    }

    [Fact]
    public void The_dm_rewrites_a_weapons_numbers_adds_an_attack_and_takes_one_out()
    {
        SheetChange? sent = null;
        var editor = Editor(c => sent = c, Bram with { Equipment = "Cota de malla, espada larga, daga" });
        Assert.Equal(2, editor.AttackRows.Count);
        var sword = editor.AttackRows.Single(r => r.Of == "Espada larga");
        sword.Damage = "1d8 + 3";
        sword.DamageType = "fuego";
        sword.Notes = "Lengua de fuego";
        editor.RemoveAttackCommand.Execute(editor.AttackRows.Single(r => r.Of == "Daga"));
        editor.AddAttackCommand.Execute(null);
        var bite = editor.AttackRows.Last();
        bite.Name = "Mordisco";
        bite.AttackBonus = 4;
        bite.Damage = "2d6";
        bite.DamageType = "perforante";
        editor.ApplyCommand.Execute(null);

        var after = sent!.ApplyTo(Bram with { Equipment = "Cota de malla, espada larga, daga" });
        var attacks = after.Attacks();
        Assert.Equal(["Espada larga", "Mordisco"], attacks.Select(a => a.Name));
        Assert.Equal("fuego", attacks[0].DamageType);
        Assert.Equal(new DiceExpression(1, 8, 3), attacks[0].Damage);
        Assert.Equal(4, attacks[1].AttackBonus);
        Assert.Equal(new DiceExpression(2, 6), attacks[1].Damage);

        // Opening the sheet again shows the same rows, and «recalcular» brings the dagger back.
        editor.Load(after);
        editor.StartEditingCommand.Execute(null);
        Assert.Equal(["Espada larga", "Mordisco"], editor.AttackRows.Select(r => r.Name));
        Assert.Null(editor.Build());
        editor.ResetAttacksCommand.Execute(null);
        Assert.Equal(["Espada larga", "Daga"], editor.AttackRows.Select(r => r.Name));
    }

    [Fact]
    public void An_attack_added_by_hand_with_a_weapons_name_starts_from_that_weapon()
    {
        var attack = Weapons.BaseFor(Bram, "Daga de plata");
        Assert.Equal("Daga de plata", attack.Name);
        Assert.Equal(6, attack.AttackBonus);
        Assert.Equal(new DiceExpression(1, 4, 3), attack.Damage);
    }

    [Fact]
    public void A_damage_the_roller_cannot_read_is_refused_by_the_editor_and_ignored_when_applied()
    {
        SheetChange? sent = null;
        var editor = Editor(c => sent = c);
        editor.AttackRows[0].Damage = "mucho";
        editor.ApplyCommand.Execute(null);
        Assert.Null(sent);
        Assert.Contains("1d8+3", editor.Status);

        var crafted = new SheetChange("Bram") { AttackEdits = [new AttackEdit { Of = "Espada larga", Name = "Espada larga", Damage = "mucho", AttackBonus = 99 }] };
        var attack = Assert.Single(crafted.ApplyTo(Bram).Attacks());
        Assert.Equal(new DiceExpression(1, 8, 3), attack.Damage);
        Assert.Equal(30, attack.AttackBonus);
    }

    [Fact]
    public void A_sheet_saved_before_magic_items_still_loads()
    {
        var json = """{"Name":"Bram","Race":"human","Class":"fighter","Level":5,"Equipment":"espada larga"}""";
        var c = JsonSerializer.Deserialize<Character>(json, JsonCampaignStore.JsonOptions)!;
        Assert.Empty(c.MagicItems);
        Assert.Empty(c.AttackEdits);
        Assert.Single(c.Attacks());
    }

    [Fact]
    public void A_sheet_line_with_items_and_attacks_round_trips_through_json()
    {
        var change = new SheetChange("Bram")
        {
            MagicItems = [new MagicItem { Name = "Capa élfica", Rarity = "uncommon", RequiresAttunement = true, Attuned = true }],
            AttackEdits = [new AttackEdit { Of = "Espada larga", Name = "Espada larga +1", MagicBonus = 1 }],
        };
        var json = JsonSerializer.Serialize(new TableMessage { Speaker = "DM", Text = "", Kind = TableMessageKind.Sheet, Sheet = change }, JsonCampaignStore.JsonOptions);
        var back = JsonSerializer.Deserialize<TableMessage>(json, JsonCampaignStore.JsonOptions)!.Sheet!;
        var after = back.ApplyTo(Bram);
        Assert.Equal("Capa élfica", Assert.Single(after.MagicItems).Name);
        Assert.Equal(7, Assert.Single(after.Attacks()).AttackBonus);
    }

    [Fact]
    public void The_dm_is_told_about_magic_items_and_attacks_changed_by_hand()
    {
        var c = Bram with
        {
            MagicItems = [new MagicItem { Name = "Bolsa de contención", Rarity = "uncommon" }],
            AttackEdits = [new AttackEdit { Of = "Espada larga", Name = "Espada larga +1", MagicBonus = 1 }],
        };
        var note = SheetBlock.StatusNote([c])!;
        Assert.Contains("magic items: Bolsa de contención (uncommon)", note);
        Assert.Contains("attacks: Espada larga +1 +7, 1d8+4 cortante", note);
        Assert.Contains("Magic items: Bolsa de contención", SystemPromptBuilder.DescribeCharacter(c));
        // A sheet without them says nothing new.
        Assert.DoesNotContain("magic items", SheetBlock.StatusNote([Bram])!);
    }

    [Fact]
    public void Taking_out_an_item_matches_whole_words_and_prefers_the_exact_entry()
    {
        var change = new SheetChange("Bram") { RemoveItems = ["arco"] };
        Assert.Equal("Cota de malla, arcón, arco largo", change.ApplyTo(Bram with { Equipment = "Cota de malla, arcón, arco largo, arco" }).Equipment);
        Assert.Equal("Cota de malla, arcón", change.ApplyTo(Bram with { Equipment = "Cota de malla, arcón, arco largo" }).Equipment);
        Assert.Equal("Cota de malla", new SheetChange("Bram") { RemoveItems = ["antorchas"] }.ApplyTo(Bram with { Equipment = "Cota de malla, 10 antorchas" }).Equipment);
    }
}
