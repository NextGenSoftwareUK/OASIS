using Aptos;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.UnitTests;

/// <summary>
/// A requested send is signed only by the key in the request. The configured (hot) account must never sign one,
/// whatever sender address the caller names. A local loopback fullnode stub records what the provider asks for.
/// </summary>
[TestClass]
public class AptosSendSignerTests
{
    private static string Hex(AccountAddress address) => address.ToString().ToLowerInvariant().Replace("0x", "").TrimStart('0');

    /// <summary>A throwaway key, never funded on any chain.</summary>
    private static Ed25519PrivateKey NewKey() =>
        new("0x" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), strict: false);

    private static async Task<(AptosOASIS Provider, Ed25519Account Hot, AptosFullnodeStub Node)> StartAsync()
    {
        var node = new AptosFullnodeStub();
        var hotKey = NewKey();
        var provider = new AptosOASIS(node.Url, "local", hotKey.ToString(), "0x1");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        node.Recording = true;
        return (provider, new Ed25519Account(hotKey), node);
    }

    [TestMethod]
    public async Task SendNamingTheConfiguredAccount_WithoutItsKey_ReachesNoNode()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = hot.Address.ToString(), ToWalletAddress = "0x2", Amount = 1, OwnerPrivateKey = ""
            });

            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, node.Requests.Count, "A send without the sender's key must not build a hot-account transaction.");
        }
    }

    [TestMethod]
    public async Task SendWithAnotherAccountsKey_ForTheConfiguredAddress_IsRefused()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = hot.Address.ToString(), ToWalletAddress = "0x2", Amount = 1,
                OwnerPrivateKey = NewKey().ToString()
            });

            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, node.Requests.Count);
        }
    }

    [TestMethod]
    public async Task SendIsBuiltForTheAccountOfTheSuppliedKey_NeverTheConfiguredOne()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var ownerKey = NewKey();
            var owner = new Ed25519Account(ownerKey);

            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = owner.Address.ToString(), ToWalletAddress = "0x2", Amount = 1,
                OwnerPrivateKey = ownerKey.ToString()
            });

            // The stub refuses to build, so the send fails, but only after asking about the owner's account.
            Assert.IsTrue(result.IsError);
            var requests = node.Requests.ToArray();
            Assert.IsTrue(requests.Any(path => path.Contains(Hex(owner.Address))),
                "Expected the transaction to be built for the key's own account. Requests: " + string.Join(", ", requests));
            Assert.IsFalse(requests.Any(path => path.Contains(Hex(hot.Address))));
        }
    }
}
