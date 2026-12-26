using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>
/// Compiles api/data/query-cql/sql and /ask requests before usage admission. Admission, tariffs and provider
/// attempt budgets are bound to the request path, so a text query takes the path of the typed query it compiles to.
/// Routing has already chosen the text action, which then runs the compiled request.
/// Every outcome, including errors, is returned by that action so authorisation and filters apply as usual.
/// </summary>
public sealed class CqlTextMiddleware
{
    public const string Web6Client = "CqlAskWeb6";
    public const string SqlPath = CosmicQueryHttpRoutes.BasePath + "/sql";
    public const string AskPath = CosmicQueryHttpRoutes.BasePath + "/ask";
    internal const string OutcomeKey = "OASIS.CQL.Text.Outcome";
    public const int MaximumSqlBytes = 16 * 1024;
    public const int MaximumAskBytes = 4 * 1024;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate next;
    public CqlTextMiddleware(RequestDelegate next) => this.next = next;

    public async Task InvokeAsync(HttpContext http, CqlTextCompiler compiler, IHttpClientFactory clients)
    {
        var path = http.Request.Path.Value?.TrimEnd('/');
        var ask = string.Equals(path, AskPath, StringComparison.OrdinalIgnoreCase);
        // Unauthenticated callers are left to [Authorize]; nothing is compiled for them.
        if ((ask || string.Equals(path, SqlPath, StringComparison.OrdinalIgnoreCase))
            && HttpMethods.IsPost(http.Request.Method) && http.Items["Avatar"] is IAvatar avatar)
        {
            var outcome = await PrepareAsync(http, avatar, ask, compiler, clients);
            http.Items[OutcomeKey] = outcome;
            if (outcome.Query != null && outcome.Execute)
                http.Request.Path = "/api/" + outcome.Query.Path;
        }
        await next(http);
    }

