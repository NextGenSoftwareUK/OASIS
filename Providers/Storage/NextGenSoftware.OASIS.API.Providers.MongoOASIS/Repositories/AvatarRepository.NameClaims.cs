using System;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core;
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

        private IMongoCollection<BsonDocument> NameConflicts => _dbContext.MongoDB.GetCollection<BsonDocument>(AvatarNameClaim.ConflictStore);

        // Case-insensitive, to find accounts made before the switch. OASIS never creates these indexes itself.
        private static readonly Collation NameCollation = new Collation("en", strength: CollationStrength.Secondary);
        private bool _claimStoreChecked;

        private static string FieldFor(string claim) => claim.StartsWith("u:") ? "Username" : "Email";

        private async Task<string> ClaimStoreProblemAsync()
        {
            if (_claimStoreChecked) return null;

            var hello = await _dbContext.MongoDB.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1));
            if (!hello.Contains("setName") && hello.GetValue("msg", "").ToString() != "isdbgrid")
                return "OASIS.Security.UniqueAvatarNames is on, but this MongoDB is not a replica set or sharded cluster, which claiming names needs.";

            var indexes = await (await _dbContext.Avatar.Indexes.ListAsync()).ToListAsync();
            foreach (var field in new[] { "Username", "Email" })
                if (!indexes.Any(index => index["key"].AsBsonDocument.GetElement(0).Name == field
                    && index.Contains("collation") && index["collation"]["locale"] == "en" && index["collation"]["strength"].ToInt32() == 2))
                    return $"OASIS.Security.UniqueAvatarNames is on, but Avatar has no case-insensitive index on {field} (key {{{field}: 1}}, collation {{locale: 'en', strength: 2}}).";

            _claimStoreChecked = true;
            return null;
        }

        public async Task LogClaimStoreProblemAsync()
        {
            if (!_uniqueAvatarNames()) return;

            var problem = await ClaimStoreProblemAsync();
            if (problem != null)
                LoggingManager.Log($"{problem} New accounts and username or email changes will be refused until this is fixed.", LogType.Error);
        }

        private static OASISResult<T> Misconfigured<T>(string message) => new OASISResult<T>
            { IsError = true, ErrorCode = OASISResultErrorCodes.AvatarNameStoreMisconfigured, Message = message, ErrorCount = 1 };

        public OASISResult<bool> IsAvatarNameTaken(string claim)
        {
            try
            {
                var problem = ClaimStoreProblemAsync().GetAwaiter().GetResult();
                if (problem != null) return Misconfigured<bool>(problem);
                return new OASISResult<bool>(NameClaims.Find(Builders<BsonDocument>.Filter.Eq("_id", claim)).Limit(1).Any()
                    || _dbContext.Avatar.Find(Builders<Avatar>.Filter.Eq(FieldFor(claim), claim.Substring(2)),
                        new FindOptions { Collation = NameCollation }).Limit(1).Any());
            }
            catch (Exception ex)
            {
                return new OASISResult<bool> { IsError = true, Exception = ex, Message = "The name check failed." };
            }
        }

        private static FilterDefinition<BsonDocument> ClaimsOwnedBy(Guid avatarId) =>
            Builders<BsonDocument>.Filter.Eq("AvatarId", avatarId.ToString("D"));

        // Claims the names this write introduces and releases the ones it replaces, in one transaction with the write.
        private async Task<OASISResult<Avatar>> SaveClaimingNamesAsync(Avatar avatar, bool updating)
        {
            if (avatar.HolonId == Guid.Empty) avatar.HolonId = Guid.NewGuid();
            var owner = avatar.HolonId.ToString("D");
            var deadline = DateTime.UtcNow + _accountReadTimeout();
            var replica = OASISRequestContext.IsReplicaWrite;

            try
            {
                var problem = await ClaimStoreProblemAsync();
                if (problem != null)
                {
                    // One wrong setting must not stop sign-in or karma: only a new or changed name needs the claim store.
                    var current = await _dbContext.Avatar.Find(x => x.HolonId == avatar.HolonId).FirstOrDefaultAsync();
                    var keepsNames = current != null && AvatarNameClaim.SameNames(avatar.Username, avatar.Email, current.Username, current.Email);

                    if (!keepsNames && !replica) return Misconfigured<Avatar>(problem);

                    if (!keepsNames)
                        LoggingManager.Log($"Replica write for avatar {avatar.HolonId} applied without a name claim. {problem}", LogType.Warning);

                    return await MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar, avatar, updating, false,
                        retainAccountHistory: _retainAccountHistory());
                }
            }
            catch (Exception ex)
            {
                return new OASISResult<Avatar> { IsError = true, Exception = ex, Message = "Mongo avatar save failed.", ErrorCount = 1 };
            }

            for (var attempt = 1; ; attempt++)
            {
                using var session = await _dbContext.MongoClient.StartSessionAsync();
                session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority.With(journal: true)));
                var committing = false;
                var claiming = "";
                try
                {
                    var stored = updating ? await _dbContext.Avatar.Find(session, x => x.HolonId == avatar.HolonId).FirstOrDefaultAsync() : null;
                    var wanted = AvatarNameClaim.For(avatar.Username, avatar.Email);
                    var previous = AvatarNameClaim.For(stored?.Username, stored?.Email);

                    foreach (var claim in wanted.Where(item => !previous.ContainsKey(item.Key)))
                    {
                        claiming = claim.Key;

                        if (replica)
                        {
                            // Already accepted elsewhere: apply it, and record a clash instead of refusing it.
                            var holder = await NameClaims.Find(session, Builders<BsonDocument>.Filter.Eq("_id", claim.Key)).FirstOrDefaultAsync();
                            if (holder != null && holder["AvatarId"] != owner)
                            {
                                await NameConflicts.InsertOneAsync(session, new BsonDocument { { "AvatarId", owner },
                                    { "Kind", AvatarNameClaim.Kind(claim.Key) }, { "HeldByAvatarId", holder["AvatarId"] }, { "DetectedUtc", DateTime.UtcNow } });
                                LoggingManager.Log($"Replica write for avatar {owner}: its {AvatarNameClaim.Kind(claim.Key)} is held by another avatar. Applied; see {AvatarNameClaim.ConflictStore}.", LogType.Warning);
                                continue;
                            }
                        }
                        else if (await _dbContext.Avatar.Find(session, Builders<Avatar>.Filter.Eq(FieldFor(claim.Key), claim.Value)
                            & Builders<Avatar>.Filter.Ne(x => x.HolonId, avatar.HolonId), new FindOptions { Collation = NameCollation }).Limit(1).AnyAsync())
                        {
                            await session.AbortTransactionAsync();
                            return AvatarNameClaim.Taken<Avatar>(AvatarNameClaim.TakenMessage(claim.Key));
                        }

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
                    return AvatarNameClaim.Taken<Avatar>(AvatarNameClaim.TakenMessage(claiming));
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
