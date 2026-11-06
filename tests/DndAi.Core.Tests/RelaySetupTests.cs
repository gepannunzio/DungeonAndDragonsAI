using System.Net;
using System.Text.Json.Nodes;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class RelaySetupTests
{
    private const string Token = "abcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>A small stand-in for Cloudflare's API: one account, maybe a server already published, maybe no subdomain yet.</summary>
    private sealed class FakeCloudflare : HttpMessageHandler
    {
        public string? MigrationTag { get; init; }
        /// <summary>The server was made already but the list does not say its migration: Cloudflare refuses a second one.</summary>
        public bool RefusesMigration { get; init; }
        public int Uploads { get; private set; }
        public string? Subdomain { get; set; } = "ana";
        public HttpStatusCode AccountsStatus { get; init; } = HttpStatusCode.OK;
        /// <summary>The token may read its memberships but not list accounts.</summary>
        public bool MembershipsOnly { get; init; }
        public List<string> Calls { get; } = [];
        public string? Metadata { get; private set; }
        public string? Script { get; private set; }
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.Replace("/client/v4", "");
            Calls.Add($"{request.Method} {path}");
            Authorization = request.Headers.Authorization?.ToString();
            switch (request.Method.Method, path)
            {
                case ("GET", "/accounts"):
                    return AccountsStatus == HttpStatusCode.OK
                        ? Ok(new JsonArray(new JsonObject { ["id"] = "acc1", ["name"] = "Ana" }))
                        : new HttpResponseMessage(AccountsStatus) { Content = new StringContent("""{"success":false,"errors":[{"code":10000,"message":"Authentication error"}]}""") };
                case ("GET", "/memberships"):
                    return MembershipsOnly
                        ? Ok(new JsonArray(new JsonObject { ["id"] = "m1", ["account"] = new JsonObject { ["id"] = "acc1", ["name"] = "Ana" } }))
                        : new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("""{"success":false,"errors":[{"code":9109,"message":"Unauthorized to access requested resource"}]}""") };
                case ("GET", "/accounts/acc1/workers/scripts"):
                    return Ok(MigrationTag is null ? new JsonArray() : new JsonArray(new JsonObject { ["id"] = "dndai-relay", ["migration_tag"] = MigrationTag }));
                case ("PUT", "/accounts/acc1/workers/scripts/dndai-relay"):
                    var form = (MultipartFormDataContent)request.Content!;
                    foreach (var part in form)
                    {
                        var name = part.Headers.ContentDisposition!.Name!.Trim('"');
                        if (name == "metadata")
                            Metadata = await part.ReadAsStringAsync(cancellationToken);
                        else if (name == "worker.js" && part.Headers.ContentType!.MediaType == "application/javascript+module")
                            Script = await part.ReadAsStringAsync(cancellationToken);
                    }
                    Uploads++;
                    if (RefusesMigration && JsonNode.Parse(Metadata!)!["migrations"] is not null)
                        return new HttpResponseMessage(HttpStatusCode.BadRequest)
                        {
                            Content = new StringContent("""{"success":false,"errors":[{"code":10079,"message":"Cannot apply new-sqlite-class migration to class 'Room' that is already depended on by existing Durable Objects"}]}"""),
                        };
                    return Ok(new JsonObject { ["id"] = "dndai-relay" });
                case ("GET", "/accounts/acc1/workers/subdomain"):
                    return Subdomain is null
                        ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"success":false,"errors":[{"code":10007,"message":"no subdomain"}]}""") }
                        : Ok(new JsonObject { ["subdomain"] = Subdomain });
                case ("PUT", "/accounts/acc1/workers/subdomain"):
                    Subdomain = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!["subdomain"]!.GetValue<string>();
                    return Ok(new JsonObject { ["subdomain"] = Subdomain });
                case ("POST", "/accounts/acc1/workers/scripts/dndai-relay/subdomain"):
                    return Ok(new JsonObject { ["enabled"] = true });
                default:
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private static HttpResponseMessage Ok(JsonNode result) =>
            new(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["success"] = true, ["result"] = result }.ToJsonString()) };
    }

    [Fact]
    public async Task The_app_publishes_the_room_server_and_turns_on_its_address()
    {
        var cloudflare = new FakeCloudflare();
        var deployer = new CloudflareRelayDeployer(new HttpClient(cloudflare));
        var steps = new List<string>();

        var url = await deployer.DeployAsync("  " + Token + " ", new Sync(steps));

        Assert.Equal("https://dndai-relay.ana.workers.dev", url);
        Assert.Equal("Bearer " + Token, cloudflare.Authorization);
        var metadata = JsonNode.Parse(cloudflare.Metadata!)!;
        Assert.Equal("worker.js", metadata["main_module"]!.GetValue<string>());
        Assert.Equal("ROOMS", metadata["bindings"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Room", metadata["bindings"]![0]!["class_name"]!.GetValue<string>());
        Assert.Equal("v1", metadata["migrations"]!["new_tag"]!.GetValue<string>());
        Assert.Equal("Room", metadata["migrations"]!["new_sqlite_classes"]![0]!.GetValue<string>());
        Assert.Contains("export class Room", cloudflare.Script);
        Assert.Contains("POST /accounts/acc1/workers/scripts/dndai-relay/subdomain", cloudflare.Calls);
        Assert.Equal("Listo.", steps[^1]);
    }

    [Fact]
    public void The_embedded_server_matches_wrangler_toml()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var toml = File.ReadAllText(Path.Combine(root, "relay", "wrangler.toml"));

        Assert.Equal(File.ReadAllText(Path.Combine(root, "relay", "worker.js")), CloudflareRelayDeployer.WorkerScript());
        Assert.Contains($"name = \"{CloudflareRelayDeployer.ScriptName}\"", toml);
        Assert.Contains($"compatibility_date = \"{CloudflareRelayDeployer.CompatibilityDate}\"", toml);
        Assert.Contains($"tag = \"{CloudflareRelayDeployer.MigrationTag}\"", toml);
    }

    [Fact]
    public async Task Publishing_again_updates_the_server_without_making_its_rooms_twice()
    {
        var cloudflare = new FakeCloudflare { MigrationTag = "v1" };

        await new CloudflareRelayDeployer(new HttpClient(cloudflare)).DeployAsync(Token);

        Assert.Null(JsonNode.Parse(cloudflare.Metadata!)!["migrations"]);
    }

    [Fact]
    public async Task A_server_made_before_is_updated_even_when_cloudflare_does_not_list_its_migration()
    {
        var cloudflare = new FakeCloudflare { RefusesMigration = true };

        var url = await new CloudflareRelayDeployer(new HttpClient(cloudflare)).DeployAsync(Token);

        Assert.Equal("https://dndai-relay.ana.workers.dev", url);
        Assert.Equal(2, cloudflare.Uploads);
        Assert.Null(JsonNode.Parse(cloudflare.Metadata!)!["migrations"]);
    }

    [Fact]
    public async Task A_token_that_cannot_list_accounts_finds_its_account_in_its_memberships()
    {
        var cloudflare = new FakeCloudflare { AccountsStatus = HttpStatusCode.Forbidden, MembershipsOnly = true };

        Assert.Equal("https://dndai-relay.ana.workers.dev", await new CloudflareRelayDeployer(new HttpClient(cloudflare)).DeployAsync(Token));
        Assert.Contains("GET /memberships", cloudflare.Calls);
    }

    [Fact]
    public async Task A_new_account_without_a_workers_address_gets_one()
    {
        var cloudflare = new FakeCloudflare { Subdomain = null };

        var url = await new CloudflareRelayDeployer(new HttpClient(cloudflare)).DeployAsync(Token);

        Assert.StartsWith("dndai-", cloudflare.Subdomain);
        Assert.Equal($"https://dndai-relay.{cloudflare.Subdomain}.workers.dev", url);
    }

    [Fact]
    public async Task A_bad_token_says_how_to_make_a_good_one()
    {
        var deployer = new CloudflareRelayDeployer(new HttpClient(new FakeCloudflare { AccountsStatus = HttpStatusCode.Forbidden }));

        var refused = (await Assert.ThrowsAsync<RelaySetupException>(() => deployer.DeployAsync(Token))).Message;
        Assert.Contains("Edit Cloudflare Workers", refused);
        // It says which step and which permission, and what Cloudflare said.
        Assert.Contains("Al buscar tu cuenta", refused);
        Assert.Contains("Memberships: Read", refused);
        Assert.Contains("Unauthorized to access requested resource", refused);
        Assert.Contains("All zones", refused);

        var bad = new CloudflareRelayDeployer(new HttpClient(new FakeCloudflare { AccountsStatus = HttpStatusCode.Unauthorized }));
        Assert.Contains("copialo entero", (await Assert.ThrowsAsync<RelaySetupException>(() => bad.DeployAsync(Token))).Message);
        Assert.Contains("no parece de Cloudflare", (await Assert.ThrowsAsync<RelaySetupException>(() => deployer.DeployAsync("corto"))).Message);
    }

    private sealed class FakeDeployer(string? url, string? error = null) : IRelayDeployer
    {
        public string? Token { get; private set; }

        public Task<string> DeployAsync(string apiToken, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            Token = apiToken;
            progress?.Report("Subiendo...");
            return error is null ? Task.FromResult(url!) : throw new RelaySetupException(error);
        }
    }

    [Fact]
    public async Task The_first_start_without_a_server_offers_to_publish_it_once()
    {
        var settings = new InMemorySettingsStore();
        var main = NewMain(settings, new FakeDeployer("https://dndai-relay.ana.workers.dev"));
        await main.InitializeAsync();
        var setup = Assert.IsType<RelaySetupViewModel>(main.CurrentPage);
        Assert.False(setup.IsDone);

        setup.SkipCommand.Execute(null);
        Assert.Null(main.CurrentPage);
        Assert.True(settings.Current.RelaySetupOffered);

        var again = NewMain(settings, new FakeDeployer("x"));
        await again.InitializeAsync();
        Assert.Null(again.CurrentPage);
        Assert.Null(NewMain(new InMemorySettingsStore { Current = new AppSettings { RelayUrl = "https://r.ana.workers.dev" } }, new FakeDeployer("x"))
            .CurrentPage);
    }

    [Fact]
    public async Task Publishing_saves_the_address_and_forgets_the_token()
    {
        var settings = new InMemorySettingsStore();
        var deployer = new FakeDeployer("https://dndai-relay.ana.workers.dev");
        var setup = new RelaySetupViewModel(deployer, settings, () => { });
        Assert.False(setup.PublishCommand.CanExecute(null));

        setup.Token = Token;
        await setup.PublishCommand.ExecuteAsync(null);

        Assert.True(setup.IsDone);
        Assert.Equal("https://dndai-relay.ana.workers.dev", settings.Current.RelayUrl);
        Assert.True(settings.Current.RelaySetupOffered);
        Assert.Equal("", setup.Token);
        Assert.Equal(Token, deployer.Token);
        Assert.DoesNotContain(Token, System.Text.Json.JsonSerializer.Serialize(settings.Current));
    }

    [Fact]
    public async Task A_failed_publish_shows_why_and_saves_nothing()
    {
        var settings = new InMemorySettingsStore();
        var setup = new RelaySetupViewModel(new FakeDeployer(null, "Cloudflare no aceptó el token."), settings, () => { }) { Token = Token };

        await setup.PublishCommand.ExecuteAsync(null);

        Assert.True(setup.Failed);
        Assert.Equal("Cloudflare no aceptó el token.", setup.Status);
        Assert.False(setup.IsDone);
        Assert.Equal("", settings.Current.RelayUrl);
    }

    [Fact]
    public void Old_settings_have_not_been_offered_the_setup_yet()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"RelayUrl":""}""", Campaigns.JsonCampaignStore.JsonOptions)!;

        Assert.False(old.RelaySetupOffered);
    }

    private static MainViewModel NewMain(InMemorySettingsStore settings, IRelayDeployer deployer) =>
        new(new InMemoryCampaignStore(), new Campaigns.CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under("srd")), settings,
            new ApiKeyProvider(settings, new ReverseProtector(), () => null), new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude",
            relayDeployer: deployer);

    private sealed class Sync(List<string> steps) : IProgress<string>
    {
        public void Report(string value) => steps.Add(value);
    }
}
