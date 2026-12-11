using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Images;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The campaign's gallery: every picture in the order the story showed them, filtered, big, copied or saved.</summary>
public sealed class GalleryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-gallery-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static StoredMessage Dm(string text) => new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] };

    private string Touch(string file)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, file);
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47]);
        return path;
    }

    private ChatViewModel Chat()
    {
        var campaign = TestData.NewCampaign("El faro");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("Empezamos."));
        campaign.Transcript.Add(Dm("""
            El faro se alza en la niebla.
            ```image
            {"kind": "scene", "title": "El faro en la niebla", "prompt": "A lighthouse in the fog"}
            ```
            ```image
            {"kind": "portrait", "name": "Bram", "title": "Bram", "prompt": "A bearded fighter"}
            ```
            """));
        campaign.Transcript.Add(StoredMessage.UserText("Subimos."));
        campaign.Transcript.Add(Dm("""
            La escalera cruje.
            ```image
            {"kind": "scene", "title": "La escalera", "prompt": "A spiral staircase"}
            ```
            ```image
            {"kind": "scene", "title": "La linterna", "prompt": "The lantern room"}
            ```
            """));
        // Drawn: the lighthouse, Bram and the lantern; the staircase never was.
        Touch(new ImageRequest(ImageKind.Scene, "A lighthouse in the fog").Key + ".png");
        Touch(new ImageRequest(ImageKind.Portrait, "A bearded fighter").Key + ".png");
        Touch(new ImageRequest(ImageKind.Scene, "The lantern room").Key + ".png");
        return new ChatViewModel(campaign, new FakeDmFactory(() => null), images: new ImageStudio(null, () => new AppSettings(), _root));
    }

    [Fact]
    public void The_gallery_shows_the_drawn_pictures_in_story_order_once_each()
    {
        var gallery = Chat().Gallery;
        gallery.OpenCommand.Execute(null);

        Assert.True(gallery.IsOpen);
        // Bram's portrait is in a reply and on his sheet: it shows once.
        Assert.Equal(["El faro en la niebla", "Bram", "La linterna"], gallery.Pictures.Select(p => p.Caption));
        Assert.Equal("2 escenas · 1 retrato", gallery.Summary);

        gallery.ShowPortraitsCommand.Execute(null);
        Assert.True(gallery.IsPortraits);
        Assert.Equal(["Bram"], gallery.Pictures.Select(p => p.Caption));
        gallery.ShowScenesCommand.Execute(null);
        Assert.Equal(["El faro en la niebla", "La linterna"], gallery.Pictures.Select(p => p.Caption));
        gallery.ShowAllCommand.Execute(null);
        Assert.Equal(3, gallery.Pictures.Count);
    }

    [Fact]
    public void A_picture_opens_big_and_steps_to_the_next_and_back()
    {
        var gallery = Chat().Gallery;
        gallery.OpenCommand.Execute(null);

        gallery.ViewCommand.Execute(gallery.Pictures[2]);
        Assert.True(gallery.HasSelected);
        Assert.Equal("3 de 3", gallery.Position);
        // Past the last one comes the first.
        gallery.NextCommand.Execute(null);
        Assert.Equal("El faro en la niebla", gallery.Selected!.Caption);
        gallery.PreviousCommand.Execute(null);
        Assert.Equal("La linterna", gallery.Selected!.Caption);

        // Esc goes back to the grid first, then closes.
        gallery.CloseCommand.Execute(null);
        Assert.False(gallery.HasSelected);
        Assert.True(gallery.IsOpen);
        gallery.CloseCommand.Execute(null);
        Assert.False(gallery.IsOpen);
    }

    [Fact]
    public void A_picture_is_saved_where_the_player_chooses_with_its_caption_as_name()
    {
        var gallery = Chat().Gallery;
        gallery.OpenCommand.Execute(null);
        var picture = gallery.Pictures[0];

        Assert.Equal("El faro en la niebla.png", picture.FileName);
        Assert.Equal("La puerta sur.jpg", new GalleryPicture("/x/a.jpg", "La puerta: sur?", false).FileName);
        Assert.Equal("imagen.png", new GalleryPicture("a.png", "  ...  ", false).FileName);
        Assert.DoesNotContain('"', new GalleryPicture("a.png", "El \"Ciervo\" / posada", false).FileName);

        var target = Path.Combine(_root, "copias", "faro.png");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        gallery.SaveCopy(picture, target);
        Assert.True(File.Exists(target));
        Assert.Equal("Guardada como faro.png.", gallery.Status);

        gallery.SaveCopy(picture, Path.Combine(_root, "no-existe", "faro.png"));
        Assert.StartsWith("No se pudo guardar", gallery.Status);
    }

    [Fact]
    public void Without_pictures_the_gallery_says_how_they_come()
    {
        var chat = new ChatViewModel(TestData.NewCampaign("Vacía"), new FakeDmFactory(() => null), images: new ImageStudio(null, () => new AppSettings(), _root));
        chat.Gallery.OpenCommand.Execute(null);

        Assert.False(chat.Gallery.HasPictures);
        Assert.StartsWith("Todavía no hay imágenes", chat.Gallery.Summary);
    }

    [Fact]
    public void A_human_dm_sees_every_picture_of_the_table_with_the_handouts()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram());
        Touch("mapa.png");
        Touch("carta.png");
        Touch("secreto.png");
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "El mapa de la mina\nDetrás, un dibujo.", Image = "mapa.png" });
        campaign.Table.Add(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Text = "📜 Bram recibe una carta.", Handout = new Handout("La carta del capataz", "Vení solo.", "Bram") { Image = "carta.png" } });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Solo para mí", Image = "secreto.png", DmOnly = true });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Se perdió", Image = "borrada.png" });

        var table = new DmTableViewModel(campaign, images: new ImageStudio(null, () => new AppSettings(), _root));
        table.Gallery.OpenCommand.Execute(null);

        Assert.Equal(["El mapa de la mina", "La carta del capataz", "Solo para mí"], table.Gallery.Pictures.Select(p => p.Caption));
        Assert.All(table.Gallery.Pictures, p => Assert.False(p.IsPortrait));
    }

    [Fact]
    public void A_long_line_becomes_a_short_caption()
    {
        Assert.Equal("Primera línea", GalleryViewModel.CaptionOf("\r\n  Primera línea  \r\nsegunda"));
        var caption = GalleryViewModel.CaptionOf(new string('a', 200));
        Assert.Equal(80, caption.Length);
        Assert.EndsWith("…", caption);
    }
}
