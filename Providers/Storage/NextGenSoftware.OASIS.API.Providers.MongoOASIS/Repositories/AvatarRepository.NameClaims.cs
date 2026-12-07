using System;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories
{
    public partial class AvatarRepository
    {
        // The claim's _id is the name, so MongoDB's own _id index is what makes it unique: no index to build, and
        // duplicates already in Avatar cannot stop this working.
        private IMongoCollection<BsonDocument> NameClaims => _dbContext.MongoDB.GetCollection<BsonDocument>(AvatarNameClaim.Store);

        private static FilterDefinition<BsonDocument> ClaimsOwnedBy(Guid avatarId) =>
            Builders<BsonDocument>.Filter.Eq("AvatarId", avatarId.ToString("D"));

        // Claims the names this write introduces and releases the ones it replaces, in one transaction with the write.
        private async Task<OASISResult<Avatar>> SaveClaimingNamesAsync(Avatar avatar, bool updating)
        {
            if (avatar.HolonId == Guid.Empty) avatar.HolonId = Guid.NewGuid();
            var owner = avatar.HolonId.ToString("D");
            var deadline = DateTime.UtcNow + _accountReadTimeout();

            for (var attempt = 1; ; attempt++)
            {
                using var session = await _dbContext.MongoClient.StartSessionAsync();
                session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority.With(journal: true)));
                var committing = false;
                var claiming = (Key: "", Value: "");
                try
                {
                    var stored = updating ? await _dbContext.Avatar.Find(session, x => x.HolonId == avatar.HolonId).FirstOrDefaultAsync() : null;
                    var wanted = AvatarNameClaim.For(avatar.Username, avatar.Email);
                    var previous = AvatarNameClaim.For(stored?.Username, stored?.Email);

                    foreach (var claim in wanted.Where(item => !previous.ContainsKey(item.Key)))
                    {
                        claiming = (claim.Key, claim.Value);
                        // Matches our own claim, or inserts; another owner's claim makes the insert a duplicate _id.
                        await NameClaims.UpdateOneAsync(session,
                            Builders<BsonDocument>.Filter.Eq("_id", claim.Key) & Builders<BsonDocument>.Filter.Eq("AvatarId", owner),
                            Builders<BsonDocument>.Update.SetOnInsert("AvatarId", owner), new UpdateOptions { IsUpsert = true });
                    }

                    foreach (var released in previous.Keys.Where(key => !wanted.ContainsKey(key)))
                        await NameClaims.DeleteOneAsync(session, Builders<BsonDocument>.Filter.Eq("_id", released) & ClaimsOwnedBy(avatar.HolonId));

                    var saved = await MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar, avatar, updating, false,
                        retainAccountHistory: _retainAccountHistory(), session: session);

                    if (saved.IsError)
                    {
                        await session.AbortTransactionAsync();
                        return saved;
                    }

                    committing = true;
                    await session.CommitTransactionAsync();
                    return saved;
                }
                catch (MongoException ex) when (!committing && IsDuplicateKey(ex))
                {
                    if (session.IsInTransaction) await session.AbortTransactionAsync();
                    return AvatarNameClaim.Taken<Avatar>(AvatarNameClaim.TakenMessage(claiming.Key, claiming.Value));
                }
                catch (MongoException ex) when (!committing && ex.HasErrorLabel("TransientTransactionError") && DateTime.UtcNow < deadline)
                {
                    // Another transaction holds the same claim and has not finished: run again once it has.
                    if (session.IsInTransaction) await session.AbortTransactionAsync();
                    await Task.Delay(Math.Min(10 * attempt, 200));
                }
                catch (Exception ex)
                {
                    Exception evidence = committing
                        ? new MongoTransactionReconciliationException(session.ServerSession.Id.ToJson(), session.WrappedCoreSession.CurrentTransaction.TransactionNumber, ex)
                        : ex;
                    if (!committing && session.IsInTransaction) await session.AbortTransactionAsync();
                    return new OASISResult<Avatar> { IsError = true, Exception = evidence, Message = "Mongo avatar save failed.", ErrorCount = 1 };
                }
            }
        }

        private static bool IsDuplicateKey(MongoException ex) =>
            ex is MongoWriteException write && write.WriteError?.Category == ServerErrorCategory.DuplicateKey
            || ex is MongoCommandException command && command.Code == 11000;
    }
}
