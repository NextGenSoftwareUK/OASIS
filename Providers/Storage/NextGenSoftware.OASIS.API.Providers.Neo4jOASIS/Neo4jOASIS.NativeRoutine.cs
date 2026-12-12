using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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

public partial class Neo4jOASIS : ICosmicNativeRoutineStorageProvider
{
    private sealed class NeoRoutineRefusedException : Exception
    {
        internal string Code { get; }
        internal NeoRoutineRefusedException(string code, string message) : base(message) { Code = code; }
    }

    // Canonical fields a holon-reading routine may read, mapped to the COSMIC projection the visibility source validated.
    private static readonly Dictionary<string, string> RoutineFields = new(StringComparer.Ordinal)
    {
        ["Id"] = "p.f_Id", ["Name"] = "p.f_Name", ["Description"] = "p.f_Description", ["Version"] = "p.f_Version",
        ["HolonType"] = "p.f_HolonType", ["IsActive"] = "p.f_IsActive", ["IsPublic"] = "p.f_IsPublic", ["ParentHolonId"] = "p.f_ParentHolonId"
    };
    private static readonly HashSet<string> RoutineWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "WHERE","RETURN","AS","ORDER","BY","ASC","DESC","ASCENDING","DESCENDING","SKIP","LIMIT","DISTINCT","WITH",
        "AND","OR","NOT","XOR","IN","IS","NULL","TRUE","FALSE","STARTS","ENDS","CONTAINS","CASE","WHEN","THEN","ELSE","END"
    };
    // Clauses that read outside the visible rows, write, change schema or administer the server.
    private static readonly HashSet<string> RefusedRoutineWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "MATCH","OPTIONAL","CREATE","MERGE","SET","DELETE","DETACH","REMOVE","LOAD","CSV","FOREACH","UNION","UNWIND","USE","SHOW",
        "TERMINATE","GRANT","DENY","REVOKE","DROP","ALTER","START","STOP","FINISH","INSERT","EXISTS","COLLECT","CALL","YIELD","ON",
        "FROM","TRANSACTIONS","ROWS","h","p","SHORTESTPATH","ALLSHORTESTPATHS"
    };
    private static readonly HashSet<string> RoutineCypherFunctions = new(StringComparer.Ordinal)
    {
        "toLower","toUpper","trim","ltrim","rtrim","size","coalesce","toString","toInteger","toFloat","toBoolean","abs","round",
        "floor","ceil","sign","substring","left","right","replace","reverse","sqrt","count","sum","min","max","avg"
    };
    private static readonly Regex RoutineToken = new(
        @"\s+|'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*""|\$[A-Za-z_][A-Za-z0-9_]*|[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+|[A-Za-z_][A-Za-z0-9_]*|\d+(?:\.\d+)?|<>|<=|>=|=~|[=<>+\-*/%(),]|.",
        RegexOptions.CultureInvariant);
    private static readonly Regex RoutinePattern = new(@"\)\s*-|-\s*\(|-\s*>|<\s*-", RegexOptions.CultureInvariant);

    /// <summary>Q59 Neo4j: a reviewed Cypher routine. A holon-reading body continues the caller's visibility source
    /// (<c>... WITH h,p</c>) and may read only canonical <c>h.Field</c> values: no MATCH, CALL, patterns, maps, lists or
    /// writes. A holon-free body may <c>CALL</c> one built-in procedure whose registered mode is READ, verified against
    /// the server's procedure catalogue before it runs. Parameters stay native <c>$parameters</c>. Reads run in a READ
    /// access-mode transaction, or on the held transaction when one is active.</summary>
    public Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteCosmicNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
        CancellationToken cancellationToken = default)
        => ExecuteNativeRoutineAsync(invocation, null, cancellationToken);

    private async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
        NeoHeldTransactionCommands held, CancellationToken cancellationToken)
    {
        OASISResult<CosmicNativeRoutinePacket> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (invocation?.Routine == null || invocation.Body == null || invocation.Parameters == null)
            return Refused("COSMIC_ROUTINE_INVALID", "An admitted routine invocation is required.");
        var routine = invocation.Routine;
        if (routine.Access == CosmicNativeRoutineAccess.Writes) return Refused("COSMIC_ROUTINE_WRITE_UNSUPPORTED", "Write routines are not admitted.");
        var reads = routine.Access == CosmicNativeRoutineAccess.ReadsHolons;
        var procedures = new List<string>();
        string rows, @out;
        try
        {
            rows = invocation.Body.Rows == null ? null : RewriteRoutineCypher(invocation.Body.Rows, invocation.Parameters, reads, procedures);
            @out = invocation.Body.Out == null ? null : RewriteRoutineCypher(invocation.Body.Out, invocation.Parameters, reads, procedures);
        }
        catch (NeoRoutineRefusedException cause) { return Refused(cause.Code, cause.Message); }
        if (!IsQuerySourceActivated || _driver == null) return Refused("CQL_PROVIDER_INACTIVE", "Neo4j provider is not activated.");
        if (held != null && !ReferenceEquals(_driver, held.Driver))
            return Refused("COSMIC_TRANSACTION_SCOPE_INVALID", "The held Neo4j routine changed its source driver.");
        var parameters = new Dictionary<string, object>();
        var prefix = "";
        if (reads)
        {
            var visible = invocation.Visible;
            if (visible == null || visible.Targets.Count != 1 || visible.Targets[0].Provider != Core.Enums.ProviderType.Neo4jOASIS || visible.Query.ReadAccess == null)
                return Refused("CQL_PLAN_INVALID", "A holon-reading Neo4j routine requires the caller's exclusively Neo4j visible plan.");
            var admission = CqlCapabilities.AdmitPlan(visible);
            if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
            if (visible.Query.Model?.UsesTypeFragments == true || visible.Query.ConcreteTypeManifests.Count != 0)
                return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native routines run over plain holon sources, not type-fragment or concrete-type sources.");
            NeoCqlSource compiled;
            try { compiled = CompileCqlSource(visible.Query); }
            catch (NotSupportedException cause) { return Refused("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
            if (compiled.Translator.TraversalClauses.Count != 0 || compiled.Translator.HasRelationship)
                return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native routines cannot run inside relationship traversals.");
            foreach (var parameter in compiled.Translator.Parameters) parameters[parameter.Key] = parameter.Value;
            prefix = compiled.EligibleSource + "WHERE (" + compiled.DescendantPredicate + ") AND NOT(" + compiled.Cycle + " OR "
                + compiled.TraversalLimit + ") WITH h,p ";
        }
        foreach (var parameter in invocation.Parameters)
            parameters["rt_" + parameter.Key] = parameter.Value is Guid id ? id.ToString("D") : parameter.Value;
        var rowsQuery = rows == null ? null : prefix + rows;
        var outQuery = @out == null ? null : prefix + @out;
        try
        {
            var driver = held?.Driver ?? _driver;
            foreach (var procedure in procedures.Distinct(StringComparer.Ordinal))
            {
                await using var catalogue = driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
                var cursor = await catalogue.RunAsync("SHOW PROCEDURES YIELD name, mode WHERE name = $name RETURN mode",
                    new Dictionary<string, object> { ["name"] = procedure }).ConfigureAwait(false);
                var modes = (await cursor.ToListAsync().ConfigureAwait(false)).Select(record => record["mode"]?.ToString()).ToArray();
                if (modes.Length != 1) return Refused("COSMIC_ROUTINE_REFUSED", "The procedure " + procedure + " is not installed on this Neo4j server.");
                if (!string.Equals(modes[0], "READ", StringComparison.OrdinalIgnoreCase))
                    return Refused("COSMIC_ROUTINE_WRITE_REFUSED", "The procedure " + procedure + " runs in " + modes[0] + " mode; routines may call READ procedures only.");
            }
            async Task<OASISResult<CosmicNativeRoutinePacket>> Within(IAsyncTransaction transaction)
            {
                var resultRows = rowsQuery == null ? new List<IReadOnlyDictionary<string, object>>()
                    : await RoutineRecordsAsync(transaction, rowsQuery, parameters, invocation.MaximumRows + 1, cancellationToken).ConfigureAwait(false);
                if (resultRows.Count > invocation.MaximumRows) return Refused("COSMIC_ROUTINE_LIMIT", "The routine returned more than the requested rows.");
                IReadOnlyDictionary<string, object> outValues = null;
                if (outQuery != null)
                {
                    var outRows = await RoutineRecordsAsync(transaction, outQuery, parameters, 2, cancellationToken).ConfigureAwait(false);
                    if (outRows.Count != 1) return Refused("COSMIC_ROUTINE_RESULT_SHAPE_INVALID", "A Neo4j out body returns exactly one record.");
                    outValues = outRows[0];
                }
                return new OASISResult<CosmicNativeRoutinePacket>(new CosmicNativeRoutinePacket(resultRows.AsReadOnly(), outValues,
                    string.Join("\n", new[] { rowsQuery, outQuery }.Where(text => text != null)))) { IsLoaded = true, LoadedCount = resultRows.Count };
            }
            if (held != null) return await Within(held.Transaction).ConfigureAwait(false);
            await using var session = driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
            await using var readTransaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            var result = await Within(readTransaction).ConfigureAwait(false);
            if (result.IsError) { await readTransaction.RollbackAsync().ConfigureAwait(false); return result; }
            await readTransaction.CommitAsync().ConfigureAwait(false);
            return result;
        }
        catch (NeoRoutineRefusedException cause) { return Refused(cause.Code, cause.Message, cause); }
        catch (ClientException cause) when (cause.Code?.Contains("AccessMode", StringComparison.Ordinal) == true || cause.Code?.Contains("Forbidden", StringComparison.Ordinal) == true)
        { return Refused("COSMIC_ROUTINE_WRITE_REFUSED", "Neo4j refused a write in the routine's read transaction: " + cause.Message, cause); }
        catch (Neo4jException cause) { return Refused("COSMIC_ROUTINE_FAILED", "The Neo4j routine failed: " + cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The routine was cancelled.", cause); }
    }

    private static async Task<List<IReadOnlyDictionary<string, object>>> RoutineRecordsAsync(IAsyncTransaction transaction, string query,
        Dictionary<string, object> parameters, int limit, CancellationToken cancellationToken)
    {
        var cursor = await transaction.RunAsync(query, parameters).ConfigureAwait(false);
        var rows = new List<IReadOnlyDictionary<string, object>>();
        while (rows.Count < limit && await cursor.FetchAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var key in cursor.Current.Keys)
                row[key] = cursor.Current[key] switch
                {
                    null => null,
                    string or bool or long or double => cursor.Current[key],
                    _ => throw new NeoRoutineRefusedException("COSMIC_ROUTINE_RESULT_SHAPE_INVALID", "The routine value '" + key + "' is not a scalar.")
                };
            rows.Add(new ReadOnlyDictionary<string, object>(row));
        }
        await cursor.ConsumeAsync().ConfigureAwait(false);
        return rows;
    }

    private static string RewriteRoutineCypher(string text, IReadOnlyDictionary<string, object> parameters, bool reads, List<string> procedures)
    {
        static NeoRoutineRefusedException Refuse(string message) => new("COSMIC_ROUTINE_REFUSED", message);
        if (text.Contains("//") || text.Contains("/*") || text.Contains('`') || text.Contains(';'))
            throw Refuse("Cypher routine bodies may not contain comments, backticks or statement separators.");
        if (RoutinePattern.IsMatch(text)) throw Refuse("Cypher routine bodies may not contain graph patterns.");
        var output = new StringBuilder();
        var tokens = RoutineToken.Matches(text).Cast<Match>().Where(match => !string.IsNullOrWhiteSpace(match.Value)).ToArray();
        for (var index = 0; index < tokens.Length; index++)
        {
            var token = tokens[index].Value;
            var next = index + 1 < tokens.Length ? tokens[index + 1].Value : null;
            if (output.Length != 0) output.Append(' ');
            if (token[0] == '\'' || token[0] == '"' || char.IsDigit(token[0])) { output.Append(token); continue; }
            if (token[0] == '$')
            {
                var name = token.Substring(1);
                if (!parameters.ContainsKey(name)) throw Refuse("The Cypher routine references the undeclared parameter $" + name + ".");
                output.Append("$rt_" + name); continue;
            }
            if (token.Contains('.'))
            {
                if (reads && token.StartsWith("h.", StringComparison.Ordinal) && token.Count(c => c == '.') == 1)
                {
                    if (!RoutineFields.TryGetValue(token.Substring(2), out var field))
                        throw Refuse("Cypher routines read canonical fields only: h." + string.Join(", h.", RoutineFields.Keys) + ".");
                    output.Append(field); continue;
                }
                if (!reads && index == 1 && string.Equals(tokens[0].Value, "CALL", StringComparison.OrdinalIgnoreCase) && next == "(")
                { procedures.Add(token); output.Append(token); continue; }
                throw Refuse("The Cypher routine reads the property or procedure '" + token + "', which is not admitted here.");
            }
            if (char.IsLetter(token[0]) || token[0] == '_')
            {
                if (next == "(" && RoutineCypherFunctions.Contains(token)) { output.Append(token); continue; }
                if (RoutineWords.Contains(token)) { output.Append(token); continue; }
                if (!reads && index == 0 && string.Equals(token, "CALL", StringComparison.OrdinalIgnoreCase)) { output.Append(token); continue; }
                if (!reads && string.Equals(token, "YIELD", StringComparison.OrdinalIgnoreCase) && procedures.Count != 0) { output.Append(token); continue; }
                if (RefusedRoutineWords.Contains(token) || next == "(")
                    throw new NeoRoutineRefusedException(IsWriteWord(token) ? "COSMIC_ROUTINE_WRITE_REFUSED" : "COSMIC_ROUTINE_REFUSED",
                        "The Cypher routine uses the refused clause or function '" + token + "'.");
                output.Append(token); continue; // a result alias or a yielded procedure column
            }
            if (token is "=" or "<>" or "<=" or ">=" or "=~" or "<" or ">" or "+" or "-" or "*" or "/" or "%" or "(" or ")" or ",")
            { output.Append(token); continue; }
            throw Refuse("The Cypher routine uses the refused symbol '" + token + "' (maps, lists, labels and patterns are not allowed).");
        }
        var rewritten = output.ToString();
        var first = tokens.Length == 0 ? "" : tokens[0].Value;
        if (reads ? !(first.Equals("WHERE", StringComparison.OrdinalIgnoreCase) || first.Equals("RETURN", StringComparison.OrdinalIgnoreCase) || first.Equals("WITH", StringComparison.OrdinalIgnoreCase))
            : !(first.Equals("RETURN", StringComparison.OrdinalIgnoreCase) || first.Equals("CALL", StringComparison.OrdinalIgnoreCase)))
            throw Refuse(reads ? "A holon-reading Cypher routine continues the visible rows with WHERE, WITH or RETURN."
                : "A holon-free Cypher routine is a RETURN expression or a CALL of a READ procedure.");
        return rewritten;
    }

    private static bool IsWriteWord(string word)
        => word.ToUpperInvariant() is "CREATE" or "MERGE" or "SET" or "DELETE" or "DETACH" or "REMOVE" or "DROP" or "ALTER" or "INSERT" or "FOREACH" or "LOAD";
}
