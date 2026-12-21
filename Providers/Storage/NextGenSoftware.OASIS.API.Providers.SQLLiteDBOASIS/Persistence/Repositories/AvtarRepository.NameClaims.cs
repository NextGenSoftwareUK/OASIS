using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories
{
    public partial class AvatarRepository
    {
        public const string CreateNameClaimTable =
            "CREATE TABLE IF NOT EXISTS AvatarNameClaim(Name TEXT NOT NULL PRIMARY KEY, AvatarId TEXT NOT NULL);"
            + "CREATE TABLE IF NOT EXISTS AvatarNameConflict(AvatarId TEXT NOT NULL, Kind TEXT NOT NULL, HeldByAvatarId TEXT NOT NULL, DetectedUtc TEXT NOT NULL);"
            + "CREATE INDEX IF NOT EXISTS oasis_avatar_username_nocase ON Avatar(Username COLLATE NOCASE);"
            + "CREATE INDEX IF NOT EXISTS oasis_avatar_email_nocase ON Avatar(Email COLLATE NOCASE)";

        // Accounts made before the switch have no claim. NOCASE folds ASCII letters only.
        private static string ExistingAvatarSql(string claim) =>
            $"SELECT Id AS Value FROM Avatar WHERE {(claim.StartsWith("u:") ? "Username" : "Email")} = {{0}} COLLATE NOCASE AND lower(Id) <> lower({{1}}) LIMIT 1";

        public OASISResult<bool> IsAvatarNameTaken(string claim)
        {
            try
            {
                var value = claim.Substring(2);
                return new OASISResult<bool>(
                    _dbContext.Database.SqlQueryRaw<string>("SELECT AvatarId AS Value FROM AvatarNameClaim WHERE Name = {0}", claim).AsEnumerable().Any()
                    || _dbContext.Database.SqlQueryRaw<string>(ExistingAvatarSql(claim), value, "").AsEnumerable().Any());
            }
            catch (Exception ex)
            {
                return new OASISResult<bool> { IsError = true, Exception = ex, Message = "The name check failed." };
            }
        }

        // Call inside the transaction that writes the avatar. Returns the refusal message when another avatar holds a name.
        private async Task<string> ClaimNamesAsync(string avatarId, string username, string email)
        {
            if (!_uniqueAvatarNames()) return null;

            var stored = await _dbContext.Avatars.AsNoTracking().Where(row => row.Id == avatarId)
                .Select(row => new { row.Username, row.Email }).FirstOrDefaultAsync();
            var wanted = AvatarNameClaim.For(username, email);
            var previous = AvatarNameClaim.For(stored?.Username, stored?.Email);

            foreach (var claim in wanted.Where(item => !previous.ContainsKey(item.Key)))
            {
                // A replica write was already accepted elsewhere: it is applied, and a clash is recorded instead.
                var replica = OASISRequestContext.IsReplicaWrite;

                if (!replica && (await _dbContext.Database.SqlQueryRaw<string>(ExistingAvatarSql(claim.Key), claim.Value, avatarId).ToListAsync()).Count > 0)
                    return AvatarNameClaim.TakenMessage(claim.Key);

                // Inserts, or matches our own claim; another owner's claim changes no row.
                var rows = await _dbContext.Database.ExecuteSqlRawAsync(
                    "INSERT INTO AvatarNameClaim(Name, AvatarId) VALUES ({0}, {1}) ON CONFLICT(Name) DO UPDATE SET AvatarId=AvatarId WHERE AvatarId={1}",
                    claim.Key, avatarId);
                if (rows != 0) continue;
                if (!replica) return AvatarNameClaim.TakenMessage(claim.Key);

                await _dbContext.Database.ExecuteSqlRawAsync(
                    "INSERT INTO AvatarNameConflict(AvatarId, Kind, HeldByAvatarId, DetectedUtc) SELECT {0}, {1}, AvatarId, {2} FROM AvatarNameClaim WHERE Name={3}",
                    avatarId, AvatarNameClaim.Kind(claim.Key), DateTime.UtcNow.ToString("O"), claim.Key);
                LoggingManager.Log($"Replica write for avatar {avatarId}: its {AvatarNameClaim.Kind(claim.Key)} is held by another avatar. Applied; see {AvatarNameClaim.ConflictStore}.", LogType.Warning);
            }

            foreach (var released in previous.Keys.Where(key => !wanted.ContainsKey(key)))
                await _dbContext.Database.ExecuteSqlRawAsync("DELETE FROM AvatarNameClaim WHERE Name={0} AND AvatarId={1}", released, avatarId);

            return null;
        }

        // The unique indexes on Avatar refused the row: nothing was written.
        private static string TakenByIndex(Exception cause, IAvatar avatar)
        {
            for (var error = cause; error != null; error = error.InnerException)
                if (error is SqliteException { SqliteErrorCode: 19 } sqlite)
                {
                    if (sqlite.Message.Contains("Avatar.Username")) return AvatarNameClaim.TakenMessage("u:");
                    if (sqlite.Message.Contains("Avatar.Email")) return AvatarNameClaim.TakenMessage("e:");
                }
            return null;
        }
    }
}
