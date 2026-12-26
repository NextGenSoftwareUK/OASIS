using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

[TestClass]
public class MongoDBOASISIntegrationTests
{
    private MongoDBOASIS _provider = null!;

    [TestInitialize]
    public void Setup()
    {
        _provider = new MongoDBOASIS(Require("MONGODBOASIS_CONNECTIONSTRING"), Require("MONGODBOASIS_DBNAME"));
        var activated = _provider.ActivateProvider();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(_provider.IsProviderActivated, "MongoDBOASIS did not remain activated.");
    }

    [TestMethod]
    public async Task SaveAndLoadAvatar_RoundTrips()
    {
        var avatar = NewAvatar();
        var saved = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        var loaded = await _provider.LoadAvatarAsync(avatar.Id);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.IsNotNull(loaded.Result);
        Assert.AreEqual(avatar.Username, loaded.Result.Username);
        Assert.AreEqual(avatar.Email, loaded.Result.Email);
    }

    /// <summary>Sign-in relies on this code to answer an unknown account like a wrong password.</summary>
    [TestMethod]
    public async Task UnknownAvatar_IsReportedAsRecordNotFound()
    {
        var provider = _provider;
        var unknown = "nobody-" + Guid.NewGuid().ToString("N");

        foreach (var result in new[]
        {
            await provider.LoadAvatarByUsernameAsync(unknown),
            provider.LoadAvatarByUsername(unknown),
            await provider.LoadAvatarByEmailAsync(unknown + "@example.invalid"),
            provider.LoadAvatarByEmail(unknown + "@example.invalid")
        })
        {
            Assert.IsNull(result.Result, result.Message);
            Assert.AreEqual(OASISResultErrorCodes.RecordNotFound, result.ErrorCode, result.Message);
        }
    }

    [TestMethod]
    public async Task LoadAvatarByUsername_FindsSavedAvatar()
    {
        var avatar = NewAvatar();
        var saved = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        var loaded = await _provider.LoadAvatarByUsernameAsync(avatar.Username);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.IsNotNull(loaded.Result);
        Assert.AreEqual(avatar.Id, loaded.Result.Id);
    }

    // The native writer replaces a record only if it is still the exact document it observed (the history,
    // seal and children it derives come from that observation). Two simultaneous saves of one holon can
    // therefore both observe the same document: one wins, the other gets the typed lifecycle conflict
    // and writes nothing. That is the contract: never two conflicts, never a torn record.
    [TestMethod]
    public async Task ConcurrentSavesOfOneHolon_AtMostOneTypedConflict_RecordStaysConsistent()
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = $"OASIS Mongo concurrent {Guid.NewGuid():N}", Description = "first" };
        var first = await _provider.SaveHolonAsync(holon);
        Assert.IsFalse(first.IsError, first.Message);
        for (var round = 0; round < 10; round++)
        {
            var one = new Holon { Id = holon.Id, Name = holon.Name, Description = $"a{round}" };
            var two = new Holon { Id = holon.Id, Name = holon.Name, Description = $"b{round}" };
            var results = await Task.WhenAll(_provider.SaveHolonAsync(one), _provider.SaveHolonAsync(two));
            var failed = results.Where(r => r.IsError).ToList();
            Assert.IsTrue(failed.Count <= 1, $"Round {round}: both saves failed.");
            foreach (var r in failed)
                Assert.AreEqual(NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException.ErrorCode, r.ErrorCode,
                    $"Round {round}: a lost race must return the typed conflict, got: {r.Message}");
            var loaded = await _provider.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            var winner = results[0].IsError ? $"b{round}" : results[1].IsError ? $"a{round}" : null;
            if (winner != null)
                Assert.AreEqual(winner, loaded.Result.Description, $"Round {round}: the stored record must be the save that succeeded.");
            else
                CollectionAssert.Contains(new[] { $"a{round}", $"b{round}" }, loaded.Result.Description);
        }
        await _provider.DeleteHolonAsync(holon.Id);
    }

    [TestMethod]
    public async Task SaveAndLoadHolon_RoundTrips()
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = $"OASIS Mongo IT {Guid.NewGuid():N}", Description = "Portable loopback MongoDB integration round trip" };
        var saved = await _provider.SaveHolonAsync(holon);
        Assert.IsFalse(saved.IsError, saved.Message);
        var loaded = await _provider.LoadHolonAsync(holon.Id);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.IsNotNull(loaded.Result);
        Assert.AreEqual(holon.Name, loaded.Result.Name);
        Assert.AreEqual(holon.Description, loaded.Result.Description);
        var deleted = await _provider.DeleteHolonAsync(holon.Id);
        Assert.IsFalse(deleted.IsError, deleted.Message);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (_provider?.IsProviderActivated == true)
            _provider.DeActivateProvider();
    }

    private static Avatar NewAvatar() => new()
    {
        Id = Guid.NewGuid(), Username = $"oasis-mongo-it-{Guid.NewGuid():N}",
        Email = $"oasis-mongo-it-{Guid.NewGuid():N}@test.local", FirstName = "Mongo", LastName = "Integration"
    };

    private static string Require(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"{name} must identify a disposable loopback MongoDB instance.");
        return value!;
    }
}
