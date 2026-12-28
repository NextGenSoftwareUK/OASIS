using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private const string ReceiptNodes = "json_each(CASE WHEN json_type(CosmicWriteReceipt.ResultJson,'$.graph')='text' "
        + "THEN json_extract(CosmicWriteReceipt.ResultJson,'$.graph') ELSE CosmicWriteReceipt.ResultJson END,'$.nodes')";

    /// <summary>Reads the stored record whether or not it is deleted. Read only.</summary>
    internal Task<HolonPurgeSubject> GetPurgeSubjectAsync(Guid holonId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = holonId.ToString("D");
        using var concrete = OpenConcreteReadScope(pointOnly: true);
        var row = concrete.HydratePoint(concrete.PointRows.IgnoreQueryFilters().AsNoTracking().SingleOrDefault(value => value.Id == id));
        _dbContext.Database.OpenConnection();
        try
        {
            using var count = _dbContext.Database.GetDbConnection().CreateCommand();
            count.CommandText = "SELECT count(*) FROM CosmicHolonRevision WHERE HolonId=$id";
            var parameter = count.CreateParameter(); parameter.ParameterName = "$id"; parameter.Value = id; count.Parameters.Add(parameter);
            var versions = Convert.ToInt32(count.ExecuteScalar()) + (row == null ? 0 : 1);
            if (row == null)
                return Task.FromResult(new HolonPurgeSubject { Id = holonId, Exists = versions > 0, VersionCount = versions });
            var holon = GetHolonFromEntity(row);
            return Task.FromResult(new HolonPurgeSubject
            {
                Id = holonId, Exists = true, Holon = holon, CreatedByAvatarId = holon.CreatedByAvatarId,
                IsDeleted = holon.DeletedDate != DateTime.MinValue, DeletedDate = holon.DeletedDate, VersionCount = versions
            });
        }
        finally { _dbContext.Database.CloseConnection(); }
    }

    /// <summary>
    /// Removes every saved version, replica head, receipt, preparation and queued payload of one holon in one immediate
    /// transaction, and leaves the purge marker. Messages never carry holon content.
    /// </summary>
    internal Task<HolonPurgeStoreOutcome> PurgeHolonAsync(Guid holonId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_dbContext.Database.CurrentTransaction != null || _dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("A purge must own its transaction.");
        var id = holonId.ToString("D");
        _dbContext.Database.OpenConnection();
        try
        {
            var connection = (SqliteConnection)_dbContext.Database.GetDbConnection();
            // Freed pages are overwritten, so removed content does not stay in the file.
            using (var secure = connection.CreateCommand()) { secure.CommandText = "PRAGMA secure_delete=ON"; secure.ExecuteNonQuery(); }
            var versions = 0; var unreadable = 0; var related = 0;
            using (var native = connection.BeginTransaction(deferred: false))
            using (var enlisted = _dbContext.Database.UseTransaction(native))
            {
                SqliteCommand Command(string sql, params (string Name, object Value)[] parameters)
                {
                    var command = connection.CreateCommand(); command.Transaction = native; command.CommandText = sql;
                    command.Parameters.AddWithValue("$id", id);
                    foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
                    return command;
                }
                int Run(string sql, params (string Name, object Value)[] parameters)
                {
                    using var command = Command(sql, parameters);
                    return command.ExecuteNonQuery();
                }
                long Scalar(string sql)
                {
                    using var command = Command(sql);
                    return Convert.ToInt64(command.ExecuteScalar() ?? 0L);
                }

                var lastVersion = Scalar("SELECT coalesce(max(Version),0) FROM (SELECT Version FROM Holon WHERE Id=$id "
                    + "UNION ALL SELECT Version FROM CosmicHolonRevision WHERE HolonId=$id)");
                using (var concrete = OpenConcreteReadScope(pointOnly: true))
                {
                    var row = concrete.HydratePoint(concrete.PointRows.IgnoreQueryFilters().AsNoTracking().SingleOrDefault(value => value.Id == id));
                    if (row != null)
                    {
                        DetachOwnedFailedWrites(new[] { row.Id }, true);
                        concrete.DeleteCapturedPayload(row);
                        _dbContext.Holons.Remove(row);
                        _dbContext.SaveChanges();
                        versions++;
                    }
                }
                versions += Run("DELETE FROM CosmicHolonRevision WHERE HolonId=$id");
                related += Run("DELETE FROM CosmicReplicaHead WHERE HolonId=$id");
                if (Scalar("SELECT count(*) FROM sqlite_master WHERE type='table' AND name='CosmicUniqueKey'") != 0)
                    Run("DELETE FROM CosmicUniqueKey WHERE HolonId=$id");
                related += Run("DELETE FROM CosmicWritePreparation WHERE EXISTS(SELECT 1 FROM json_each(CosmicWritePreparation.PayloadJson) p "
                    + "WHERE lower(json_extract(p.value,'$.id'))=$id)");
                related += Run("DELETE FROM CosmicWriteReceipt WHERE EXISTS(SELECT 1 FROM " + ReceiptNodes + " n WHERE lower(json_extract(n.value,'$.id'))=$id)");

                var queued = new List<(long Sequence, string Payload)>();
                using (var select = Command("SELECT Sequence,PayloadJson FROM CosmicHolonOutbox WHERE instr(PayloadJson,$id)>0"))
                using (var reader = select.ExecuteReader())
                    while (reader.Read()) queued.Add((reader.GetInt64(0), reader.GetString(1)));
                foreach (var (sequence, payload) in queued)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string rewritten;
                    try { rewritten = CommittedHolonReplicaPayload.WithoutHolon(payload, holonId); }
                    catch (InvalidDataException) { unreadable++; continue; }
                    if (rewritten == null)
                    {
                        Run("DELETE FROM CosmicHolonOutboxInitializationCompletion WHERE Sequence=$sequence", ("$sequence", sequence));
                        related += Run("DELETE FROM CosmicHolonOutbox WHERE Sequence=$sequence", ("$sequence", sequence));
                    }
                    else if (rewritten != payload)
                        related += Run("UPDATE CosmicHolonOutbox SET PayloadJson=$payload,PayloadDigest=$digest WHERE Sequence=$sequence",
                            ("$sequence", sequence), ("$payload", rewritten),
                            ("$digest", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rewritten)))));
                }

                Run("INSERT INTO CosmicPurgedHolon(HolonId,LastVersion,PurgedAtUtc) VALUES($id,$version,$at) "
                    + "ON CONFLICT(HolonId) DO UPDATE SET LastVersion=max(LastVersion,excluded.LastVersion)",
                    ("$version", lastVersion), ("$at", DateTime.UtcNow.ToString("O")));
                enlisted.Commit();
            }
            using (var checkpoint = connection.CreateCommand()) { checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)"; checkpoint.ExecuteNonQuery(); }
            return Task.FromResult(new HolonPurgeStoreOutcome
            {
                Store = "SQLLiteDBOASIS", VersionsRemoved = versions,
                State = unreadable > 0 ? HolonPurgeStoreState.NotPurged
                    : versions + related == 0 ? HolonPurgeStoreState.NothingToPurge : HolonPurgeStoreState.Purged,
                Message = unreadable > 0 ? unreadable + " queued payload(s) could not be rewritten and still carry this holon; everything else was removed."
                    : versions + related == 0 ? "No record found; the purge marker was recorded."
                    : "All saved versions and queued copies were removed."
            });
        }
        finally { _dbContext.Database.CloseConnection(); }
    }
}
