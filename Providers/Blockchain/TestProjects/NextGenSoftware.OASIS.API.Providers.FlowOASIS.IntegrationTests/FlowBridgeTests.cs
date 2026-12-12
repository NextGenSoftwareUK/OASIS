using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.IntegrationTests;

[TestClass]
public class FlowBridgeTests
{
    private sealed class Lock : ILockWeb3TokenRequest, IUnlockWeb3TokenRequest
    {
        public Guid LockedByAvatarId { get; set; }
        public Guid UnlockedByAvatarId { get; set; }
        public Guid Web3TokenId { get; set; }
        public Guid LockId { get; init; }
        public decimal Amount { get; init; }
        public string TokenAddress { get; set; } = "";
        public string FromWalletPrivateKey { get; set; } = "";
        public string FromWalletAddress { get; set; } = "";
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [TestMethod]
    public async Task LockUnlockWithdrawAndDepositSealThroughTheOasisPoolOnTheEmulator()
    {
        var node = Env("OASIS_FLOW_ACCESS_NODE");
        Assert.IsTrue(new Uri(node).IsLoopback);
        var account = Env("OASIS_FLOW_SERVICE_ADDRESS");
        var key = Env("OASIS_FLOW_SERVICE_KEY");
        Assert.IsTrue((await new FlowOASIS(node).DepositAsync(1m, account)).IsError);
        var provider = new FlowOASIS(node, account, account, key, RandomNumberGenerator.GetBytes(32));
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);

        var request = new Lock { LockId = Guid.NewGuid(), Amount = 1m, FromWalletAddress = account, FromWalletPrivateKey = key };
        var locked = await provider.LockTokenAsync(request);
        Assert.IsFalse(locked.IsError, locked.Message);
        Assert.IsTrue((await provider.LockTokenAsync(request)).IsError, "A LockId must not lock twice.");
        var unlocked = await provider.UnlockTokenAsync(request);
        Assert.IsFalse(unlocked.IsError, unlocked.Message);
        Assert.IsTrue((await provider.UnlockTokenAsync(request)).IsError, "A lock must not release twice.");

        var withdrawn = await provider.WithdrawAsync(1m, account, key);
        Assert.IsFalse(withdrawn.IsError, withdrawn.Message);
        var deposited = await provider.DepositAsync(1m, account);
        Assert.IsFalse(deposited.IsError, deposited.Message);
    }
}
