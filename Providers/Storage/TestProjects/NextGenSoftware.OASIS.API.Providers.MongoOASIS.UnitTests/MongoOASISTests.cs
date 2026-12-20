using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.UnitTests;

/// <summary>Offline contract of MongoDBOASIS: nothing here connects to a server.</summary>
[TestClass]
public class MongoDBOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("mongodb://127.0.0.1:1", "oasis-unit-test");
        Assert.AreEqual("MongoDBOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.MongoDBOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task RejectedConditionalWriteNamesThePhaseAndTheValidationCause()
    {
        var provider = new Provider("mongodb://127.0.0.1:1", "oasis-unit-test");
        var result = await provider.ExecuteConditionalHolonWriteAsync(null!);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("COSMIC_CONDITIONAL_WRITE_INVALID", result.ErrorCode);
        StringAssert.Contains(result.Message, "failed at validate-write: ArgumentNullException");
        StringAssert.Contains(result.Message, "request");
        Assert.IsInstanceOfType(result.Exception, typeof(ArgumentNullException));
    }
}