    private static async Task<CqlTextOutcome> PrepareAsync(HttpContext http, IAvatar avatar, bool ask,
        CqlTextCompiler compiler, IHttpClientFactory clients)
    {
        var maximum = ask ? MaximumAskBytes : MaximumSqlBytes;
        var body = await ReadBodyAsync(http, maximum);
        if (body == null) return CqlTextOutcome.Fail(413, "CQL_REQUEST_TOO_LARGE", $"The request may contain up to {maximum} bytes.");

        string text = null, parameters = null;
        bool execute = true, includeProofs = false;
        string provider = null, mapping = null;
        var publicExample = false;
        string[] pointLookupProviders = null;
        var pointLookupId = Guid.Empty;
        try
        {
            using var document = JsonDocument.Parse(body);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Equals(ask ? "question" : "query", StringComparison.OrdinalIgnoreCase)) text = property.Value.GetString();
                else if (!ask && property.Name.Equals("parameters", StringComparison.OrdinalIgnoreCase)) parameters = property.Value.GetRawText();
                else if (property.Name.Equals("execute", StringComparison.OrdinalIgnoreCase)) execute = property.Value.GetBoolean();
                else if (property.Name.Equals("includeProofs", StringComparison.OrdinalIgnoreCase)) includeProofs = property.Value.GetBoolean();
                else if (ask && property.Name.Equals("provider", StringComparison.OrdinalIgnoreCase)) provider = property.Value.GetString();
                else if (ask && property.Name.Equals("virtualMappingId", StringComparison.OrdinalIgnoreCase)) mapping = property.Value.GetString();
                else if (ask && property.Name.Equals("publicExample", StringComparison.OrdinalIgnoreCase)) publicExample = property.Value.GetBoolean();
                else if (ask && property.Name.Equals("pointLookupProviders", StringComparison.OrdinalIgnoreCase))
                    pointLookupProviders = property.Value.EnumerateArray().Select(item => item.GetString()).ToArray();
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return CqlTextOutcome.Fail(400, "CQL_REQUEST_INVALID", "Send a JSON object.");
        }
        if (includeProofs && !CqlV1Endpoint.OChainIsOn)
            return CqlTextOutcome.Fail(409, OChainException.OffCode, CqlV1Endpoint.OChainOffMessage);
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || (ask && text.Length > 1000))
            return CqlTextOutcome.Fail(400, "CQL_REQUEST_INVALID",
                ask ? "Enter a question of up to 1,000 characters." : "Enter a query.");

        var catalogue = http.RequestServices.GetService<CqlHostedSources>();
        var sources = catalogue == null ? null : JsonSerializer.Serialize(catalogue.Describe(), Web);

        if (!ask)
        {
            try
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var compiled = compiler.Compile(text, parameters, sources ?? "[]");
                if (includeProofs && !TryIncludeProofs(ref compiled)) return ProofsUnsupported(400);
                return new CqlTextOutcome { Query = compiled, Sql = text, Execute = execute, ParseMilliseconds = Elapsed(started) };
            }
            catch (CqlTextException error) { return CqlTextOutcome.Fail(400, "CQL_SQL_INVALID", error.Message); }
        }

        mapping = string.IsNullOrWhiteSpace(mapping) ? null : mapping.Trim().ToLowerInvariant();
        if (mapping != null && (!Guid.TryParseExact(mapping, "D", out var mappingId) || mappingId == Guid.Empty
                || provider is not ("MongoDBOASIS" or "SQLLiteDBOASIS" or "Neo4jOASIS")))
            return CqlTextOutcome.Fail(400, "CQL_REQUEST_INVALID", "A saved virtual mapping needs its ID and MongoDBOASIS, SQLLiteDBOASIS or Neo4jOASIS as provider.");
        if (publicExample && (string.IsNullOrEmpty(provider) || mapping != null))
            return CqlTextOutcome.Fail(400, "CQL_REQUEST_INVALID", "A public example needs its provider and cannot select a saved virtual mapping.");
        // The provider only narrows drafting for a mapping or a public example.
        var only = mapping != null || publicExample ? provider : null;

        if (pointLookupProviders != null)
        {
            var keys = Regex.Matches(text, @"(?<![0-9a-f-])[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}(?![0-9a-f-])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                .Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (mapping != null || publicExample || !string.IsNullOrEmpty(provider) ||
                pointLookupProviders.Length is < 2 or > 8 ||
                pointLookupProviders.Any(string.IsNullOrWhiteSpace) ||
                pointLookupProviders.Distinct(StringComparer.Ordinal).Count() != pointLookupProviders.Length ||
                keys.Length != 1 || !Guid.TryParseExact(keys[0], "D", out pointLookupId) || pointLookupId == Guid.Empty)
                return CqlTextOutcome.Fail(400, "CQL_REQUEST_INVALID",
                    "A federated ID lookup needs two to eight distinct providers and one non-empty record GUID.");
        }

        var prompt = sources == null ? null : pointLookupProviders == null
            ? compiler.SystemPrompt(sources, only, mapping, publicExample)
            : compiler.PointLookupPrompt(sources, pointLookupProviders);
        if (prompt == null && pointLookupProviders != null)
            return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED",
                "A selected provider is unavailable or does not support a federated ID lookup.");
        if (prompt == null)
            return CqlTextOutcome.Fail(503, "CQL_SOURCE_CATALOGUE_UNAVAILABLE", "No query source is ready on this host.");

        var drafted = await DraftAsync(http, avatar, prompt, text, clients);
        if (drafted.Failure != null) return drafted.Failure;
        if (drafted.Sql == "UNSUPPORTED")
            return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED", "This question cannot be expressed as a CQL query.");
        try
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var query = compiler.Compile(drafted.Sql, null, sources);
            if (pointLookupProviders != null && !CqlTextCompiler.MatchesPointLookup(query, pointLookupProviders, pointLookupId))
                return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED",
                    "The draft did not preserve the exact ID and selected providers. Nothing was run.");
            if (publicExample && !compiler.MatchesPublicExample(query, sources, provider))
                return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED",
                    "The draft did not preserve the reviewed public example. Nothing was run.");
            var parsed = Elapsed(started);
            var used = query.Body.TryGetProperty("virtualMappingId", out var value) ? value.GetString()?.ToLowerInvariant() : null;
            if (used != mapping || mapping != null && query.Body.GetProperty("provider").GetString() != provider)
                return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED", mapping == null
                    ? "The draft used an unselected virtual mapping. Nothing was run."
                    : "The draft did not preserve the selected mapping and provider. Nothing was run.");
            if (includeProofs && !TryIncludeProofs(ref query)) return ProofsUnsupported(422);
            return new CqlTextOutcome { Query = query, Sql = drafted.Sql, Execute = execute, ParseMilliseconds = parsed };
        }
        catch (CqlTextException error)
        {
            return CqlTextOutcome.Fail(422, "CQL_ASK_UNSUPPORTED", "The drafted statement is not valid CQL: " + error.Message);
        }
    }

    // Only a query for whole holons returns what a stamp covers; columns, totals and joins do not.
    internal static bool TryIncludeProofs(ref CqlTextQuery query)
    {
        if (query.Path != "data/query-cql") return false;
        var body = System.Text.Json.Nodes.JsonObject.Create(query.Body);
        body["includeProofs"] = true;
        query = query with { Body = JsonSerializer.SerializeToElement(body) };
        return true;
    }

    private static CqlTextOutcome ProofsUnsupported(int status) => CqlTextOutcome.Fail(status, "CQL_PROOFS_UNSUPPORTED",
        "Proofs are only available for queries that return whole holons from one source, such as SELECT * FROM MongoDBOASIS.");

    private static double Elapsed(long started) => System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    /// <summary>
    /// Where drafts go (they carry the caller's bearer token): the environment variable OASIS_WEB6_BASE_URL, otherwise
    /// OASIS.Web6.Web6BaseUrl in the DNA. Never derived from anything in the request, such as its Host header. Empty when
    /// neither is set: there is no default address, so a deployment never sends a bearer token to another environment.
    /// </summary>
    public static string Web6BaseUrl(NextGenSoftware.OASIS.API.DNA.OASISDNA dna)
        => (Environment.GetEnvironmentVariable("OASIS_WEB6_BASE_URL") is { Length: > 0 } configured
            ? configured
            : (dna?.OASIS?.Web6 ?? new NextGenSoftware.OASIS.API.DNA.Web6Settings()).Web6BaseUrl).TrimEnd('/');

    private static async Task<(string Sql, CqlTextOutcome Failure)> DraftAsync(HttpContext http, IAvatar avatar,
        string prompt, string question, IHttpClientFactory clients)
    {
        static (string, CqlTextOutcome) Failed(string message) => (null, CqlTextOutcome.Fail(502, "CQL_ASK_DRAFT_FAILED", message));

        var authorization = http.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(authorization))
            return (null, CqlTextOutcome.Fail(401, "CQL_AUTHENTICATION_REQUIRED", "Send a WEB4 bearer token."));

        var web6 = Web6BaseUrl(NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA);
        if (web6.Length == 0)
            return (null, CqlTextOutcome.Fail(503, "CQL_ASK_NOT_CONFIGURED", "AI drafting is not configured on this server (OASIS.Web6.Web6BaseUrl). You can still write and run CQL."));

        var payload = new System.Collections.Generic.Dictionary<string, object>
        {
            ["messages"] = new object[] { new { role = "system", content = prompt }, new { role = "user", content = question } },
            ["tools"] = Array.Empty<object>(), ["maxTokens"] = 350, ["temperature"] = 0,
            ["useFAHRN"] = false, ["useHolonicBraid"] = false, ["injectAvatarContext"] = false
        };
        // Sandbox demo accounts only use free models, as the sandbox page does.
        if (SandboxOptions.Enabled && avatar.Username?.StartsWith(SandboxOptions.Current.DemoAvatarUsernamePrefix, StringComparison.OrdinalIgnoreCase) == true)
            payload["freeOnly"] = true;

        using var request = new HttpRequestMessage(HttpMethod.Post, web6 + "/v1/complete")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        try
        {
            using var response = await clients.CreateClient(Web6Client).SendAsync(request, http.RequestAborted);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(http.RequestAborted));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Failed($"WEB6 returned an invalid response (HTTP {(int)response.StatusCode}).");
            var isError = root.TryGetProperty("isError", out var flag) && flag.ValueKind == JsonValueKind.True;
            string Field(string name) => root.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;
            if (Field("code") == "MEASUREMENT_REQUIRED")
                return Failed("WEB6 could not confirm usage for this request. Reconciliation reference: " +
                    (Field("operationId") ?? request.Headers.GetValues("Idempotency-Key").First()));
            if (Field("errorCode") == "WEB6_FREE_ROUTE_UNAVAILABLE")
                return Failed("Free AI drafting is temporarily unavailable. You can still write and run CQL.");
            if (Field("code") == "DAILY_TOKEN_LIMIT_EXCEEDED")
                return Failed("Your remaining daily AI token allowance is too low for this draft.");
            if (!response.IsSuccessStatusCode || isError)
            {
                var reason = root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                    ? " " + message.GetString() : "";
                return Failed($"WEB6 could not draft a query (HTTP {(int)response.StatusCode}).{reason}");
            }
            var result = root.TryGetProperty("result", out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : root;
            if (!result.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(content.GetString()))
                return Failed("WEB6 returned no CQL statement.");
            return (content.GetString().Trim(), null);
        }
        catch (JsonException) { return Failed("WEB6 returned an invalid response."); }
        catch (HttpRequestException) { return Failed("WEB6 could not be reached."); }
        catch (OperationCanceledException) when (!http.RequestAborted.IsCancellationRequested) { return Failed("WEB6 did not answer in time."); }
    }

    /// <summary>Reads at most <paramref name="maximum"/> bytes and rewinds for model binding; null when larger.</summary>
    private static async Task<byte[]> ReadBodyAsync(HttpContext http, int maximum)
    {
        http.Request.EnableBuffering();
        var buffer = new byte[maximum + 1];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = await http.Request.Body.ReadAsync(buffer.AsMemory(length), http.RequestAborted)) > 0)
            length += read;
        http.Request.Body.Position = 0;
        return length > maximum ? null : buffer.AsSpan(0, length).ToArray();
    }
}

internal sealed class CqlTextOutcome
{
    public CqlTextQuery Query { get; init; }
    public string Sql { get; init; }
    public double ParseMilliseconds { get; init; }
    public bool Execute { get; init; }
    public int Status { get; init; }
    public string Code { get; init; }
    public string Message { get; init; }
    public static CqlTextOutcome Fail(int status, string code, string message) => new() { Status = status, Code = code, Message = message };
}
