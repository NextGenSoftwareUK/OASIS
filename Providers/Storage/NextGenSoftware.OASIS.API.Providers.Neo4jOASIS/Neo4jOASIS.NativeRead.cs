using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : ICosmicNativeReadProvider
{
    // Canonical fields a Cypher filter may read, mapped to the COSMIC projection that the visibility source already validated.
    private static readonly Dictionary<string, string> NativeReadFields = new(StringComparer.Ordinal)
    {
        ["Id"] = "p.f_Id", ["Name"] = "p.f_Name", ["Description"] = "p.f_Description", ["Version"] = "p.f_Version",
        ["HolonType"] = "p.f_HolonType", ["IsActive"] = "p.f_IsActive", ["IsPublic"] = "p.f_IsPublic", ["ParentHolonId"] = "p.f_ParentHolonId"
    };
    private static readonly HashSet<string> NativeReadWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "AND","OR","NOT","XOR","IN","IS","NULL","TRUE","FALSE","STARTS","ENDS","WITH","CONTAINS","CASE","WHEN","THEN","ELSE","END"
    };
    private static readonly HashSet<string> NativeReadCypherFunctions = new(StringComparer.Ordinal)
    {
        "toLower","toUpper","trim","ltrim","rtrim","size","coalesce","toString","toInteger","toFloat","toBoolean","abs","round",
        "floor","ceil","sign","substring","left","right","replace","reverse","split","sqrt"
    };
    private static readonly Regex NativeReadToken = new(
        @"\s+|'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*""|\$[A-Za-z_][A-Za-z0-9_]*|h\.[A-Za-z_][A-Za-z0-9_]*|[A-Za-z_][A-Za-z0-9_]*\s*(?=\()|[A-Za-z_][A-Za-z0-9_]*|\d+(?:\.\d+)?|<>|<=|>=|=~|[=<>+\-*/%(),.]|.",
        RegexOptions.CultureInvariant);

    CosmicNativeReadDialect ICosmicNativeReadProvider.NativeReadDialect => CosmicNativeReadDialect.CypherFilter;

    /// <summary>Q58 Neo4j: Cypher cannot be sandboxed by an authorizer, so the raw part is a validated Boolean filter over
    /// the visible node: only canonical <c>h.Field</c> reads, <c>$parameters</c>, literals, operators and pure functions.
    /// Clauses (MATCH, CALL, writes, WITH ... ), patterns, subqueries, maps, lists, backticks and comments are refused.</summary>
    public async Task<OASISResult<IReadOnlyList<Guid>>> ExecuteNativeReadAsync<T>(CosmicQueryPlan<T> visible, CosmicNativeRead read,
        int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<Guid>> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (visible == null || visible.Targets.Count != 1 || visible.Targets[0].Provider != Core.Enums.ProviderType.Neo4jOASIS)
            return Refused("CQL_PLAN_INVALID", "Neo4j native reads require an exclusively Neo4j plan.");
        if (read == null || read.Dialect != CosmicNativeReadDialect.CypherFilter)
            return Refused("CQL_CAPABILITY_UNSUPPORTED", "Neo4j runs Cypher filter native reads only.");
        if (maximumResults < 1 || maximumResults > 10000) return Refused("CQL_QUERY_LIMIT", "Result budget must be between one and 10,000.");
        var admission = CqlCapabilities.AdmitPlan(visible);
        if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
        string filter;
        try { filter = RewriteNativeReadFilter(read); }
        catch (ArgumentException cause) { return Refused("COSMIC_NATIVE_READ_REFUSED", cause.Message, cause); }
        if (!IsQuerySourceActivated || _driver == null) return Refused("CQL_PROVIDER_INACTIVE", "Neo4j provider is not activated.");
        var compiled = CompileCqlSource(visible.Query);
        if (compiled.Translator.TraversalClauses.Count != 0)
            return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native reads cannot run inside relationship traversals.");
        var parameters = new Dictionary<string, object>(compiled.Translator.Parameters);
        foreach (var parameter in read.Parameters)
            parameters["nr_" + parameter.Key] = parameter.Value is Guid id ? id.ToString("D") : parameter.Value;
        parameters["nrLimit"] = maximumResults + 1;
        var query = compiled.EligibleSource + "WHERE (" + compiled.DescendantPredicate + ") AND coalesce((" + filter + "),false) "
            + "RETURN h.Id AS id LIMIT $nrLimit";
        try
        {
            await using var readOwner = await LeaseCqlReadAsync(cancellationToken).ConfigureAwait(false);
            await using var session = readOwner.Driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
            await using var transaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            var cursor = await transaction.RunAsync(query, parameters).ConfigureAwait(false);
            var ids = new List<Guid>();
            while (await cursor.FetchAsync().ConfigureAwait(false))
            {
                if (ids.Count >= maximumResults) return Refused("CQL_QUERY_LIMIT", "The native read returned more than the requested maximum rows.");
                if (!Guid.TryParse(cursor.Current["id"]?.ToString(), out var parsed))
                    return Refused("COSMIC_NATIVE_READ_REFUSED", "A visible node has no holon identity.");
                ids.Add(parsed);
            }
            await transaction.CommitAsync().ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<Guid>>(ids) { IsLoaded = true, LoadedCount = ids.Count };
        }
        catch (Neo4jException cause) { return Refused("COSMIC_NATIVE_READ_FAILED", "The Neo4j native read failed: " + cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The native read was cancelled.", cause); }
    }

    internal static string RewriteNativeReadFilter(CosmicNativeRead read)
    {
        var text = read.Text;
        if (text.Contains("//") || text.Contains("/*") || text.Contains('`') || text.Contains(';'))
            throw new ArgumentException("Cypher native filters may not contain comments, backticks or statement separators.");
        var output = new StringBuilder();
        foreach (Match match in NativeReadToken.Matches(text))
        {
            var token = match.Value;
            if (string.IsNullOrWhiteSpace(token)) { output.Append(' '); continue; }
            if (token[0] == '\'' || token[0] == '"' || char.IsDigit(token[0])) { output.Append(token); continue; }
            if (token[0] == '$')
            {
                var name = token.Substring(1);
                if (!read.Parameters.ContainsKey(name)) throw new ArgumentException("The Cypher native filter references the undeclared parameter $" + name + ".");
                output.Append("$nr_" + name); continue;
            }
            if (token.StartsWith("h.", StringComparison.Ordinal))
            {
                if (!NativeReadFields.TryGetValue(token.Substring(2), out var field))
                    throw new ArgumentException("Cypher native filters read canonical fields only: h." + string.Join(", h.", NativeReadFields.Keys) + ".");
                output.Append(field); continue;
            }
            if (char.IsLetter(token[0]) || token[0] == '_')
            {
                var word = token.Trim();
                if (match.Index + match.Length < text.Length && text[match.Index + match.Length] == '(' && NativeReadCypherFunctions.Contains(word))
                { output.Append(word); continue; }
                if (NativeReadWords.Contains(word)) { output.Append(word); continue; }
                throw new ArgumentException("The Cypher native filter uses the refused word or identifier '" + word + "'.");
            }
            if ("=<>+-*/%(),".Contains(token) || token is "<>" or "<=" or ">=" or "=~") { output.Append(token); continue; }
            throw new ArgumentException("The Cypher native filter uses the refused symbol '" + token + "' (patterns, maps and lists are not allowed).");
        }
        // Property hops beyond canonical h fields are refused above: any identifier after a dot is not on the allow-list.
        return output.ToString();
    }
}
