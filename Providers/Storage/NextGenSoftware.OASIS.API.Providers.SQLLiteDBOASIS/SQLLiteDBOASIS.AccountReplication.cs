using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

/// <summary>The account queue of one SQLite file. Triggers add the row in the same transaction as the account write, on
/// every write path, and only while targets are set. A row names a record and holds none of its values.</summary>
public partial class SQLLiteDBOASIS : IAccountReplicationStore
{
    private const string AccountTables =
        "CREATE TABLE IF NOT EXISTS CosmicAccountTarget (Target TEXT PRIMARY KEY NOT NULL);"
        + "CREATE TABLE IF NOT EXISTS CosmicAccountApply (Applying INTEGER NOT NULL);"
        + "CREATE TABLE IF NOT EXISTS CosmicAccountOutbox (Sequence INTEGER PRIMARY KEY AUTOINCREMENT, Target TEXT NOT NULL, "
        + "Kind INTEGER NOT NULL, RecordId TEXT NOT NULL, SessionsOnly INTEGER NOT NULL, Held INTEGER NOT NULL DEFAULT 0);";

    // Columns whose change is more than a change of sessions. The revocation cutoff in the metadata is part of a session.
    private static readonly string AccountUnchanged = string.Join(" AND ", new[]
        {
            "Password", "Email", "Username", "AvatarType", "IsActive", "DeletedDate", "VerificationToken", "ResetToken",
            "Title", "FirstName", "LastName", "ProviderWalletsJson", "ProviderKeysJson"
        }.Select(column => $"OLD.{column} IS NEW.{column}"))
        + " AND json_remove(OLD.MetaDataJson,'$.oasis_session_revoked_before_utc') IS json_remove(NEW.MetaDataJson,'$.oasis_session_revoked_before_utc')";

    private static string AccountTrigger(string table, string operation, AccountRecordKind kind, string id, string sessionsOnly)
        => $"CREATE TRIGGER IF NOT EXISTS oasis_account_{table}_{operation} AFTER {operation} ON {table} "
           + "WHEN NOT EXISTS (SELECT 1 FROM CosmicAccountApply) BEGIN "
           + "INSERT INTO CosmicAccountOutbox (Target,Kind,RecordId,SessionsOnly) "
           + $"SELECT Target,{(int)kind},{id},{sessionsOnly} FROM CosmicAccountTarget; END;";

    private static string AccountTriggers =>
        AccountTrigger("Avatar", "INSERT", AccountRecordKind.Avatar, "NEW.Id", "0")
        + AccountTrigger("Avatar", "UPDATE", AccountRecordKind.Avatar, "NEW.Id", $"CASE WHEN {AccountUnchanged} THEN 1 ELSE 0 END")
        + AccountTrigger("Avatar", "DELETE", AccountRecordKind.Avatar, "OLD.Id", "0")
        + AccountTrigger("RefreshTokens", "INSERT", AccountRecordKind.Avatar, "NEW.AvatarId", "1")
        + AccountTrigger("RefreshTokens", "UPDATE", AccountRecordKind.Avatar, "NEW.AvatarId", "1")
        + AccountTrigger("RefreshTokens", "DELETE", AccountRecordKind.Avatar, "OLD.AvatarId", "1")
        + AccountTrigger("AvatarDetail", "INSERT", AccountRecordKind.AvatarDetail, "NEW.Id", "0")
        + AccountTrigger("AvatarDetail", "UPDATE", AccountRecordKind.AvatarDetail, "NEW.Id", "0")
        + AccountTrigger("AvatarDetail", "DELETE", AccountRecordKind.AvatarDetail, "OLD.Id", "0");

    private volatile bool _queuesAccountWrites;
    public bool QueuesAccountWrites => _queuesAccountWrites;

