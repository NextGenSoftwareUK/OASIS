using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>Account queue rows. A saved account carries its own rows in a field of its document, so the write and its
/// rows are one atomic replacement. A removal, which leaves no document, queues in its own collection inside the removal
/// transaction. A row names a record and holds none of its values.</summary>
internal static class MongoAccountQueue
{
    internal const string Field = "AccountReplicationPending";
    internal const string RemovalCollection = "CosmicAccountOutbox";
    private const string RevocationCutoffKey = "oasis_session_revoked_before_utc";

    // Fields whose change is more than a change of sessions.
    private static readonly string[] AccountFields =
    {
        "Password", "Email", "Username", "AvatarType", "IsActive", "DeletedDate", "VerificationToken", "ResetToken",
        "Title", "FirstName", "LastName", "ProviderWallets"
    };

    internal static void Stage(BsonDocument replacement, BsonDocument observed, bool isAvatar,
        IReadOnlyList<ProviderType> targets)
    {
        var pending = replacement.TryGetValue(Field, out var held) && held.IsBsonArray
            ? (BsonArray)held.DeepClone() : new BsonArray();
        var sessionsOnly = isAvatar && observed != null
            && AccountFields.All(name => observed.GetValue(name, BsonNull.Value).Equals(replacement.GetValue(name, BsonNull.Value)))
            && WithoutCutoff(observed.GetValue("MetaData", BsonNull.Value))
                .Equals(WithoutCutoff(replacement.GetValue("MetaData", BsonNull.Value)));
        foreach (var target in targets)
            pending.Add(new BsonDocument
            {
                { "Token", Guid.NewGuid().ToString("N") }, { "Target", target.ToString() },
                { "SessionsOnly", sessionsOnly }, { "Held", false }
            });
        replacement[Field] = pending;
    }

    internal static BsonDocument Removal(AccountRecordKind kind, Guid recordId, ProviderType target) => new BsonDocument
    {
        { "_id", Guid.NewGuid().ToString("N") }, { "Target", target.ToString() }, { "Kind", (int)kind },
        { "RecordId", recordId.ToString("D") }, { "SessionsOnly", false }, { "Held", false }
    };

    private static BsonValue WithoutCutoff(BsonValue metaData)
    {
        if (metaData is BsonDocument document)
        {
            var copy = (BsonDocument)document.DeepClone();
            copy.Remove(RevocationCutoffKey);
            return copy;
        }
        if (metaData is BsonArray array)
            return new BsonArray(array.Where(entry => !(entry is BsonArray pair && pair.Count > 0 && pair[0] == RevocationCutoffKey
                || entry is BsonDocument item && item.GetValue("k", BsonNull.Value) == RevocationCutoffKey)));
        return metaData;
    }
}
