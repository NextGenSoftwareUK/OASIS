using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    private const int RoutineOk = 0, RoutineDeny = 1, RoutineRead = 20, RoutineSelect = 21, RoutineFunction = 31, RoutineRecursive = 33;
    private const string RoutineVisibleTable = "cosmic_routine_visible";

    // Pure built-in scalar and aggregate functions. Everything else (load_extension, readfile, the COSMIC
    // connection hooks, ...) is denied by the authorizer unless the routine itself registered it.
    private static readonly HashSet<string> RoutineFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "lower","upper","length","substr","substring","instr","trim","ltrim","rtrim","replace","abs","round","coalesce","ifnull",
        "nullif","min","max","count","sum","avg","total","typeof","like","glob","iif","printf","format","unicode","char","hex",
        "date","datetime","julianday","strftime","json_extract","json_type","json_valid"
    };

    /// <summary>Q59 SQLite: a reviewed SELECT routine. Holon-reading routines read only <c>cosmic_routine_visible</c>, a
    /// bounded TEMP table holding the caller's authorized visible rows; no-holon routines read no table. A SQLite
    /// authorizer enforces it (writes, pragmas, attach, schema, other tables and unregistered functions are denied).
    /// Routine-declared application functions are registered with <c>SqliteConnection.CreateFunction</c> for the call
    /// only. Parameters are bound as <c>$name</c>. Runs on the current (held) transaction when there is one.</summary>
    internal async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
        CancellationToken cancellationToken)
    {
        OASISResult<CosmicNativeRoutinePacket> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (invocation?.Routine == null || invocation.Body == null || invocation.Parameters == null)
            return Refused("COSMIC_ROUTINE_INVALID", "An admitted routine invocation is required.");
        var routine = invocation.Routine;
        var reads = routine.Access == CosmicNativeRoutineAccess.ReadsHolons;
        if (routine.Access == CosmicNativeRoutineAccess.Writes) return Refused("COSMIC_ROUTINE_WRITE_UNSUPPORTED", "Write routines are not admitted.");
        var texts = new[] { invocation.Body.Rows, invocation.Body.Out };
        foreach (var text in texts.Where(text => text != null).Select(text => text.Trim()))
            if (text.Contains(';') || !(text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)))
                return Refused("COSMIC_ROUTINE_REFUSED", "A SQLite routine body is exactly one SELECT (or WITH ... SELECT) statement.");
        string visibleSql = null; CqlSqlTranslator translator = null;
        if (reads)
        {
            var plan = invocation.Visible;
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != ProviderType.SQLLiteDBOASIS || plan.Query.ReadAccess == null)
                return Refused("CQL_PLAN_INVALID", "A holon-reading SQLite routine requires the caller's exclusively SQLite visible plan.");
            var admission = SqliteCqlContract.Capabilities.AdmitPlan(plan);
            if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
            if (plan.Query.Model?.UsesTypeFragments == true || plan.Query.ConcreteTypeManifests.Count != 0)
                return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native routines run over plain holon sources, not type-fragment or concrete-type sources.");
            try
            {
                translator = new CqlSqlTranslator(plan.Query.ReadAccess);
                var predicate = translator.TranslateSource(plan.Query.Predicates);
                if (translator.HasRelationship) return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native routines cannot run over relationship-scoped sources.");
                visibleSql = "CREATE TEMP TABLE " + RoutineVisibleTable + " AS SELECT * FROM Holon WHERE " + predicate + " LIMIT 10000";
            }
            catch (NotSupportedException cause) { return Refused("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        }
        var functions = routine.SqliteFunctions.ToDictionary(function => function.Name, StringComparer.OrdinalIgnoreCase);

        using var exclusive = _dbContext.GetService<IConcurrencyDetector>().EnterCriticalSection();
        var connection = (SqliteConnection)_dbContext.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await _dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction() as SqliteTransaction;
        try
        {
            using var budget = new SqliteCqlReadBudget(connection, cancellationToken);
            if (reads) await RoutineNonQueryAsync(connection, transaction, "DROP TABLE IF EXISTS temp." + RoutineVisibleTable, null, cancellationToken).ConfigureAwait(false);
            try
            {
                if (reads)
                {
                    await RoutineNonQueryAsync(connection, transaction, visibleSql, translator.Parameters, cancellationToken).ConfigureAwait(false);
                    budget.Check();
                }
                foreach (var function in functions.Values)
                {
                    var body = function.Body;
                    connection.CreateFunction<object>(function.Name, arguments => body(arguments), isDeterministic: true);
                }
                string denied = null;
                SQLitePCL.delegate_authorizer authorizer = (_, action, first, second, database, _) =>
                {
                    switch (action)
                    {
                        case RoutineSelect: case RoutineRecursive: return RoutineOk;
                        case RoutineRead:
                            if (reads && string.Equals(first.utf8_to_string(), RoutineVisibleTable, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(database.utf8_to_string(), "temp", StringComparison.OrdinalIgnoreCase)) return RoutineOk;
                            denied = reads ? "reads outside " + RoutineVisibleTable : "a holon-free routine reading a table";
                            return RoutineDeny;
                        case RoutineFunction:
                            var name = second.utf8_to_string() ?? "";
                            if (RoutineFunctions.Contains(name) || functions.ContainsKey(name)) return RoutineOk;
                            denied = "function " + name;
                            return RoutineDeny;
                        default:
                            denied = "statement action " + action;
                            return RoutineDeny;
                    }
                };
                SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle, authorizer, null);
                try
                {
                    var rows = new List<IReadOnlyDictionary<string, object>>();
                    if (invocation.Body.Rows != null)
                        foreach (var row in await RoutineRowsAsync(connection, transaction, invocation.Body.Rows, invocation.Parameters, invocation.MaximumRows + 1, budget, cancellationToken).ConfigureAwait(false))
                            rows.Add(row);
                    if (rows.Count > invocation.MaximumRows) return Refused("COSMIC_ROUTINE_LIMIT", "The routine returned more than the requested rows.");
                    IReadOnlyDictionary<string, object> outValues = null;
                    if (invocation.Body.Out != null)
                    {
                        var outRows = await RoutineRowsAsync(connection, transaction, invocation.Body.Out, invocation.Parameters, 2, budget, cancellationToken).ConfigureAwait(false);
                        if (outRows.Count != 1) return Refused("COSMIC_ROUTINE_RESULT_SHAPE_INVALID", "A SQLite out body returns exactly one row.");
                        outValues = outRows[0];
                    }
                    return new OASISResult<CosmicNativeRoutinePacket>(new CosmicNativeRoutinePacket(rows.AsReadOnly(), outValues,
                        string.Join("\n", texts.Where(text => text != null)))) { IsLoaded = true, LoadedCount = rows.Count };
                }
                catch (SqliteException cause) when (denied != null)
                {
                    return Refused(denied.StartsWith("statement action", StringComparison.Ordinal) ? "COSMIC_ROUTINE_WRITE_REFUSED" : "COSMIC_ROUTINE_REFUSED",
                        "The SQLite routine was refused by the authorizer: " + denied + ".", cause);
                }
                finally
                {
                    SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle, (SQLitePCL.delegate_authorizer)null, null);
                    GC.KeepAlive(authorizer);
                    foreach (var function in functions.Values) connection.CreateFunction<object>(function.Name, (Func<object[], object>)null);
                }
            }
            finally
            {
                if (reads) await RoutineNonQueryAsync(connection, transaction, "DROP TABLE IF EXISTS temp." + RoutineVisibleTable, null, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (SqliteException cause) { return Refused("COSMIC_ROUTINE_FAILED", "The SQLite routine failed: " + cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The routine was cancelled.", cause); }
        catch (Exception cause) when (cause is InvalidOperationException or TimeoutException)
        { return Refused("COSMIC_ROUTINE_FAILED", "The SQLite routine failed: " + cause.Message, cause); }
        finally { if (opened) await _dbContext.Database.CloseConnectionAsync().ConfigureAwait(false); }
    }

    private static async Task<IReadOnlyList<IReadOnlyDictionary<string, object>>> RoutineRowsAsync(SqliteConnection connection,
        SqliteTransaction transaction, string text, IReadOnlyDictionary<string, object> parameters, int limit, SqliteCqlReadBudget budget,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = text;
        foreach (var parameter in parameters)
            command.Parameters.AddWithValue("$" + parameter.Key, parameter.Value switch
            {
                Guid id => id.ToString("D").ToUpperInvariant(),
                bool flag => flag ? 1L : 0L,
                var value => value
            });
        var rows = new List<IReadOnlyDictionary<string, object>>();
        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (rows.Count < limit && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            budget.Check();
            var row = new Dictionary<string, object>(StringComparer.Ordinal);
            for (var index = 0; index < reader.FieldCount; index++)
            {
                var name = reader.GetName(index);
                if (row.ContainsKey(name)) throw new InvalidOperationException("The SQLite routine returns the column '" + name + "' twice.");
                row[name] = reader.IsDBNull(index) ? null : reader.GetValue(index);
            }
            rows.Add(new ReadOnlyDictionary<string, object>(row));
        }
        return rows;
    }

    private static async Task RoutineNonQueryAsync(SqliteConnection connection, SqliteTransaction transaction, string sql,
        IEnumerable<SqliteParameter> parameters, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters ?? Array.Empty<SqliteParameter>())
            command.Parameters.Add(new SqliteParameter(parameter.ParameterName, parameter.Value));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
