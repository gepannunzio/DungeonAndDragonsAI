using DndAi.Core.Dice;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public sealed class DiceTests
{
    /// <summary>A roller that returns the given faces in order.</summary>
    private static DiceRoller Faces(params int[] faces)
    {
        var queue = new Queue<int>(faces);
        return new DiceRoller(_ => queue.Dequeue());
    }

    [Theory]
    [InlineData("d20", 1, 20, 0, null, "d20")]
    [InlineData("1d20+5", 1, 20, 5, null, "d20+5")]
    [InlineData(" 2D6 - 1 ", 2, 6, -1, null, "2d6-1")]
    [InlineData("4d6kh3", 4, 6, 0, 3, "4d6kh3")]
    [InlineData("d100", 1, 100, 0, null, "d100")]
    public void Expressions_parse_and_print(string text, int count, int sides, int modifier, int? keep, string printed)
    {
        var expression = DiceExpression.Parse(text);

        Assert.Equal(new DiceExpression(count, sides, modifier, keep), expression);
        Assert.Equal(printed, expression.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("20")]
    [InlineData("d1")]
    [InlineData("0d6")]
    [InlineData("3d6kh4")]
    [InlineData("d20+")]
    [InlineData("d20 plus 3")]
    public void Bad_expressions_are_rejected(string text)
    {
        Assert.False(DiceExpression.TryParse(text, out _));
    }

    [Fact]
    public void Rolls_add_the_modifier_and_keep_the_highest()
    {
        var sum = Faces(3, 5).Roll(DiceExpression.Parse("2d6+2"));
        var keep = Faces(1, 6, 4, 2).Roll(DiceExpression.Parse("4d6kh3"));

        Assert.Equal(10, sum.Total);
        Assert.Equal("2d6+2 = 10 (3+5+2)", sum.Describe());
        Assert.Equal(12, keep.Total);
        Assert.Equal("4d6kh3 = 12 ([1, 6, 4, 2] → 6+4+2)", keep.Describe());
    }

    [Fact]
    public void Advantage_keeps_the_higher_d20_and_disadvantage_the_lower()
    {
        var advantage = Faces(7, 15).Roll(DiceExpression.Parse("d20+3"), RollMode.Advantage);
        var disadvantage = Faces(7, 15).Roll(DiceExpression.Parse("d20+3"), RollMode.Disadvantage);
        var ignored = Faces(2, 3).Roll(DiceExpression.Parse("2d6"), RollMode.Advantage);

        Assert.Equal(18, advantage.Total);
        Assert.Equal("Sigilo: d20+3 con ventaja = 18 ([7, 15] → 15+3)", advantage.Describe("Sigilo"));
        Assert.Equal(10, disadvantage.Total);
        Assert.Equal(RollMode.Normal, ignored.Mode);
        Assert.Equal(5, ignored.Total);
    }

    [Fact]
    public void Natural_twenties_and_ones_are_called_out()
    {
        Assert.Equal("d20+2 = 22 (20+2, ¡20 natural!)", Faces(20).Roll(DiceExpression.Parse("d20+2")).Describe());
        Assert.Equal("d20 = 1 (1, 1 natural)", Faces(1).Roll(DiceExpression.Parse("d20")).Describe());
        Assert.Equal("d20 = 12", Faces(12).Roll(DiceExpression.Parse("d20")).Describe());
    }

    [Fact]
    public void Manual_rolls_say_they_came_from_real_dice()
    {
        var roll = DiceRoller.Manual(DiceExpression.Parse("d20+4"), 17);

        Assert.Equal(17, roll.Total);
        Assert.Equal("Ataque: d20+4 = 17 (dado físico)", roll.Describe("Ataque"));
    }

    [Fact]
    public async Task The_tray_tumbles_through_frames_then_hands_the_result_to_the_chat()
    {
        var sent = new List<string>();
        var faces = new List<string>();
        var delays = 0;
        var tray = new DiceTrayViewModel(new DiceRoller(s => s), sent.Add, _ => { delays++; return Task.CompletedTask; });
        tray.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(tray.Face)) faces.Add(tray.Face); };

        tray.SelectDieCommand.Execute(8);
        tray.AddDieCommand.Execute(null);
        tray.IncreaseModifierCommand.Execute(null);
        await tray.RollCommand.ExecuteAsync(null);

        Assert.Equal(DiceTrayViewModel.AnimationFrames, delays);
        Assert.Equal("16", faces[^1]);
        Assert.Equal(["🎲 2d8+1 = 17 (8+8+1)"], sent);
        Assert.False(tray.IsRolling);
    }

    [Fact]
    public async Task Advantage_resets_after_a_roll_and_only_applies_to_one_d20()
    {
        var sent = new List<string>();
        var tray = new DiceTrayViewModel(Faces(Enumerable.Repeat(9, DiceTrayViewModel.AnimationFrames).Concat([4, 17]).ToArray()), sent.Add, _ => Task.CompletedTask);
        tray.Mode = tray.ModeOptions[1];

        await tray.RollCommand.ExecuteAsync(null);

        Assert.Equal("🎲 d20 con ventaja = 17 ([4, 17] → 17)", sent.Single());
        Assert.Equal(RollMode.Normal, tray.Mode.Value);
        tray.AddDieCommand.Execute(null);
        Assert.False(tray.CanUseMode);
    }

    [Fact]
    public void A_manual_result_outside_the_possible_range_is_refused()
    {
        var sent = new List<string>();
        var tray = new DiceTrayViewModel(new DiceRoller(), sent.Add, _ => Task.CompletedTask);
        tray.IncreaseModifierCommand.Execute(null);
        tray.IncreaseModifierCommand.Execute(null);

        tray.ManualResult = "25";
        tray.UseManualResultCommand.Execute(null);
        Assert.Equal("Con d20+2 el total va de 3 a 22.", tray.Error);
        Assert.Empty(sent);

        tray.ManualResult = "14";
        tray.UseManualResultCommand.Execute(null);
        Assert.Null(tray.Error);
        Assert.Equal("🎲 d20+2 = 14 (dado físico)", sent.Single());
        Assert.Equal("12", tray.Face);
        Assert.Equal("", tray.ManualResult);
    }
}
