using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using Provider = global::NextGenSoftware.OASIS.API.Providers.XataOASIS.XataOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS.UnitTests;

/// <summary>Offline contract of XataOASIS: nothing here needs a server.</summary>
[TestClass]
public class XataOASISProviderTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=synthetic;Username=synthetic;Timeout=2";

    [TestMethod]
    public void IdentifiesItselfAsAPostgreSqlFamilyProviderAndStartsInactive()
    {
        var provider = new Provider(Unreachable);
        Assert.IsInstanceOfType(provider, typeof(PostgreSqlFamilyProviderBase));
        Assert.AreEqual("XataOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.XataOASIS, provider.ProviderType.Value);
        Assert.AreEqual(ProviderType.XataOASIS, provider.QueryProviderType);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public void AdvertisesTheNativeSqlCqlBreadth()
        => Assert.AreSame(PostgreSqlCqlCompiler.CapabilitiesFor(ProviderType.PostgreSQLOASIS),
            new Provider(Unreachable).QueryCapabilities);

    [TestMethod]
    public void RejectsAMissingConnectionString()
        => Assert.ThrowsException<ArgumentException>(() => new Provider(" "));

    [TestMethod]
    public async Task ActivationAgainstAnUnreachableServerFails()
    {
        var provider = new Provider(Unreachable);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsTrue(activated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
