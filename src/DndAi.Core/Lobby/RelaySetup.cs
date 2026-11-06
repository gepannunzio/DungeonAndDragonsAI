using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DndAi.Core.Lobby;

/// <summary>What went wrong publishing the room server, in Spanish for the player.</summary>
public sealed class RelaySetupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Publishes the room server to the host's Cloudflare account and says where it ended up.</summary>
public interface IRelayDeployer
{
    /// <summary>Uploads relay/worker.js with an API token the host made, and returns its address ("https://dndai-relay.ana.workers.dev").</summary>
    Task<string> DeployAsync(string apiToken, IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// The room server set up from the app, once, instead of with Node and wrangler: with a Cloudflare API token (the "Edit
/// Cloudflare Workers" template) it uploads the same <c>relay/worker.js</c> and settings as <c>relay/wrangler.toml</c>, turns
/// on its workers.dev address and returns it. Running it again updates the server in place. The token is used for these
/// calls only and never saved.
/// </summary>
public sealed class CloudflareRelayDeployer(HttpClient http, string apiBase = CloudflareRelayDeployer.DefaultApi) : IRelayDeployer
{
    public const string DefaultApi = "https://api.cloudflare.com/client/v4";

    /// <summary>The same names as relay/wrangler.toml, so a server published with wrangler is updated, not duplicated.</summary>
    public const string ScriptName = "dndai-relay";
    public const string CompatibilityDate = "2026-09-01";
    public const string MigrationTag = "v1";

    /// <summary>Where the host makes the token, with the template to pick.</summary>
    public const string TokenPage = "https://dash.cloudflare.com/profile/api-tokens";

    public async Task<string> DeployAsync(string apiToken, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        var token = apiToken?.Trim() ?? "";
        if (token.Length < 20 || token.Any(char.IsWhiteSpace))
            throw new RelaySetupException("Ese token no parece de Cloudflare. Copialo entero desde la página de tokens.");

        progress?.Report("Buscando tu cuenta de Cloudflare...");
        var accounts = await CallAsync(HttpMethod.Get, "/accounts", token, null, cancellationToken);
        var account = (accounts as JsonArray)?.FirstOrDefault()?["id"]?.GetValue<string>()
            ?? throw new RelaySetupException("El token no tiene acceso a ninguna cuenta. Crealo con la plantilla «Edit Cloudflare Workers».");

        // A server already published (by this app or with wrangler) has its Durable Object made: it must not be made twice.
        var scripts = await CallAsync(HttpMethod.Get, $"/accounts/{account}/workers/scripts", token, null, cancellationToken);
        var existing = (scripts as JsonArray)?.FirstOrDefault(s => s?["id"]?.GetValue<string>() == ScriptName);
        var migrated = existing?["migration_tag"]?.GetValue<string>() == MigrationTag;

        progress?.Report(existing is null ? "Subiendo el servidor de salas..." : "Actualizando el servidor de salas...");
        try
        {
            await CallAsync(HttpMethod.Put, $"/accounts/{account}/workers/scripts/{ScriptName}", token, Upload(migrated), cancellationToken);
        }
        catch (RelaySetupException ex) when (!migrated && ex.InnerException is CloudflareError error
            && error.Message.Contains("migration", StringComparison.OrdinalIgnoreCase))
        {
            // The list did not say the server's Durable Object was made already, but Cloudflare did: upload it without the migration.
            await CallAsync(HttpMethod.Put, $"/accounts/{account}/workers/scripts/{ScriptName}", token, Upload(true), cancellationToken);
        }

        progress?.Report("Activando su dirección...");
        var subdomain = await AccountSubdomainAsync(account, token, cancellationToken);
        await CallAsync(HttpMethod.Post, $"/accounts/{account}/workers/scripts/{ScriptName}/subdomain", token,
            Json(new JsonObject { ["enabled"] = true, ["previews_enabled"] = false }), cancellationToken);

        progress?.Report("Listo.");
        return $"https://{ScriptName}.{subdomain}.workers.dev";
    }

    /// <summary>The account's workers.dev name. A new account may not have one yet, so the app picks one.</summary>
    private async Task<string> AccountSubdomainAsync(string account, string token, CancellationToken cancellationToken)
    {
        try
        {
            if ((await CallAsync(HttpMethod.Get, $"/accounts/{account}/workers/subdomain", token, null, cancellationToken))?["subdomain"]?.GetValue<string>()
                is { Length: > 0 } name)
                return name;
        }
        catch (RelaySetupException ex) when (ex.InnerException is CloudflareError { Status: HttpStatusCode.NotFound })
        {
        }
        var chosen = "dndai-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        var made = await CallAsync(HttpMethod.Put, $"/accounts/{account}/workers/subdomain", token,
            Json(new JsonObject { ["subdomain"] = chosen }), cancellationToken);
        return made?["subdomain"]?.GetValue<string>() is { Length: > 0 } set ? set : chosen;
    }

    /// <summary>The worker as a module plus its metadata: the Durable Object binding, and its migration the first time.</summary>
    private static MultipartFormDataContent Upload(bool migrated)
    {
        var metadata = new JsonObject
        {
            ["main_module"] = "worker.js",
            ["compatibility_date"] = CompatibilityDate,
            ["bindings"] = new JsonArray(new JsonObject { ["type"] = "durable_object_namespace", ["name"] = "ROOMS", ["class_name"] = "Room" }),
        };
        if (!migrated)
            metadata["migrations"] = new JsonObject { ["new_tag"] = MigrationTag, ["new_sqlite_classes"] = new JsonArray("Room") };
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(metadata.ToJsonString(), Encoding.UTF8, "application/json"), "metadata");
        var script = new ByteArrayContent(Encoding.UTF8.GetBytes(WorkerScript()));
        script.Headers.ContentType = new MediaTypeHeaderValue("application/javascript+module");
        form.Add(script, "worker.js", "worker.js");
        return form;
    }

    /// <summary>relay/worker.js, embedded in the app.</summary>
    public static string WorkerScript()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DndAi.Relay.worker.js")
            ?? throw new InvalidOperationException("The room server is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    /// <summary>One API call. Returns its "result"; Cloudflare's errors become a Spanish message.</summary>
    private async Task<JsonNode?> CallAsync(HttpMethod method, string path, string token, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, apiBase + path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new RelaySetupException("No pude conectarme con Cloudflare. Revisá tu conexión a internet.", ex);
        }
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            JsonNode? body = null;
            try
            {
                body = JsonNode.Parse(text);
            }
            catch (JsonException)
            {
            }
            if (response.IsSuccessStatusCode && body?["success"]?.GetValue<bool>() != false)
                return body?["result"];
            var detail = (body?["errors"] as JsonArray)?.Select(e => e?["message"]?.GetValue<string>()).FirstOrDefault(m => m is { Length: > 0 });
            var error = new CloudflareError(response.StatusCode, detail ?? response.ReasonPhrase ?? "");
            throw new RelaySetupException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    "Cloudflare no aceptó el token o le faltan permisos. Crealo con la plantilla «Edit Cloudflare Workers» y pegalo entero."
                    + (error.Message.Length > 0 ? $" (Cloudflare dice: {error.Message})" : ""),
                _ => $"Cloudflare respondió con un error: {error.Message}",
            }, error);
        }
    }

    private sealed class CloudflareError(HttpStatusCode status, string message) : Exception(message)
    {
        public HttpStatusCode Status { get; } = status;
    }
}
