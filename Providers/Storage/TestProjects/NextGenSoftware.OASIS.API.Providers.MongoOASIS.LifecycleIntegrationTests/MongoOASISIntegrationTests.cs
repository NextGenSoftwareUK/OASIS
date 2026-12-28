using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.LifecycleIntegrationTests;

/// <summary>The provider's lifecycle against a real, disposable MongoDB named by MONGODBOASIS_CONNECTIONSTRING and
/// MONGODBOASIS_DBNAME.</summary>
[TestClass]
public class MongoDBOASISLifecycleTests
{
    private MongoDBOASIS _provider = null!;

    [TestInitialize]
    public void Setup() => _provider = new MongoDBOASIS(Require("MONGODBOASIS_CONNECTIONSTRING"), Require("MONGODBOASIS_DBNAME"));

    [TestCleanup]
    public void Cleanup()
    {
        if (_provider?.IsProviderActivated == true)
            _provider.DeActivateProvider();
    }

    [TestMethod]
    public void ProviderMetadata_IsSet()
    {
        Assert.AreEqual("MongoDBOASIS", _provider.ProviderName);
        Assert.AreEqual(ProviderType.MongoDBOASIS, _provider.ProviderType.Value);
        Assert.AreEqual(ProviderCategory.StorageAndNetwork, _provider.ProviderCategory.Value);
        Assert.IsFalse(string.IsNullOrEmpty(_provider.ProviderDescription));
    }

    [TestMethod]
    public async Task ActivationAndDeactivation_CanBeRepeated()
    {
        for (var i = 0; i < 2; i++)
        {
            var activated = await _provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            Assert.IsTrue(_provider.IsProviderActivated);
        }

        for (var i = 0; i < 2; i++)
        {
            var deactivated = await _provider.DeActivateProviderAsync();
            Assert.IsFalse(deactivated.IsError, deactivated.Message);
            Assert.IsFalse(_provider.IsProviderActivated);
        }

        var reactivated = await _provider.ActivateProviderAsync();
        Assert.IsFalse(reactivated.IsError, reactivated.Message);
        Assert.IsTrue(_provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task RecordsSavedBeforeDeactivation_LoadAfterReactivation()
    {
        var activated = await _provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var marker = Guid.NewGuid().ToString("N");
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "lifecycle-" + marker, Email = marker + "@example.test",
            FirstName = "Lifecycle", LastName = "Test"
        };
        var holon = new Holon { Id = Guid.NewGuid(), Name = "Lifecycle " + marker, Description = "Lifecycle holon" };

        try
        {
            var savedAvatar = await _provider.SaveAvatarAsync(avatar);
            Assert.IsFalse(savedAvatar.IsError, savedAvatar.Message);
            var savedHolon = await _provider.SaveHolonAsync(holon);
            Assert.IsFalse(savedHolon.IsError, savedHolon.Message);

            var deactivated = await _provider.DeActivateProviderAsync();
            Assert.IsFalse(deactivated.IsError, deactivated.Message);
            var reactivated = await _provider.ActivateProviderAsync();
            Assert.IsFalse(reactivated.IsError, reactivated.Message);

            var loadedAvatar = await _provider.LoadAvatarByEmailAsync(avatar.Email);
            Assert.IsFalse(loadedAvatar.IsError, loadedAvatar.Message);
            Assert.AreEqual(avatar.Id, loadedAvatar.Result.Id);
            var loadedHolon = await _provider.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loadedHolon.IsError, loadedHolon.Message);
            Assert.AreEqual(holon.Name, loadedHolon.Result.Name);
        }
        finally
        {
            if (!_provider.IsProviderActivated)
                await _provider.ActivateProviderAsync();
            await _provider.DeleteHolonAsync(holon.Id);
            await _provider.DeleteAvatarAsync(avatar.Id, softDelete: false);
        }
    }

    private static string Require(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"{name} must identify a disposable loopback MongoDB instance.");
        return value!;
    }
}
