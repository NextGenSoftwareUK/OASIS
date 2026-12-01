using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private const int SqliteOk = 0, SqliteDeny = 1, SqliteRead = 20, SqliteSelect = 21, SqliteFunction = 31, SqliteRecursive = 33;
    private const string VisibleTable = "cosmic_visible";

    // Pure scalar and aggregate functions only; anything else (load_extension, readfile, the COSMIC
    // native hooks, ...) is denied by the authorizer.
    private static readonly HashSet<string> NativeReadFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "lower","upper","length","substr","substring","instr","trim","ltrim","rtrim","replace","abs","round","coalesce","ifnull",
        "nullif","min","max","count","sum","avg","total","typeof","like","glob","date","datetime","julianday","strftime",
        "json_extract","json_type","json_valid","iif","printf","format","unicode","char","hex"
    };

    /// <summary>Q58 SQLite: materialize the caller's authorized visible rows into a bounded TEMP table, then run the
    /// caller's single SELECT under a SQLite authorizer that allows reads of that table only, pure functions only,
    /// and nothing else (no writes, pragmas, attach, other tables, schema or extension functions).</summary>
    public async Task<OASISResult<IReadOnlyList<Guid>>> ExecuteNativeReadAsync<T>(CosmicQueryPlan<T> plan, CosmicNativeRead read,
        int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<Guid>> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != ProviderType.SQLLiteDBOASIS)
            return Refused("CQL_PLAN_INVALID", "SQLite native reads require an exclusively SQLite plan.");
        if (read == null || read.Dialect != CosmicNativeReadDialect.SqliteSql)
            return Refused("CQL_CAPABILITY_UNSUPPORTED", "SQLite runs SQLite SQL native reads only.");
        if (maximumResults < 1 || maximumResults > 10000)
            return Refused("CQL_QUERY_LIMIT", "SQLite native read result limit must be between one and 10,000.");
        var text = read.Text.Trim();
        if (text.Contains(';') || !(text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)))
            return Refused("COSMIC_NATIVE_READ_REFUSED", "A SQLite native read is exactly one SELECT (or WITH ... SELECT) statement.");
        var admission = SqliteCqlContract.Capabilities.AdmitPlan(plan);
        if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
        string visibleSql; CqlSqlTranslator translator;
        try
        {
            translator = new CqlSqlTranslator(plan.Query.ReadAccess);
            var predicate = translator.TranslateSource(plan.Query.Predicates);
            visibleSql = "CREATE TEMP TABLE " + VisibleTable + " AS SELECT * FROM Holon WHERE " + predicate + " LIMIT 10000";
        }
        catch (NotSupportedException cause) { return Refused("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }

        using var exclusive = _dbContext.GetService<IConcurrencyDetector>().EnterCriticalSection();
        var connection = (SqliteConnection)_dbContext.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await _dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var budget = new SqliteCqlReadBudget(connection, cancellationToken);
            await ExecuteNonQueryAsync(connection, "DROP TABLE IF EXISTS temp." + VisibleTable, null, cancellationToken).ConfigureAwait(false);
            try
            {
                await ExecuteNonQueryAsync(connection, visibleSql, translator.Parameters, cancellationToken).ConfigureAwait(false);
                budget.Check();
                var ids = new List<Guid>();
                string denied = null;
                SQLitePCL.delegate_authorizer authorizer = (_, action, first, second, database, _) =>
                {
                    switch (action)
                    {
                        case SqliteSelect: case SqliteRecursive: return SqliteOk;
                        case SqliteRead:
                            if (string.Equals(first.utf8_to_string(), VisibleTable, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(database.utf8_to_string(), "temp", StringComparison.OrdinalIgnoreCase)) return SqliteOk;
                            denied = "reads outside cosmic_visible";
                            return SqliteDeny;
                        case SqliteFunction:
                            if (NativeReadFunctions.Contains(second.utf8_to_string() ?? "")) return SqliteOk;
                            denied = "function " + second.utf8_to_string();
                            return SqliteDeny;
                        default:
                            denied = "statement action " + action;
                            return SqliteDeny;
                    }
                };
                SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle, authorizer, null);
                try
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = text;
                    foreach (var parameter in read.Parameters)
                        command.Parameters.AddWithValue("$" + parameter.Key,
                            parameter.Value is Guid id ? id.ToString("D").ToUpperInvariant() : parameter.Value is bool flag ? (flag ? 1 : 0) : parameter.Value);
                    using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        budget.Check();
                        if (ids.Count >= maximumResults)
                            return Refused("CQL_QUERY_LIMIT", "The native read returned more than the requested maximum rows.");
                        var value = reader.GetValue(0);
                        Guid parsed;
                        if (value is string textId && Guid.TryParse(textId, out parsed) || value is byte[] bytes && bytes.Length == 16 && (parsed = new Guid(bytes)) != Guid.Empty)
                            ids.Add(parsed);
                        else return Refused("COSMIC_NATIVE_READ_REFUSED", "The first selected column of a native read must be the holon Id.");
                    }
                }
                catch (SqliteException cause) when (denied != null)
                {
                    return Refused("COSMIC_NATIVE_READ_REFUSED", "The native read was refused: " + denied + ".", cause);
                }
                finally { SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle, (SQLitePCL.delegate_authorizer)null, null); GC.KeepAlive(authorizer); }
                return new OASISResult<IReadOnlyList<Guid>>(ids) { IsLoaded = true, LoadedCount = ids.Count };
            }
            finally
            {
                await ExecuteNonQueryAsync(connection, "DROP TABLE IF EXISTS temp." + VisibleTable, null, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (SqliteException cause) { return Refused("COSMIC_NATIVE_READ_FAILED", "The SQLite native read failed: " + cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The native read was cancelled.", cause); }
        finally { if (opened) await _dbContext.Database.CloseConnectionAsync().ConfigureAwait(false); }
    }

    private static async Task ExecuteNonQueryAsync(SqliteConnection connection, string sql, IEnumerable<SqliteParameter> parameters, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var parameter in parameters ?? Array.Empty<SqliteParameter>())
            command.Parameters.Add(new SqliteParameter(parameter.ParameterName, parameter.Value));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
