using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS.IntegrationTests;

/// <summary>Real zkPass verification logic (pure signature checks, no network). A proof for another recipient must be refused.</summary>
[TestClass]
public class zkPassOASISIntegrationTests
{
    private static ZkPassEvmProof ForeignProof() => new("0x00", "0x00", "0x00", "0x1111111111111111111111111111111111111111",
        "0x2222222222222222222222222222222222222222", "0x00", "0x3333333333333333333333333333333333333333", "0x00");

    [TestMethod]
    public void Verify_before_activation_is_refused()
    {
        var provider = new zkPassOASIS();
        var r = provider.Verify(ForeignProof(), "0x00", "0x1111111111111111111111111111111111111111");
        Assert.IsTrue(r.IsError);
    }

    [TestMethod]
    public async Task Verify_refuses_a_proof_from_an_untrusted_allocator()
    {
        var provider = new zkPassOASIS();
        Assert.IsTrue((await provider.ActivateProviderAsync()).Result);
        var r = provider.Verify(ForeignProof(), "0x00", "0x1111111111111111111111111111111111111111");
        Assert.IsTrue(r.IsError, "A proof signed by an unknown allocator must not verify.");
        Assert.IsFalse(r.Result);
    }
}
