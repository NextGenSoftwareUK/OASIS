using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories
{
    public partial class AvatarRepository
    {
        public const string CreateNameClaimTable =
            "CREATE TABLE IF NOT EXISTS AvatarNameClaim(Name TEXT NOT NULL PRIMARY KEY, AvatarId TEXT NOT NULL)";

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
                // Inserts, or matches our own claim; another owner's claim changes no row.
                var rows = await _dbContext.Database.ExecuteSqlRawAsync(
                    "INSERT INTO AvatarNameClaim(Name, AvatarId) VALUES ({0}, {1}) ON CONFLICT(Name) DO UPDATE SET AvatarId=AvatarId WHERE AvatarId={1}",
                    claim.Key, avatarId);
                if (rows == 0) return AvatarNameClaim.TakenMessage(claim.Key, claim.Value);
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
                    if (sqlite.Message.Contains("Avatar.Username")) return AvatarNameClaim.TakenMessage("u:", avatar.Username);
                    if (sqlite.Message.Contains("Avatar.Email")) return AvatarNameClaim.TakenMessage("e:", avatar.Email);
                }
            return null;
        }
    }
}
