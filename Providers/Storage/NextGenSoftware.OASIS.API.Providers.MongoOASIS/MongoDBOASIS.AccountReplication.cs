using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;
using DataHelper = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers.DataHelper;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IAccountReplicationStore
{
    private volatile IReadOnlyList<ProviderType> _accountTargets = Array.Empty<ProviderType>();

    public bool QueuesAccountWrites => _accountTargets.Count > 0;

    public Task<OASISResult<bool>> SetAccountReplicationTargetsAsync(IReadOnlyCollection<ProviderType> targets)
    {
        _accountTargets = targets.ToArray();
        return Task.FromResult(new OASISResult<bool>(true));
    }

    public Task<OASISResult<IReadOnlyList<AccountChange>>> ReadAccountChangesAsync(ProviderType target)
        => AccountAsync<IReadOnlyList<AccountChange>>(async () =>
        {
            var changes = new List<AccountChange>();
            var name = target.ToString();
            var filter = new BsonDocument(MongoAccountQueue.Field + ".Target", name);
            foreach (var document in await AccountDocuments(Database.Avatar).Find(filter).ToListAsync().ConfigureAwait(false))
                Add(changes, document, name, AccountRecordKind.Avatar, BsonSerializer.Deserialize<Avatar>(document).HolonId);
            foreach (var document in await AccountDocuments(Database.AvatarDetail).Find(filter).ToListAsync().ConfigureAwait(false))
                Add(changes, document, name, AccountRecordKind.AvatarDetail, BsonSerializer.Deserialize<AvatarDetail>(document).HolonId);
            foreach (var row in await Removals.Find(new BsonDocument("Target", name)).ToListAsync().ConfigureAwait(false))
                changes.Add(new AccountChange
                {
                    Token = row["_id"].AsString, Kind = (AccountRecordKind)row["Kind"].AsInt32,
                    RecordId = Guid.Parse(row["RecordId"].AsString), Held = row["Held"].AsBoolean
                });
            return changes;
        });

    private static void Add(List<AccountChange> changes, BsonDocument document, string target, AccountRecordKind kind, Guid id)
    {
        foreach (var row in document[MongoAccountQueue.Field].AsBsonArray.Select(value => value.AsBsonDocument))
            if (row["Target"].AsString == target)
                changes.Add(new AccountChange
                {
                    Token = row["Token"].AsString, Kind = kind, RecordId = id,
                    SessionsOnly = row["SessionsOnly"].AsBoolean, Held = row["Held"].AsBoolean
                });
    }

    public Task<OASISResult<bool>> CompleteAccountChangesAsync(IReadOnlyCollection<string> tokens)
        => AccountAsync(async () =>
        {
            var named = new BsonDocument("$in", new BsonArray(tokens));
            var filter = new BsonDocument(MongoAccountQueue.Field + ".Token", named);
            var pull = new BsonDocument("$pull", new BsonDocument(MongoAccountQueue.Field, new BsonDocument("Token", named)));
            await AccountDocuments(Database.Avatar).UpdateManyAsync(filter, pull).ConfigureAwait(false);
            await AccountDocuments(Database.AvatarDetail).UpdateManyAsync(filter, pull).ConfigureAwait(false);
            await Removals.DeleteManyAsync(new BsonDocument("_id", named)).ConfigureAwait(false);
            return true;
        });

    public Task<OASISResult<bool>> HoldAccountChangesAsync(IReadOnlyCollection<string> tokens)
        => AccountAsync(async () =>
        {
            foreach (var token in tokens)
            {
                var filter = new BsonDocument(MongoAccountQueue.Field + ".Token", token);
                var hold = new BsonDocument("$set", new BsonDocument(MongoAccountQueue.Field + ".$.Held", true));
                await AccountDocuments(Database.Avatar).UpdateOneAsync(filter, hold).ConfigureAwait(false);
                await AccountDocuments(Database.AvatarDetail).UpdateOneAsync(filter, hold).ConfigureAwait(false);
                await Removals.UpdateOneAsync(new BsonDocument("_id", token),
                    new BsonDocument("$set", new BsonDocument("Held", true))).ConfigureAwait(false);
            }
            return true;
        });

    public async Task<OASISResult<IAvatar>> ReadAccountAsync(Guid id)
    {
        var loaded = await _avatarRepository.GetAvatarAsync(id).ConfigureAwait(false);
        return !loaded.IsError && loaded.Result == null
            ? new OASISResult<IAvatar>() : DataHelper.ConvertMongoEntityToOASISAvatar(loaded);
    }

    public async Task<OASISResult<IAvatarDetail>> ReadAccountDetailAsync(Guid id)
    {
        var loaded = await _avatarRepository.GetAvatarDetailAsync(id).ConfigureAwait(false);
        return !loaded.IsError && loaded.Result == null
            ? new OASISResult<IAvatarDetail>() : DataHelper.ConvertMongoEntityToOASISAvatarDetail(loaded);
    }

    public Task<OASISResult<bool>> ApplyAccountReplicaAsync(IAvatar avatar)
        => AccountAsync(() => ReplaceReplicaAsync(Database.Avatar, DataHelper.ConvertOASISAvatarToMongoEntity(avatar)));

    public Task<OASISResult<bool>> ApplyAccountDetailReplicaAsync(IAvatarDetail detail)
        => AccountAsync(() => ReplaceReplicaAsync(Database.AvatarDetail, DataHelper.ConvertOASISAvatarDetailToMongoEntity(detail)));

    public Task<OASISResult<bool>> ApplyAccountRemovalAsync(AccountRecordKind kind, Guid id)
        => AccountAsync(async () =>
        {
            if (kind == AccountRecordKind.Avatar)
                await Database.Avatar.DeleteOneAsync(row => row.HolonId == id).ConfigureAwait(false);
            else await Database.AvatarDetail.DeleteOneAsync(row => row.HolonId == id).ConfigureAwait(false);
            return true;
        });

    // Keeps this store's own waiting rows, which are not part of the replicated record.
    private static async Task<bool> ReplaceReplicaAsync<T>(IMongoCollection<T> records, T entity)
        where T : NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.HolonBase
    {
        var raw = AccountDocuments(records);
        var lookup = Builders<T>.Filter.Where(row => row.HolonId == entity.HolonId)
            .Render(new RenderArgs<T>(records.DocumentSerializer, records.Settings.SerializerRegistry));
        var observed = await raw.Find(lookup).FirstOrDefaultAsync().ConfigureAwait(false);
        entity.Id = observed == null ? null : observed["_id"].AsObjectId.ToString();
        MongoNativeRecordWriter.PrepareIdentity(entity);
        var body = MongoNativeRecordWriter.SerializePayload(records, entity);
        if (observed == null) await raw.InsertOneAsync(body).ConfigureAwait(false);
        else
        {
            MongoNativeRecordWriter.RetainUnknownFields<T>(body, observed);
            var written = await raw.ReplaceOneAsync(new BsonDocument("$expr", new BsonDocument("$eq",
                    new BsonArray { "$$ROOT", new BsonDocument("$literal", observed) }))
                .Add("_id", observed["_id"]), body).ConfigureAwait(false);
            if (written.MatchedCount != 1) throw new InvalidOperationException("The record changed while being replicated.");
        }
        return true;
    }

    private static IMongoCollection<BsonDocument> AccountDocuments<T>(IMongoCollection<T> records)
        => records.Database.GetCollection<BsonDocument>(records.CollectionNamespace.CollectionName)
            .WithWriteConcern(WriteConcern.WMajority.With(journal: true));

    private IMongoCollection<BsonDocument> Removals => Database.MongoDB
        .GetCollection<BsonDocument>(MongoAccountQueue.RemovalCollection)
        .WithWriteConcern(WriteConcern.WMajority.With(journal: true));

    private static async Task<OASISResult<T>> AccountAsync<T>(Func<Task<T>> work)
    {
        try { return new OASISResult<T> { Result = await work().ConfigureAwait(false) }; }
        catch (Exception cause) { return new() { IsError = true, Message = "The account queue could not be used.", Exception = cause }; }
    }
}
