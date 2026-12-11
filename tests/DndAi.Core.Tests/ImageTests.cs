using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The DM's pictures: the block it writes, downloading the engine once, drawing, and showing them in the chat.</summary>
public sealed class ImageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-images-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static readonly ImageModelFile[] SmallFiles =
    [
        new(StableDiffusion.DiffusionModel.Name, "https://models.test/diffusion.gguf", 300),
        new(StableDiffusion.TextEncoder.Name, "https://models.test/llm.gguf", 200),
        new(StableDiffusion.Autoencoder.Name, "https://models.test/ae.safetensors", 100),
    ];

    [Fact]
    public void The_example_in_the_DM_rules_is_a_picture_the_app_reads()
    {
        var rules = DmGuardrails.ImageRules;
        // Windows checks the prompt files out with CRLF.
        var examples = Regex.Matches(rules, "```image\r?\n(?<json>.*?)\r?\n```", RegexOptions.Singleline).Select(m => m.Groups["json"].Value).ToList();
        Assert.Equal(4, ImageBlock.Extract(rules.Replace("\n", "\r\n")).Requests.Count);
        var scene = Assert.Single(ImageBlock.Parse(examples[0]));
        Assert.Equal(ImageKind.Scene, scene.Kind);
        Assert.Equal("El puente de cuerdas", scene.Caption);
        Assert.StartsWith("A frayed rope bridge", scene.Prompt);
        Assert.Equal(["Bram"], scene.Characters);
        var portrait = Assert.Single(ImageBlock.Parse(examples[1]));
        Assert.Equal((ImageKind.Portrait, "Bram"), (portrait.Kind, portrait.Name));
        // The board's map: seen from above, with nobody in it.
        var map = Assert.Single(ImageBlock.Parse(examples[2]));
        Assert.Equal((ImageKind.Map, "La cripta del barón"), (map.Kind, map.Caption));
        // The party's region map: the land around, where the journal's places are pinned.
        var region = Assert.Single(ImageBlock.Parse(examples[3]));
        Assert.Equal((ImageKind.Region, "El valle de Brumafría"), (region.Kind, region.Caption));

        // Sent with every request, after the sheet rules and before the guardrails, so existing campaigns get it.
        var prompt = DmGuardrails.Apply("CAMPAIGN");
        Assert.True(prompt.IndexOf("# Character sheets", StringComparison.Ordinal) < prompt.IndexOf("# Pictures", StringComparison.Ordinal));
        Assert.EndsWith(DmGuardrails.Text.Trim() + "\n", prompt);
    }

    [Fact]
    public void The_block_is_taken_out_of_the_narration()
    {
        var reply = "Llegan al puente.\r\n\r\n```image\r\n{\"kind\":\"portrait\",\"title\":\"Mirela\",\"prompt\":\"An old  elf\\nwoman\"}\r\n```\r\n";
        var (narration, requests) = ImageBlock.Extract(reply);

        Assert.Equal("Llegan al puente.", narration);
        var request = Assert.Single(requests);
        Assert.Equal(new ImageRequest(ImageKind.Portrait, "An old elf woman", "Mirela"), request);
        Assert.Null(request.Name);
        // Only portraits have a name, and only scenes list characters.
        var named = ImageBlock.Parse("""{"kind":"portrait","name":"Mirela","characters":["X"],"prompt":"p"}""").Single();
        Assert.Equal(("Mirela", 0), (named.Name, named.Characters.Count));
        var crowd = ImageBlock.Parse("""{"name":"Nadie","characters":["Bram","bram","Lira","Ana","Tomas","Ugo"],"prompt":"p"}""").Single();
        Assert.Null(crowd.Name);
        Assert.Equal(["Bram", "Lira", "Ana", "Tomas"], crowd.Characters);
        Assert.NotEqual(crowd.Key, (crowd with { Characters = [] }).Key);
        Assert.Equal("Retrato", (request with { Title = null }).Caption);

        // A bad block is hidden and ignored; more than two pictures are too many.
        Assert.Equal(("Nada.", 0), Count(ImageBlock.Extract("Nada.\n```image\n{not json\n```")));
        var many = string.Join("", Enumerable.Range(1, 8).Select(i => $"\n```image\n{{\"prompt\":\"p{i}\"}}\n```"));
        Assert.Equal(ImageBlock.MaxPerReply, ImageBlock.Extract("Mucho." + many).Requests.Count);
        Assert.Equal(2, ImageBlock.Parse("""{"images":[{"prompt":"a"},{"prompt":"b"},{"title":"sin prompt"}]}""").Count);
    }

    private static (string, int) Count((string Narration, IReadOnlyList<ImageRequest> Requests) result) => (result.Narration, result.Requests.Count);

    [Fact]
    public void The_same_request_always_has_the_same_file_and_seed()
    {
        var a = new ImageRequest(ImageKind.Scene, "A castle", "Uno");
        Assert.Equal(a.Key, (a with { Title = "Otro título" }).Key);
        Assert.Equal(a.Seed, new ImageRequest(ImageKind.Scene, "A castle").Seed);
        Assert.NotEqual(a.Key, new ImageRequest(ImageKind.Portrait, "A castle").Key);
        Assert.Matches("^[0-9a-f]{16}$", a.Key);
        Assert.True(a.Seed >= 0);
    }

    [Fact]
    public async Task The_engine_and_model_are_downloaded_once()
    {
        var http = new FakeHttp();
        var installer = new ImageEngineInstaller(_root, new HttpClient(http), _ => long.MaxValue, SmallFiles);
        var messages = new List<string>();

        await installer.EnsureAsync(ImageBackend.Cuda, new SyncProgress(messages.Add));
        await installer.EnsureAsync(ImageBackend.Cuda);

        Assert.True(installer.IsReady(ImageBackend.Cuda));
        Assert.Equal([StableDiffusion.EngineUrl(ImageBackend.Cuda), StableDiffusion.CudaRuntimeUrl, .. SmallFiles.Select(f => f.Url)], http.Requests);
        Assert.Equal("https://github.com/leejet/stable-diffusion.cpp/releases/download/master-940-1da55eb/sd-master-1da55eb-bin-win-cuda12-x64.zip", http.Requests[0]);
        Assert.Equal(Path.Combine(installer.EngineDirectory(ImageBackend.Cuda), "sd-cli.exe"), installer.Executable(ImageBackend.Cuda));
        Assert.True(File.Exists(Path.Combine(installer.EngineDirectory(ImageBackend.Cuda), "cudart64_12.dll")));
        Assert.Contains(messages, m => m.StartsWith("Bajando el motor de imágenes", StringComparison.Ordinal));
        Assert.Contains("Bajando el modelo de imágenes, parte 3 de 3 (0,0 GB, una sola vez)... 100%", messages);
        Assert.Empty(Directory.GetFiles(_root, "*.zip"));

        // The other build needs its own engine but shares the model.
        http.Requests.Clear();
        await installer.EnsureAsync(ImageBackend.Vulkan);
        Assert.Equal([StableDiffusion.EngineUrl(ImageBackend.Vulkan)], http.Requests);
    }

    [Fact]
    public async Task A_cut_download_continues_where_it_stopped()
    {
        var http = new FakeHttp();
        var installer = new ImageEngineInstaller(_root, new HttpClient(http), _ => long.MaxValue, SmallFiles);
        await installer.EnsureAsync(ImageBackend.Vulkan);
        var model = installer.ModelPath(SmallFiles[0]);
        File.Delete(model);
        File.WriteAllBytes(model + ".part", FakeHttp.Body(SmallFiles[0].Url)[..120]);
        http.Requests.Clear();

        await installer.EnsureAsync(ImageBackend.Vulkan);

        Assert.Equal([SmallFiles[0].Url], http.Requests);
        Assert.Equal(120, http.RangeStarts.Single());
        Assert.Equal(FakeHttp.Body(SmallFiles[0].Url), File.ReadAllBytes(model));
        Assert.False(File.Exists(model + ".part"));
    }

    [Fact]
    public async Task Download_problems_are_explained_and_need_room_on_disk()
    {
        var http = new FakeHttp();
        var full = new ImageEngineInstaller(_root, new HttpClient(http), _ => 1_000_000, SmallFiles);
        var error = await Assert.ThrowsAsync<ImageException>(() => full.EnsureAsync(ImageBackend.Cuda));
        Assert.StartsWith("No hay lugar para el motor de imágenes", error.Message);
        Assert.Empty(http.Requests);

        http.Fail = true;
        var installer = new ImageEngineInstaller(_root, new HttpClient(http), _ => long.MaxValue, SmallFiles);
        error = await Assert.ThrowsAsync<ImageException>(() => installer.EnsureAsync(ImageBackend.Cuda));
        Assert.Contains("404", error.Message);
        Assert.Null(installer.Executable(ImageBackend.Cuda));

        // A file that comes out shorter than it should is not taken for the model.
        http.Fail = false;
        http.Short = true;
        error = await Assert.ThrowsAsync<ImageException>(() => installer.EnsureAsync(ImageBackend.Cuda));
        Assert.Contains("incompleta", error.Message);
        Assert.False(installer.IsReady(ImageBackend.Cuda));
    }

    [Fact]
    public async Task The_generator_draws_with_the_model_and_a_fixed_seed()
    {
        var installer = await ReadyInstaller();
        var runner = new FakeCliRunner().Then(request =>
        {
            File.WriteAllText(request.Arguments[^1], "PNG");
            return new ClaudeCliResult(0, "", "");
        });
        var generator = new StableDiffusionGenerator(installer, runner);
        var request = new ImageRequest(ImageKind.Portrait, "An old elf woman with silver braids");
        var output = Path.Combine(_root, "out", "pic.png");

        await generator.GenerateAsync(request, output, ImageBackend.Cuda);

        Assert.Equal("PNG", File.ReadAllText(output));
        var call = Assert.Single(runner.Requests);
        Assert.Equal(installer.Executable(ImageBackend.Cuda), call.Executable);
        string Arg(string name) => call.Arguments[call.Arguments.ToList().IndexOf(name) + 1];
        Assert.Equal(StableDiffusionGenerator.PortraitStyle + request.Prompt, Arg("--prompt"));
        Assert.Equal(installer.ModelPath(StableDiffusion.DiffusionModel), Arg("--diffusion-model"));
        Assert.Equal(installer.ModelPath(StableDiffusion.TextEncoder), Arg("--llm"));
        Assert.Equal(installer.ModelPath(StableDiffusion.Autoencoder), Arg("--vae"));
        Assert.Equal(("640", "832", "4"), (Arg("--width"), Arg("--height"), Arg("--steps")));
        Assert.Equal(request.Seed.ToString(), Arg("--seed"));
        Assert.Contains("--offload-to-cpu", call.Arguments);
        Assert.DoesNotContain("--ref-image", call.Arguments);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "out"), "*.tmp.png"));

        // A scene with portraits to follow passes each one as a reference; a missing file is left out.
        runner.Then(r =>
        {
            File.WriteAllText(r.Arguments[r.Arguments.ToList().IndexOf("--output") + 1], "PNG");
            return new ClaudeCliResult(0, "", "");
        });
        var scene = new ImageRequest(ImageKind.Scene, "Two heroes at a campfire") { Characters = ["Bram", "Lira"] };
        await generator.GenerateAsync(scene, Path.Combine(_root, "out", "scene.png"), ImageBackend.Cuda, [output, Path.Combine(_root, "nope.png")]);
        var withRefs = runner.Requests[^1].Arguments.ToList();
        Assert.Equal(output, withRefs[withRefs.IndexOf("--ref-image") + 1]);
        Assert.Single(withRefs, a => a == "--ref-image");
        Assert.Equal(StableDiffusionGenerator.SceneStyle + StableDiffusionGenerator.ReferenceNote + scene.Prompt, withRefs[withRefs.IndexOf("--prompt") + 1]);

        runner.Fail(1, "loading...", "ggml_cuda_init: failed to initialize CUDA: no CUDA-capable device is detected");
        var error = await Assert.ThrowsAsync<ImageException>(() => generator.GenerateAsync(request, output + "2.png", ImageBackend.Cuda));
        Assert.Contains("Otra placa", error.Message);
        Assert.EndsWith("(ggml_cuda_init: failed to initialize CUDA: no CUDA-capable device is detected)", error.Message);
    }

    [Fact]
    public async Task The_chat_draws_new_pictures_when_turned_on_and_shows_old_ones()
    {
        var campaign = TestData.NewCampaign();
        var old = new ImageRequest(ImageKind.Scene, "An old ruin");
        var missing = new ImageRequest(ImageKind.Scene, "A dark forest", "El bosque");
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("Una ruina.\n" + Block(old))] });
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(Block(missing))] });
        var folder = Path.Combine(_root, "campaign");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, old.Key + ".png"), "PNG");
        var generator = new FakeGenerator();
        var settings = new AppSettings { ImagesEnabled = true, ImageBackend = "vulkan" };
        var dm = new ReplyDm("Se abre la puerta.\n```image\n{\"title\":\"La cripta\",\"prompt\":\"A crypt door\"}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), images: new ImageStudio(generator, () => settings, folder));

        // Replayed replies only show what was already drawn, and a picture alone still gets its entry.
        Assert.Equal(2, chat.Entries.Count);
        Assert.Equal("Una ruina.", chat.Entries[0].Text);
        Assert.Equal(Path.Combine(folder, old.Key + ".png"), chat.Entries[0].Image!.ImagePath);
        Assert.False(chat.Entries[0].Image!.GenerateCommand.CanExecute(null));
        Assert.Equal("", chat.Entries[1].Text);
        Assert.Equal("El bosque", chat.Entries[1].Image!.Caption);
        Assert.True(chat.Entries[1].Image!.ShowsPlaceholder);
        Assert.Empty(generator.Made);

        chat.Input = "Abro la puerta";
        await chat.SendCommand.ExecuteAsync(null);
        var picture = chat.Entries[^1];
        Assert.Equal("Se abre la puerta.", picture.Text);
        await generator.Done;
        Assert.Equal(("A crypt door", ImageBackend.Vulkan), (generator.Made.Single().Request.Prompt, generator.Made.Single().Backend));
        Assert.Equal(picture.Image!.Path, picture.Image.ImagePath);
        Assert.Null(picture.Image.Status);

        // The player can still draw one that was not drawn.
        await chat.Entries[1].Image!.GenerateCommand.ExecuteAsync(null);
        Assert.True(chat.Entries[1].Image!.HasImage);
    }

    [Fact]
    public async Task The_last_drawn_scene_heads_the_chat_and_new_entries_fade_in()
    {
        var campaign = TestData.NewCampaign();
        var ruin = new ImageRequest(ImageKind.Scene, "An old ruin", "La ruina");
        var face = new ImageRequest(ImageKind.Portrait, "A face", "Mara") { Name = "Mara" };
        var forest = new ImageRequest(ImageKind.Scene, "A dark forest", "El bosque");
        var cave = new ImageRequest(ImageKind.Scene, "A cave", "La cueva");
        foreach (var text in new[] { "Una ruina.\n" + Block(ruin), Block(face), Block(forest), Block(cave) })
            campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] });
        var folder = Path.Combine(_root, "scenes");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ruin.Key + ".png"), "PNG");
        File.WriteAllText(Path.Combine(folder, face.Key + ".png"), "PNG");
        var dm = new ReplyDm("Llegan al río.\n```image\n{\"title\":\"El río\",\"prompt\":\"A river\"}\n```");
        var generator = new FakeGenerator();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), images: new ImageStudio(generator, () => new AppSettings(), folder));

        // The last scene that is drawn; a portrait never heads the chat. Nothing replayed fades in.
        Assert.Equal("La ruina", chat.Scene!.Caption);
        Assert.All(chat.Entries, e => Assert.False(e.Appear));

        // The cave is drawn first and stays on top when the older forest is drawn after it.
        await chat.Entries[3].Image!.GenerateCommand.ExecuteAsync(null);
        Assert.Equal("La cueva", chat.Scene!.Caption);
        await chat.Entries[2].Image!.GenerateCommand.ExecuteAsync(null);
        Assert.Equal("La cueva", chat.Scene!.Caption);

        // A new reply's scene takes over once it is drawn (pictures are off, so the player draws it), and both lines fade in.
        chat.Input = "Seguimos";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.Equal("La cueva", chat.Scene!.Caption);
        Assert.True(chat.Entries[^2].Appear);
        Assert.True(chat.Entries[^1].Appear);
        await chat.Entries[^1].Image!.GenerateCommand.ExecuteAsync(null);
        Assert.Equal("El río", chat.Scene!.Caption);
        Assert.True(chat.HasScene);
    }

    [Fact]
    public async Task Party_portraits_go_on_the_sheet_and_into_the_scenes_they_appear_in()
    {
        var bram = new Characters.Character { Name = "Bram Hierro", Race = "human", Class = "fighter" };
        var lira = new Characters.Character { Name = "Lira", Race = "elf", Class = "wizard" };
        var campaign = TestData.NewCampaign();
        campaign.Party.AddRange([bram, lira]);
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("Empieza.")] });
        var generator = new FakeGenerator();
        var folder = Path.Combine(_root, "party");
        var dm = new NotedDm("Los dos llegan al puente.\n```image\n{\"kind\":\"portrait\",\"name\":\"Bram\",\"prompt\":\"A bearded fighter\"}\n```\n"
            + "```image\n{\"characters\":[\"Bram\",\"Lira\"],\"prompt\":\"Two heroes on a rope bridge\"}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), images: new ImageStudio(generator, () => new AppSettings(), folder));

        chat.Input = "Cruzamos";
        await chat.SendCommand.ExecuteAsync(null);

        // The note told the DM who has no portrait yet.
        Assert.Contains("Bram Hierro:", dm.Notes[0]);
        Assert.Equal(2, dm.Notes[0]!.Split("portrait: none").Length - 1);
        var sheet = chat.Party[0];
        Assert.Equal("A bearded fighter", sheet.Portrait!.Request.Prompt);
        Assert.Null(chat.Party[1].Portrait);
        Assert.Equal("", chat.Entries[^1].Text);

        // Drawing the scene draws Bram's portrait first and hands it over; Lira has none, so she is left to the prompt.
        var scene = chat.Entries[^1].Image!;
        await scene.GenerateCommand.ExecuteAsync(null);
        Assert.Equal(["A bearded fighter", "Two heroes on a rope bridge"], generator.Made.Select(m => m.Request.Prompt));
        Assert.Equal([sheet.Portrait.Path], generator.References[1]);
        Assert.True(sheet.Portrait.HasImage);
        chat.Input = "Seguimos";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.Equal(1, dm.Notes[1]!.Split("portrait: none").Length - 1);

        // Reopened, the sheet finds its portrait in the transcript again.
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(dm.Reply)] });
        var reopened = new ChatViewModel(campaign, new FakeDmFactory(() => dm), images: new ImageStudio(generator, () => new AppSettings(), folder));
        Assert.True(reopened.Party[0].Portrait!.HasImage);
        Assert.Equal(reopened.Party[0].Portrait, reopened.Images.PortraitOf("bram hierro"));
        Assert.Null(reopened.Images.PortraitOf("Lira"));
    }

    /// <summary>Answers with the same reply and keeps the app notes it was sent.</summary>
    private sealed class NotedDm(string reply) : IDungeonMaster
    {
        public string Reply => reply;

        public List<string?> Notes { get; } = [];

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            Notes.Add(appNote);
            return Answer();
        }

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }

    [Fact]
    public async Task With_pictures_off_the_chat_waits_for_the_player_and_shows_problems()
    {
        var campaign = TestData.NewCampaign();
        var generator = new FakeGenerator { Error = new ImageException("No pude dibujar la imagen.") };
        var dm = new ReplyDm("Un dragón.\n```image\n{\"kind\":\"portrait\",\"prompt\":\"A red dragon\"}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), images: new ImageStudio(generator, () => new AppSettings(), Path.Combine(_root, "c")));
        chat.Input = "Miro";
        await chat.SendCommand.ExecuteAsync(null);

        var image = chat.Entries[^1].Image!;
        Assert.Empty(generator.Made);
        Assert.True(image.IsPortrait);
        await image.GenerateCommand.ExecuteAsync(null);
        Assert.Equal("No pude dibujar la imagen.", image.Status);
        Assert.False(image.IsGenerating);
        Assert.False(image.HasImage);

        // Without an image engine the chat shows only the caption.
        var bare = new ChatViewModel(campaign, new FakeDmFactory(() => dm));
        Assert.False(bare.Images.IsAvailable);
    }

    [Fact]
    public async Task Settings_keep_the_picture_choice_and_can_draw_a_test()
    {
        Assert.False(new AppSettings().ImagesEnabled);
        var old = JsonSerializer.Deserialize<AppSettings>("""{"theme":"neon","voiceEnabled":false}""", JsonCampaignStore.JsonOptions)!;
        Assert.Equal((false, "cuda"), (old.ImagesEnabled, old.ImageBackend));

        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var generator = new FakeGenerator();
        var test = Path.Combine(_root, "test.png");
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, images: generator, testImagePath: test);
        Assert.True(vm.HasImages);
        Assert.Equal(ImageBackend.Cuda, vm.ImageBackend.Value);
        Assert.Contains("8,1 GB", vm.ImageDownloadText);

        vm.ImageBackend = vm.ImageBackends[1];
        await vm.TestImageCommand.ExecuteAsync(null);
        Assert.Equal(test, vm.TestImage);
        Assert.Equal(ImageBackend.Vulkan, generator.Made.Single().Backend);

        vm.ImagesEnabled = true;
        vm.SaveCommand.Execute(null);
        Assert.Equal((true, "vulkan"), (store.Load().ImagesEnabled, store.Load().ImageBackend));
        Assert.False(new SettingsViewModel(store, keys, () => { }, _ => null).HasImages);
    }

    [Fact]
    public async Task Deleting_a_campaign_deletes_its_pictures()
    {
        var store = new InMemoryCampaignStore();
        var campaign = TestData.NewCampaign();
        await store.SaveAsync(campaign);
        var folder = Path.Combine(_root, campaign.Id.ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.png"), "PNG");
        var settings = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(settings, new ReverseProtector(), () => null);
        var main = new MainViewModel(store, new CampaignFactory(TestData.Content, settings, RulesFolders.Under(_root)), settings, keys,
            new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude", images: new FakeGenerator(), imagesRoot: _root);
        await main.RefreshAsync();

        await main.DeleteCampaignCommand.ExecuteAsync(main.Campaigns.Single());

        Assert.False(Directory.Exists(folder));
    }

    private static string Block(ImageRequest request) =>
        "```image\n" + JsonSerializer.Serialize(new { kind = request.Kind == ImageKind.Portrait ? "portrait" : "scene", title = request.Title, prompt = request.Prompt }) + "\n```";

    private async Task<ImageEngineInstaller> ReadyInstaller()
    {
        var installer = new ImageEngineInstaller(_root, new HttpClient(new FakeHttp()), _ => long.MaxValue, SmallFiles);
        await installer.EnsureAsync(ImageBackend.Cuda);
        return installer;
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    /// <summary>Serves the engine zips and small model files, with ranges, like GitHub and Hugging Face.</summary>
    private sealed class FakeHttp : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public List<long> RangeStarts { get; } = [];

        public bool Fail { get; set; }

        public bool Short { get; set; }

        public static byte[] Body(string url) =>
            SmallFiles.FirstOrDefault(f => f.Url == url) is { } file ? Enumerable.Range(0, (int)file.Bytes).Select(i => (byte)(i % 251)).ToArray() : [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add(url);
            if (Fail)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            byte[] body;
            if (url.EndsWith(".zip", StringComparison.Ordinal))
            {
                using var zip = new MemoryStream();
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var name in url == StableDiffusion.CudaRuntimeUrl ? new[] { "cudart64_12.dll" } : ["sd-cli.exe", "stable-diffusion.dll"])
                    {
                        using var entry = new StreamWriter(archive.CreateEntry(name).Open());
                        entry.Write(name);
                    }
                }
                body = zip.ToArray();
            }
            else
            {
                body = Body(url);
                if (Short)
                    body = body[..(body.Length / 2)];
            }
            var status = HttpStatusCode.OK;
            if (request.Headers.Range?.Ranges.Single().From is { } from)
            {
                RangeStarts.Add(from);
                body = body[(int)from..];
                status = HttpStatusCode.PartialContent;
            }
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }

    private sealed class FakeGenerator : IImageGenerator
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<(ImageRequest Request, ImageBackend Backend)> Made { get; } = [];

        public List<IReadOnlyList<string>> References { get; } = [];

        public ImageException? Error { get; set; }

        /// <summary>Finishes when the first picture is made.</summary>
        public Task Done => _done.Task;

        public Task GenerateAsync(ImageRequest request, string outputPath, ImageBackend backend, IReadOnlyList<string>? references = null,
            IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            if (Error is not null)
                throw Error;
            Made.Add((request, backend));
            References.Add(references ?? []);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllText(outputPath, "PNG");
            _done.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
