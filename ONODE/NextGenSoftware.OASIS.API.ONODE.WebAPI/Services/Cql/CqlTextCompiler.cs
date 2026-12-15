using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Jint;
using Jint.Runtime;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>
/// Runs the SQL-like CQL parser and the question prompt (Services/Cql/Text/*.js), which are the single source of
/// truth for both. Every call gets a fresh, bounded JavaScript engine; no .NET objects are exposed to it.
/// </summary>
public sealed class CqlTextCompiler
{
    private static readonly Prepared<Acornima.Ast.Script> Parser = Load("cql-text.js");
    private static readonly Prepared<Acornima.Ast.Script> Ask = Load("cql-ask.js");

    // The system prompt the sandbox sends: only ready providers, plus the key sources the host discovered.
    private const string SystemPromptScript = @"(() => {
  const sources = JSON.parse(sourcesJson);
  const profiles = CqlText.discoverKeyProfiles(sources);
  const ready = [...new Set([...CqlText.providers, ...Object.keys(profiles)])]
    .filter(provider => sources.some(source => source.provider === provider && source.available))
    .filter(provider => !only || provider === only);
  if (!ready.length) return null;
  const keys = Object.entries(profiles).filter(([provider]) => !example || provider === only).map(([provider, { key, scalar, maximumKeys }]) => provider + ':' + (scalar === 'Guid' ? key : 'metadata.' + key) + '(' + maximumKeys + ')');
  if (example && only) {
    const source = sources.find(source => source.provider === only);
    const statements = Object.values(CqlText.publicExampleTexts(source ? [source] : [], profiles));
    const reviewedSql = statements.join('\n');
    if (reviewedSql && reviewedSql.length <= 2900) {
      return 'For this public example, answer with one CQL statement from the reviewed choices below. Match every requested key and keep the exact provider, field, single quotes, and timeout. Use the requested LIMIT only if it covers the matched keys and stays within the example limit. If no example matches, answer UNSUPPORTED. No markdown.\n'
        + reviewedSql;
    }
    const reviewed = source?.examples?.filter(item => item.available !== false && item.operation === 'Rows'
      && ['public-records', 'public-posts', 'public-subset'].includes(item.id) && item.request?.filters?.length === 1) ?? [];
    const filter = reviewed[0]?.request.filters[0];
    const deadlines = new Set(reviewed.map(item => item.request.maximumDurationMilliseconds ?? null));
    const field = filter?.field === 'Id' ? 'Id'
      : filter?.metadataPath?.length === 1 && /^[A-Za-z][A-Za-z0-9_]*$/.test(filter.metadataPath[0])
        ? 'metadata.' + filter.metadataPath[0] : null;
    if (field) return CqlAsk.publicExampleInstructions(only, field, deadlines.size === 1 ? [...deadlines][0] : undefined) +
      (keys.length ? '\nReviewed source: ' + keys.join(', ') + '.' : '');
  }
  const headerProviders = ready.filter(provider => profiles[provider]?.scalar === 'Guid');
  return CqlAsk.queryInstructions(ready, headerProviders) + '\n' + 'Use only these currently available WEB4 providers: ' + ready.join(', ') + '.' +
    (keys.length ? '\nAdditional ready sources (provider:field, maximum IN keys). Use SELECT * and one equality on a supplied quoted key. IN is allowed only when the bound is positive. No ORDER BY or aggregation. ' + keys.join(', ') : '') +
    (example ? '\nFor this public example, select all fields and use exactly one WHERE comparison on the supplied field. Preserve every supplied key verbatim, using IN for multiple keys. Include the requested LIMIT and, if requested, append TIMEOUT followed by the duration in milliseconds after LIMIT.' : '') +
    (mappingId ? '\nSelected source: the visitor chose saved virtual mapping ' + mappingId + ' and target provider ' + only + '. Preserve both exactly in the statement. Use only logical metadata paths and types supplied in the question; otherwise return UNSUPPORTED.'
      : '\nNo virtual mapping is selected. Do not use WITH VIRTUAL MAPPING.');
})()";

    /// <summary>Compiles SQL-like text into the typed query-cql request it stands for.</summary>
    public CqlTextQuery Compile(string text, string parametersJson = null, string sourcesJson = "[]")
    {
        var json = Run(engine =>
        {
            engine.SetValue("text", text);
            engine.SetValue("parametersJson", string.IsNullOrWhiteSpace(parametersJson) ? "{}" : parametersJson);
            engine.SetValue("sourcesJson", sourcesJson);
            return engine.Evaluate("JSON.stringify(CqlText.compile(text, CqlText.discoverKeyProfiles(JSON.parse(sourcesJson)), JSON.parse(parametersJson)))").AsString();
        });
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new CqlTextQuery(root.GetProperty("path").GetString(), root.GetProperty("body").Clone(),
            root.TryGetProperty("scalarAlias", out var alias) ? alias.GetString() : null);
    }

    /// <summary>The CQL drafting rules for the given providers.</summary>
    public string AskPrompt(params string[] providers) => Run(engine =>
    {
        engine.SetValue("providersJson", JsonSerializer.Serialize(providers));
        return engine.Evaluate("CqlAsk.queryInstructions(JSON.parse(providersJson))").AsString();
    });

    /// <summary>The full system prompt for a host's source catalogue, or null when no source is ready.</summary>
    public string SystemPrompt(string sourcesJson, string provider = null, string virtualMappingId = null, bool publicExample = false) => Run(engine =>
    {
        engine.SetValue("sourcesJson", sourcesJson);
        engine.SetValue("only", provider ?? "");
        engine.SetValue("mappingId", virtualMappingId ?? "");
        engine.SetValue("example", publicExample);
        var value = engine.Evaluate(SystemPromptScript);
        return value.IsNull() ? null : value.AsString();
    });


    private const string RowSearchPromptScript = @"(() => {
  const sources = JSON.parse(sourcesJson);
  const providers = JSON.parse(rowProvidersJson);
  const stored = new Set(['MongoDBOASIS', 'Neo4jOASIS', 'SQLLiteDBOASIS']);
  const profiles = CqlText.discoverKeyProfiles(sources);
  const fields = providers.map(provider => {
    const source = sources.find(source => source.provider === provider && source.available);
    if (!source || (providers.length > 1 && !source.federationAvailable)) return [];
    if (stored.has(provider)) return ['Id', 'Name'];
    if (provider === 'SQLServerDBOASIS' || profiles[provider]?.scalar === 'Guid') return ['Id'];
    const example = source.examples?.find(example => example.available !== false &&
      example.operation === 'Rows' && ['public-records', 'public-posts', 'public-subset'].includes(example.id));
    const path = example?.request?.filters?.[0]?.metadataPath;
    return path?.length === 1 && /^[A-Za-z][A-Za-z0-9_]*$/.test(path[0]) ? ['metadata.' + path[0]] : [];
  });
  const common = (fields[0] ?? []).filter(field => fields.every(items => items.includes(field)));
  return common.length ? JSON.stringify({ prompt: CqlAsk.rowSearchInstructions(providers, common), fields: common }) : null;
})()";

    /// <summary>Prompt for a bounded row search over fields supported by every selected provider.</summary>
    public (string Prompt, string[] Fields)? RowSearchPrompt(string sourcesJson, string[] providers) =>
        Run<(string Prompt, string[] Fields)?>(engine =>
    {
        engine.SetValue("sourcesJson", sourcesJson);
        engine.SetValue("rowProvidersJson", JsonSerializer.Serialize(providers));
        var value = engine.Evaluate(RowSearchPromptScript);
        if (value.IsNull()) return null;
        using var document = JsonDocument.Parse(value.AsString());
        var root = document.RootElement;
        return (root.GetProperty("prompt").GetString(),
            root.GetProperty("fields").EnumerateArray().Select(field => field.GetString()).ToArray());
    });

    public static bool MatchesRowSearch(CqlTextQuery query, string[] providers, string[] fields)
    {
        var body = query.Body;
        if (query.Path == "data/query-cql/federation")
        {
            if (!body.TryGetProperty("take", out var total) || total.GetInt32() is < 1 or > 100 ||
                (body.TryGetProperty("skip", out var offset) && offset.GetInt32() != 0)) return false;
            if (!body.TryGetProperty("providers", out var list) ||
                !list.EnumerateArray().Select(item => item.GetString()).ToHashSet(StringComparer.Ordinal).SetEquals(providers) ||
                !body.TryGetProperty("scope", out var scope) || scope.GetString() != "Named" ||
                !body.TryGetProperty("identityMode", out var mode) || mode.GetString() != "PreserveCopies" ||
                !body.TryGetProperty("source", out body)) return false;
        }
        else if (query.Path != "data/query-cql" || providers.Length != 1 ||
                 !body.TryGetProperty("provider", out var target) || target.GetString() != providers[0])
            return false;
        if (body.TryGetProperty("virtualMappingId", out _) || body.TryGetProperty("selection", out _) ||
            body.TryGetProperty("projection", out _) || body.TryGetProperty("where", out _) ||
            body.TryGetProperty("anyOf", out _) || body.TryGetProperty("relationships", out _) ||
            (body.TryGetProperty("skip", out var skip) && skip.GetInt32() != 0) ||
            !body.TryGetProperty("take", out var take) || take.GetInt32() is < 1 or > 100 ||
            !body.TryGetProperty("filters", out var filters) || filters.GetArrayLength() != 1)
            return false;
        var filter = filters[0];
        var field = filter.TryGetProperty("field", out var direct) ? direct.GetString()
            : filter.TryGetProperty("metadataPath", out var path) && path.GetArrayLength() == 1
                ? "metadata." + path[0].GetString() : null;
        if (!fields.Contains(field, StringComparer.Ordinal)) return false;
        return filter.GetProperty("operator").GetString() switch
        {
            "Equal" or "In" => true,
            "Like" or "Contains" => field == "Name",
            _ => false
        };
    }

    private const string PointLookupPromptScript = @"(() => {
  const sources = JSON.parse(sourcesJson);
  const providers = JSON.parse(pointProvidersJson);
  const profiles = CqlText.discoverKeyProfiles(sources);
  const stored = new Set(['MongoDBOASIS', 'Neo4jOASIS', 'SQLLiteDBOASIS', 'SQLServerDBOASIS']);
  if (!providers.every(provider => sources.some(source => source.provider === provider && source.available && source.federationAvailable)
      && (stored.has(provider) || profiles[provider]?.scalar === 'Guid'))) return null;
  return CqlAsk.pointLookupInstructions(providers, typeof pointLookupId === 'string' ? pointLookupId : undefined);
})()";

    /// <summary>Prompt for a reviewed set of ready sources sharing the Id lookup contract.</summary>
    public string PointLookupPrompt(string sourcesJson, string[] providers, Guid? recordId = null) => Run(engine =>
    {
        engine.SetValue("sourcesJson", sourcesJson);
        engine.SetValue("pointProvidersJson", JsonSerializer.Serialize(providers));
        if (recordId is { } id) engine.SetValue("pointLookupId", id.ToString("D"));
        var value = engine.Evaluate(PointLookupPromptScript);
        return value.IsNull() ? null : value.AsString();
    });

    /// <summary>Require the draft to retain every selected source and the exact supplied logical ID.</summary>
    public static bool MatchesPointLookup(CqlTextQuery query, string[] providers, Guid expectedId)
    {
        if (query.Path != "data/query-cql/federation") return false;
        var body = query.Body;
        var actualProviders = body.GetProperty("providers").EnumerateArray().Select(item => item.GetString()).ToArray();
        if (!body.GetProperty("source").TryGetProperty("filters", out var filters) ||
            filters.ValueKind != JsonValueKind.Array) return false;
        if (actualProviders.Length != providers.Length || !providers.ToHashSet(StringComparer.Ordinal).SetEquals(actualProviders) ||
            body.GetProperty("take").GetInt32() != providers.Length || body.GetProperty("skip").GetInt32() != 0 ||
            filters.GetArrayLength() != 1) return false;
        var filter = filters[0];
        return filter.GetProperty("field").GetString() == "Id" &&
            filter.GetProperty("scalar").GetString() == "Guid" &&
            filter.GetProperty("operator").GetString() == "Equal" &&
            filter.GetProperty("value").TryGetGuid(out var actualId) && actualId == expectedId;
    }

    /// <summary>SQL-like text for the sources' public row examples, keyed "provider/exampleId".</summary>
    public IReadOnlyDictionary<string, string> ExampleTexts(string sourcesJson) => JsonSerializer.Deserialize<Dictionary<string, string>>(Run(engine =>
    {
        engine.SetValue("sourcesJson", sourcesJson);
        return engine.Evaluate(ExampleTextScript).AsString();
    }));

    /// <summary>Checks a compiled row request against this host's reviewed public examples.</summary>
    public bool MatchesPublicExample(CqlTextQuery query, string sourcesJson, string provider)
        => query.Path == "data/query-cql" && Run(engine =>
        {
            engine.SetValue("queryBodyJson", query.Body.GetRawText());
            engine.SetValue("sourcesJson", sourcesJson);
            engine.SetValue("provider", provider);
            return engine.Evaluate("CqlText.matchesPublicExample(JSON.parse(queryBodyJson), JSON.parse(sourcesJson), provider)").AsBoolean();
        });

    private const string ExampleTextScript = @"(() => {
  const sources = JSON.parse(sourcesJson);
  const profiles = CqlText.discoverKeyProfiles(sources);
  return JSON.stringify(CqlText.publicExampleTexts(sources, profiles));
})()";

    private static T Run<T>(Func<Engine, T> evaluate)
    {
        try
        {
            var engine = new Engine(options => options.TimeoutInterval(TimeSpan.FromSeconds(2))
                .LimitRecursion(256).MaxStatements(2_000_000));
            engine.Execute(Parser);
            engine.Execute(Ask);
            return evaluate(engine);
        }
        catch (JavaScriptException error) { throw new CqlTextException(error.Message); }
        catch (Exception error) when (error is TimeoutException or StatementsCountOverflowException or RecursionDepthOverflowException)
        {
            throw new CqlTextException("The query is too complex to compile.");
        }
    }

    private static Prepared<Acornima.Ast.Script> Load(string name)
    {
        var assembly = typeof(CqlTextCompiler).Assembly;
        using var stream = assembly.GetManifestResourceStream("OASIS.Cql.Text." + name)
            ?? throw new InvalidOperationException("Missing embedded CQL script " + name);
        using var reader = new StreamReader(stream);
        return Engine.PrepareScript(reader.ReadToEnd());
    }
}

public sealed record CqlTextQuery(string Path, JsonElement Body, string ScalarAlias);

public sealed class CqlTextException : Exception
{
    public CqlTextException(string message) : base(message) { }
}
