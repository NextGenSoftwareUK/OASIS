using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

// OASIS.Security.UniqueAvatarNames against a real, throwaway MongoDB replica set. Never the shared Atlas cluster.
[TestClass]
public class MongoAvatarNameClaimTests
{
    private static async Task<MongoDBOASIS> Provider(string connection, string database, bool unique)
    {
        var provider = new MongoDBOASIS(connection, database)
        {
            OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings { UniqueAvatarNames = unique } } }
        };
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return provider;
    }

    private static Avatar Named(string username, string email) => new()
    {
        Id = Guid.NewGuid(), Username = username, Email = email, FirstName = "Name", LastName = "Claim", Password = "hashed"
    };

    private static async Task<OASISResult<IAvatar>> SaveAgain(MongoDBOASIS provider, Guid id, string? username = null)
    {
        var avatar = (await provider.LoadAvatarAsync(id)).Result;
        avatar.PreviousVersionId = avatar.VersionId;
        avatar.VersionId = Guid.NewGuid();
        avatar.Version++;
        avatar.FirstName = "Changed";
        if (username != null) avatar.Username = username;
        return await provider.SaveAvatarAsync(avatar);
    }

    [TestMethod]
    public async Task MissingIndexesRefuseOnlyNewNamesAndClaimsHoldOnceTheyExist()
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI")
            ?? throw new InvalidOperationException("OASIS_MONGO_CONFORMANCE_URI must point at a throwaway replica set.");
        var database = "oasis_names_" + Guid.NewGuid().ToString("N")[..12];
        var client = new MongoClient(connection);

        try
        {
            var older = Named("older", "older@example.invalid");
            var before = await Provider(connection, database, false);
            var seeded = await before.SaveAvatarAsync(older);
            Assert.IsFalse(seeded.IsError, seeded.Message);

            var misconfigured = await Provider(connection, database, true);
            var ordinary = await SaveAgain(misconfigured, older.Id);
            Assert.IsFalse(ordinary.IsError, ordinary.Message);
            Assert.AreEqual(OASISResultErrorCodes.AvatarNameStoreMisconfigured, (await SaveAgain(misconfigured, older.Id, "renamed")).ErrorCode);
            Assert.AreEqual(OASISResultErrorCodes.AvatarNameStoreMisconfigured,
                (await misconfigured.SaveAvatarAsync(Named("fresh", "fresh@example.invalid"))).ErrorCode);

            var avatars = client.GetDatabase(database).GetCollection<BsonDocument>("Avatar");
            foreach (var field in new[] { "Username", "Email" })
                await avatars.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(new BsonDocument(field, 1),
                    new CreateIndexOptions { Collation = new Collation("en", strength: CollationStrength.Secondary) }));

            var provider = await Provider(connection, database, true);
            Assert.AreEqual(OASISResultErrorCodes.AvatarNameTaken,
                (await provider.SaveAvatarAsync(Named("OLDER", "another@example.invalid"))).ErrorCode);
            var holder = await provider.SaveAvatarAsync(Named("holder", "holder@example.invalid"));
            Assert.IsFalse(holder.IsError, holder.Message);

            using (OASISRequestContext.ReplicaWrite())
            {
                var copy = await provider.SaveAvatarAsync(Named("Holder", "copy@example.invalid"));
                Assert.IsFalse(copy.IsError, copy.Message);
            }

            var conflict = await client.GetDatabase(database).GetCollection<BsonDocument>("AvatarNameConflict")
                .Find(new BsonDocument()).SingleAsync();
            CollectionAssert.AreEquivalent(new[] { "_id", "AvatarId", "Kind", "HeldByAvatarId", "DetectedUtc" }, conflict.Names.ToArray());
        }
        finally
        {
            await client.DropDatabaseAsync(database);
        }
    }
}
