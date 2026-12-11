using DndAi.Core.Dice;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class DieSolidTests
{
    private const double Near = 1e-6;

    public static TheoryData<int> Sides => new() { 4, 6, 8, 10, 12, 20 };

    private static void Same(Vec3 expected, Vec3 actual) => Assert.True((expected - actual).Length < 1e-6, $"{expected} ≠ {actual}");

    [Theory]
    [MemberData(nameof(Sides))]
    public void Each_die_is_a_closed_convex_solid_with_every_number_once(int sides)
    {
        var solid = DieSolid.For(sides)!;
        Assert.Equal(sides, solid.Sides);
        Assert.Equal(Enumerable.Range(1, sides), solid.Facets.Select(f => f.Number).Order());
        var corners = solid.Facets.SelectMany(f => f.Corners).ToList();
        // As big as the others: the farthest corner is 1 from the middle.
        Assert.Equal(1, corners.Max(c => c.Length), 6);

        foreach (var facet in solid.Facets)
        {
            Assert.Equal(1, facet.Normal.Length, 6);
            var plane = facet.Normal.Dot(facet.Corners[0]);
            // Flat, looking outward, and no corner of the die beyond it.
            Assert.All(facet.Corners, c => Assert.Equal(plane, facet.Normal.Dot(c), 6));
            Assert.True(plane > 0);
            Assert.All(corners, c => Assert.True(facet.Normal.Dot(c) <= plane + Near));
            // Counterclockwise seen from outside, which is the front of a triangle for a 3D view.
            for (var i = 0; i < facet.Corners.Count; i++)
            {
                var a = facet.Corners[i];
                var b = facet.Corners[(i + 1) % facet.Corners.Count];
                var c = facet.Corners[(i + 2) % facet.Corners.Count];
                Assert.True((b - a).Cross(c - b).Dot(facet.Normal) > 0);
            }
            // The number's top lies on the face.
            Assert.Equal(0, facet.Up.Dot(facet.Normal), 6);
            Assert.All(facet.Texture, t => Assert.True(t.U is >= 0 and <= 1 && t.V is >= 0 and <= 1));
            Assert.InRange(facet.NumberSize, 0.3, 1);
        }

        // Every edge is shared by exactly two faces: nothing is missing.
        var edges = solid.Facets
            .SelectMany(f => f.Corners.Select((c, i) => (A: c, B: f.Corners[(i + 1) % f.Corners.Count])))
            .ToList();
        Assert.All(edges, e => Assert.Single(edges, o => (o.A - e.B).Length < Near && (o.B - e.A).Length < Near));
    }

    [Theory]
    [InlineData(4, 3)]
    [InlineData(6, 4)]
    [InlineData(8, 3)]
    [InlineData(10, 4)]
    [InlineData(12, 5)]
    [InlineData(20, 3)]
    public void Each_die_has_the_faces_of_its_shape(int sides, int corners) =>
        Assert.All(DieSolid.For(sides)!.Facets, f => Assert.Equal(corners, f.Corners.Count));

    [Theory]
    [MemberData(nameof(Sides))]
    public void Opposite_faces_add_up_like_on_real_dice(int sides)
    {
        var solid = DieSolid.For(sides)!;
        foreach (var facet in solid.Facets)
        {
            var opposite = solid.Facets.SingleOrDefault(f => (f.Normal + facet.Normal).Length < Near);
            if (sides == 4)
                Assert.Null(opposite);
            else
                Assert.Equal(sides + 1, facet.Number + opposite!.Number);
        }
    }

    [Theory]
    [MemberData(nameof(Sides))]
    public void Resting_shows_the_number_to_whoever_looks_and_upright(int sides)
    {
        var solid = DieSolid.For(sides)!;
        foreach (var facet in solid.Facets)
        {
            var rest = solid.Resting(facet.Number);
            Same(Vec3.UnitZ, rest.Apply(facet.Normal));
            Same(Vec3.UnitY, rest.Apply(facet.Up));
            // A turn keeps the die whole.
            Assert.All(facet.Corners, c => Assert.Equal(c.Length, rest.Apply(c).Length, 6));
        }
    }

    [Fact]
    public void Turns_go_one_after_the_other()
    {
        Same(Vec3.UnitY, Rotation.About(Vec3.UnitZ, 90).Apply(Vec3.UnitX));
        Same(Vec3.UnitZ, Rotation.About(Vec3.UnitZ, 90).Then(Rotation.About(Vec3.UnitX, 90)).Apply(Vec3.UnitX));
        Same(Vec3.UnitZ, Rotation.Between(-Vec3.UnitZ, Vec3.UnitZ).Apply(-Vec3.UnitZ));
        Same(new Vec3(0.6, 0.8, 0), Rotation.Between(Vec3.UnitX, new Vec3(3, 4, 0)).Apply(Vec3.UnitX));
    }

    [Fact]
    public async Task The_tray_rolls_solid_dice_unless_they_cannot_show_what_fell()
    {
        var tray = new DiceTrayViewModel(new DiceRoller(_ => 4), _ => { }, _ => Task.CompletedTask);
        Assert.True(tray.CanShowSolids);
        var changed = new List<string?>();
        tray.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        tray.SelectDieCommand.Execute(100);
        Assert.False(tray.CanShowSolids);
        Assert.Contains(nameof(DiceTrayViewModel.CanShowSolids), changed);

        // Three d6 rolled here land on their numbers; a total typed in for them is drawn flat.
        tray.SelectDieCommand.Execute(6);
        tray.AddDieCommand.Execute(null);
        tray.AddDieCommand.Execute(null);
        await tray.RollCommand.ExecuteAsync(null);
        Assert.True(tray.CanShowSolids);
        tray.ManualResult = "11";
        tray.UseManualResultCommand.Execute(null);
        Assert.False(tray.CanShowSolids);
    }

    [Fact]
    public void Solid_dice_come_with_the_visual_effects_and_old_settings_have_them()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"VisualEffects":true}""")!;
        Assert.True(old.Dice3D);
        Assert.True(Appearance.From(old).SolidDice);
        Assert.False(Appearance.From(old with { VisualEffects = false }).SolidDice);

        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var applied = new List<Appearance>();
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add) { Dice3D = false };
        Assert.False(applied[^1].SolidDice);
        vm.SaveCommand.Execute(null);
        Assert.False(store.Load().Dice3D);
        Assert.False(Appearance.From(store.Load()).SolidDice);
    }

    [Fact]
    public void The_tray_shows_solids_only_for_what_a_die_can_show()
    {
        Assert.True(DieSolid.CanShow([new DieFace(20, "17"), new DieFace(20, "3", Kept: false)]));
        Assert.True(DieSolid.CanShow([new DieFace(10, "10")]));
        // A d100, a total typed in for several dice, and nothing at all are drawn flat.
        Assert.False(DieSolid.CanShow([new DieFace(100, "57")]));
        Assert.False(DieSolid.CanShow([new DieFace(6, "11")]));
        Assert.False(DieSolid.CanShow([new DieFace(6, "0")]));
        Assert.False(DieSolid.CanShow([]));
        Assert.Null(DieSolid.For(100));
        Assert.Same(DieSolid.For(20), DieSolid.For(20));
    }
}
