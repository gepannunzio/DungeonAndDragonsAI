using DndAi.Core.Campaigns;
using DndAi.Core.Combat;

namespace DndAi.Core.Tests;

public class BestiaryTests
{
    [Theory]
    [InlineData(RulesEdition.Classic2014, 300)]
    [InlineData(RulesEdition.Revised2024, 300)]
    public void ReadsTheSrdCreatures(RulesEdition edition, int atLeast)
    {
        var monsters = Bestiary.For(edition);
        Assert.True(monsters.Count >= atLeast, $"{monsters.Count} creatures");
        Assert.All(monsters, m =>
        {
            Assert.InRange(m.ArmorClass, 5, 30);
            Assert.InRange(m.HitPoints, 1, 800);
            Assert.True(m.Experience >= 0);
        });
    }

    [Fact]
    public void Goblin2014HasItsNumbers()
    {
        var goblin = Bestiary.For(RulesEdition.Classic2014).Single(m => m.Name == "Goblin");
        Assert.Equal(15, goblin.ArmorClass);
        Assert.Equal(7, goblin.HitPoints);
        Assert.Equal(30, goblin.Speed);
        Assert.Equal(2, goblin.Initiative);
        Assert.Equal("1/4", goblin.Challenge);
        Assert.Equal(50, goblin.Experience);
    }

    [Fact]
    public void GoblinWarrior2024HasItsNumbers()
    {
        var goblin = Bestiary.For(RulesEdition.Revised2024).Single(m => m.Name == "Goblin Warrior");
        Assert.Equal(15, goblin.ArmorClass);
        Assert.Equal(10, goblin.HitPoints);
        Assert.Equal(2, goblin.Initiative);
        Assert.Equal(50, goblin.Experience);
    }

    [Fact]
    public void BudgetFollowsTheTable()
    {
        Assert.Equal(20, Bestiary.Budgets().Count);
        Assert.Equal(4 * 75, Bestiary.Budget(1, 4, EncounterDifficulty.Moderate));
        Assert.Equal(3 * 1100, Bestiary.Budget(5, 3, EncounterDifficulty.High));
    }

    [Theory]
    [InlineData(1, 4, EncounterDifficulty.Low)]
    [InlineData(3, 4, EncounterDifficulty.Moderate)]
    [InlineData(10, 5, EncounterDifficulty.High)]
    public void RandomEncounterStaysInTheBudget(int level, int characters, EncounterDifficulty difficulty)
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var encounter = Bestiary.Random(RulesEdition.Revised2024, level, characters, difficulty, new Random(seed));
            Assert.NotEmpty(encounter.Groups);
            Assert.True(encounter.Experience <= encounter.Budget, encounter.Summary);
            Assert.InRange(encounter.Groups.Sum(g => g.Count), 1, Bestiary.MaxCreatures);
        }
    }
}
