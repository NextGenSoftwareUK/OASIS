using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>Forces a competing write between the writer's observation and its replacement, on every run.</summary>
[TestClass]
public class MongoConcurrentSaveOverlapTests
{
    private MongoDBOASIS _provider = null!;

    [TestInitialize]
    public void Setup()
    {
        _provider = new MongoDBOASIS(Require("MONGODBOASIS_CONNECTIONSTRING"), Require("MONGODBOASIS_DBNAME"));
        var activated = _provider.ActivateProvider();
        Assert.IsFalse(activated.IsError, activated.Message);
    }

    [TestCleanup]
    public void Cleanup()
    {
        MongoNativeRecordWriter.BeforeReplace.Value = null;
        if (_provider?.IsProviderActivated == true) _provider.DeActivateProvider();
    }

    [TestMethod]
    public async Task PlainHolonSaveThatLosesOnce_IsRedoneAgainstTheWinner()
    {
        var holon = await NewHolon();
        var attempts = 0;
        MongoNativeRecordWriter.BeforeReplace.Value = async () =>
        {
            if (++attempts == 1) await CompetingSave(holon, "competitor");
        };

        var saved = await _provider.SaveHolonAsync(new Holon { Id = holon.Id, Name = holon.Name, Description = "mine" });
        MongoNativeRecordWriter.BeforeReplace.Value = null;

        Assert.IsFalse(saved.IsError, saved.Message);
        Assert.AreEqual(2, attempts, "The lost compare-and-set must be re-observed and tried once more.");
        Assert.AreEqual("mine", (await _provider.LoadHolonAsync(holon.Id)).Result.Description);
        await _provider.DeleteHolonAsync(holon.Id);
    }

    [TestMethod]
    public async Task PlainHolonSaveThatAlwaysLoses_StopsAtTheBoundAndKeepsTheWinner()
    {
        var holon = await NewHolon();
        var attempts = 0;
        MongoNativeRecordWriter.BeforeReplace.Value = () => CompetingSave(holon, $"competitor{++attempts}");

        var saved = await _provider.SaveHolonAsync(new Holon { Id = holon.Id, Name = holon.Name, Description = "mine" });
        MongoNativeRecordWriter.BeforeReplace.Value = null;

        Assert.IsTrue(saved.IsError);
        Assert.AreEqual(StorageLifecycleConflictException.ErrorCode, saved.ErrorCode, saved.Message);
        Assert.AreEqual(MongoTransactionRetry.MaxAttempts, attempts);
        Assert.AreEqual($"competitor{attempts}", (await _provider.LoadHolonAsync(holon.Id)).Result.Description);
        await _provider.DeleteHolonAsync(holon.Id);
    }

    [TestMethod]
    public async Task AccountSaveThatLoses_IsRefusedAndNeverRetried()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = $"oasis-mongo-it-{Guid.NewGuid():N}",
            Email = $"oasis-mongo-it-{Guid.NewGuid():N}@test.local", FirstName = "Mongo", LastName = "Overlap"
        };
        var created = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(created.IsError, created.Message);
        var loaded = await _provider.LoadAvatarAsync(avatar.Id);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        var records = new MongoClient(Require("MONGODBOASIS_CONNECTIONSTRING"))
            .GetDatabase(Require("MONGODBOASIS_DBNAME")).GetCollection<BsonDocument>("Avatar");
        var attempts = 0;
        MongoNativeRecordWriter.BeforeReplace.Value = async () =>
        {
            attempts++;
            await records.UpdateOneAsync(new BsonDocument("Username", avatar.Username),
                new BsonDocument("$set", new BsonDocument("OasisOverlapProbe", attempts)));
        };

        loaded.Result.LastName = "mine";
        var saved = await _provider.SaveAvatarAsync(loaded.Result);
        MongoNativeRecordWriter.BeforeReplace.Value = null;

        Assert.IsTrue(saved.IsError, "An account save that lost the compare-and-set must be refused.");
        StringAssert.Contains(saved.Message, "changed after observation");
        Assert.AreEqual(1, attempts);
        var stored = await records.Find(new BsonDocument("Username", avatar.Username)).SingleAsync();
        Assert.AreEqual("Overlap", stored["LastName"].AsString);
        await records.DeleteOneAsync(new BsonDocument("Username", avatar.Username));
    }

    private async Task<Holon> NewHolon()
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = $"OASIS Mongo overlap {Guid.NewGuid():N}", Description = "first" };
        var saved = await _provider.SaveHolonAsync(holon);
        Assert.IsFalse(saved.IsError, saved.Message);
        return holon;
    }

    // Runs inside the seam: the override made here does not flow back to the save being overlapped.
    private async Task CompetingSave(Holon target, string description)
    {
        MongoNativeRecordWriter.BeforeReplace.Value = null;
        var saved = await _provider.SaveHolonAsync(new Holon { Id = target.Id, Name = target.Name, Description = description });
        Assert.IsFalse(saved.IsError, saved.Message);
    }

    private static string Require(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"{name} must be set to an isolated MongoDB.");
        return value!;
    }
}