    public async Task<OASISResult<bool>> SetAccountReplicationTargetsAsync(IReadOnlyCollection<ProviderType> targets)
    {
        var set = await AccountQueueAsync(async (connection, transaction) =>
        {
            // With nothing to queue for, a file that never queued is left as it is.
            if (targets.Count == 0)
            {
                await using var exists = Command(connection, transaction,
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='CosmicAccountTarget'");
                if (Convert.ToInt64(await exists.ExecuteScalarAsync().ConfigureAwait(false)) == 0) return true;
            }
            await RunAsync(connection, transaction, AccountTables + "DELETE FROM CosmicAccountTarget;").ConfigureAwait(false);
            foreach (var target in targets)
                await RunAsync(connection, transaction, "INSERT OR IGNORE INTO CosmicAccountTarget (Target) VALUES ($p0)",
                    target.ToString()).ConfigureAwait(false);
            if (targets.Count > 0) await RunAsync(connection, transaction, AccountTriggers).ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);
        if (!set.IsError) _queuesAccountWrites = targets.Count > 0;
        return set;
    }

    public Task<OASISResult<IReadOnlyList<AccountChange>>> ReadAccountChangesAsync(ProviderType target)
        => AccountQueueAsync<IReadOnlyList<AccountChange>>(async (connection, transaction) =>
        {
            await RunAsync(connection, transaction, AccountTables).ConfigureAwait(false);
            var changes = new List<AccountChange>();
            await using var command = Command(connection, transaction,
                "SELECT Sequence,Kind,RecordId,SessionsOnly,Held FROM CosmicAccountOutbox WHERE Target=$p0 ORDER BY Sequence",
                target.ToString());
            await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
            while (await reader.ReadAsync().ConfigureAwait(false))
                changes.Add(new AccountChange
                {
                    Token = reader.GetInt64(0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Kind = (AccountRecordKind)reader.GetInt32(1),
                    RecordId = Guid.Parse(reader.GetString(2)),
                    SessionsOnly = reader.GetInt32(3) == 1,
                    Held = reader.GetInt32(4) == 1
                });
            return changes;
        });

    public Task<OASISResult<bool>> CompleteAccountChangesAsync(IReadOnlyCollection<string> tokens)
        => ForEachAccountChangeAsync(tokens, "DELETE FROM CosmicAccountOutbox WHERE Sequence=$p0");

    public Task<OASISResult<bool>> HoldAccountChangesAsync(IReadOnlyCollection<string> tokens)
        => ForEachAccountChangeAsync(tokens, "UPDATE CosmicAccountOutbox SET Held=1 WHERE Sequence=$p0");

    private Task<OASISResult<bool>> ForEachAccountChangeAsync(IReadOnlyCollection<string> tokens, string sql)
        => AccountQueueAsync(async (connection, transaction) =>
        {
            foreach (var token in tokens)
                await RunAsync(connection, transaction, sql,
                    long.Parse(token, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
            return true;
        });

    public async Task<OASISResult<IAvatar>> ReadAccountAsync(Guid id)
    {
        var loaded = await _avatarRepository.LoadAvatarAsync(id).ConfigureAwait(false);
        return loaded.ErrorCode == OASISResultErrorCodes.RecordNotFound && !loaded.IsError
            ? new OASISResult<IAvatar>() : loaded;
    }

    public async Task<OASISResult<IAvatarDetail>> ReadAccountDetailAsync(Guid id)
    {
        try
        {
            var key = id.ToString();
            var exists = await _appDataContext.AvatarDetails.AsNoTracking().AnyAsync(row => row.Id == key).ConfigureAwait(false);
            return exists ? await _avatarDetailRepository.LoadAvatarDetailAsync(id).ConfigureAwait(false)
                : new OASISResult<IAvatarDetail>();
        }
        catch (Exception cause) { return new() { IsError = true, Message = "The account detail could not be read.", Exception = cause }; }
    }

    public Task<OASISResult<bool>> ApplyAccountReplicaAsync(IAvatar avatar)
        => ApplyAsync(async () =>
        {
            ((AvatarRepository)_avatarRepository).StageAvatarReplica(avatar);
            await _appDataContext.SaveChangesAsync().ConfigureAwait(false);
        });

    public Task<OASISResult<bool>> ApplyAccountDetailReplicaAsync(IAvatarDetail detail)
        => ApplyAsync(async () =>
        {
            var saved = await _avatarDetailRepository.SaveAvatarDetailAsync(detail).ConfigureAwait(false);
            if (saved.IsError) throw new InvalidOperationException("The account detail was not written.", saved.Exception);
        });

    public Task<OASISResult<bool>> ApplyAccountRemovalAsync(AccountRecordKind kind, Guid id)
        => ApplyAsync(async () =>
        {
            var key = id.ToString();
            if (kind == AccountRecordKind.Avatar)
            {
                await _appDataContext.Database.ExecuteSqlRawAsync("DELETE FROM RefreshTokens WHERE AvatarId={0}", key).ConfigureAwait(false);
                await _appDataContext.Database.ExecuteSqlRawAsync("DELETE FROM Avatar WHERE Id={0}", key).ConfigureAwait(false);
            }
            else await _appDataContext.Database.ExecuteSqlRawAsync("DELETE FROM AvatarDetail WHERE Id={0}", key).ConfigureAwait(false);
        });

    // The marker is inside the write's transaction, so no other writer ever sees it and only this write is not queued.
    private async Task<OASISResult<bool>> ApplyAsync(Func<Task> write)
    {
        try
        {
            _appDataContext.ChangeTracker.Clear();
            await using var transaction = await _appDataContext.Database.BeginTransactionAsync().ConfigureAwait(false);
            await _appDataContext.Database.ExecuteSqlRawAsync(AccountTables).ConfigureAwait(false);
            await _appDataContext.Database.ExecuteSqlRawAsync("INSERT INTO CosmicAccountApply (Applying) VALUES (1)").ConfigureAwait(false);
            await write().ConfigureAwait(false);
            await _appDataContext.Database.ExecuteSqlRawAsync("DELETE FROM CosmicAccountApply").ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
            return new OASISResult<bool>(true);
        }
        catch (Exception cause) { return new() { IsError = true, Message = "The account replica was not written.", Exception = cause }; }
        finally { _appDataContext.ChangeTracker.Clear(); }
    }

    private async Task<OASISResult<T>> AccountQueueAsync<T>(Func<SqliteConnection, SqliteTransaction, Task<T>> work)
    {
        try
        {
            await using var connection = new SqliteConnection(_ownConnectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction(deferred: false);
            var value = await work(connection, transaction).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
            return new OASISResult<T> { Result = value };
        }
        catch (Exception cause) { return new() { IsError = true, Message = "The account queue could not be used.", Exception = cause }; }
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction transaction, string sql,
        params object[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (var index = 0; index < values.Length; index++) command.Parameters.AddWithValue("$p" + index, values[index]);
        return command;
    }

    private static async Task RunAsync(SqliteConnection connection, SqliteTransaction transaction, string sql,
        params object[] values)
    {
        await using var command = Command(connection, transaction, sql, values);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }
}
