using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EosSharp.Core.Helpers;
using EosSharp.Core.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.UnitTests;

/// <summary>
/// P2-02: EOSIO (and Telos, which runs on this implementation) sends and burns sign only with the caller's key,
/// with the caller's account as the actor. The server account and key from the EOSIO DNA block never sign a
/// transfer. The chain is a stub on 127.0.0.1 and every key is a throwaway generated for the test. These tests
/// fail against the pre-fix code, which signed every transfer with the server key as the server account.
/// </summary>
[TestClass]
public sealed class EosioCallerKeySigningTests
{
    private const string ServerAccount = "srvacct";

    private static async Task<string> PublicKeyOf(string privateKey)
        => (await new DefaultSignProvider(privateKey).GetAvailableKeys()).Single();

    [TestMethod]
    public async Task SendNamingTheServerAccountWithoutAKeyIsNeverSignedByTheServer()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
        {
            FromWalletAddress = ServerAccount, ToWalletAddress = "attacker1", Amount = 1,
            OwnerPrivateKey = null!, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(0, chain.Pushes, "no transaction may be pushed without the sender's own key");
        CollectionAssert.DoesNotContain(chain.OfferedKeys.ToList(), await PublicKeyOf(server.PrivateKey));
    }

    [TestMethod]
    public async Task SendIsSignedOnlyByTheCallersKeyWithTheCallerAsActor()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var caller = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
        {
            FromWalletAddress = "aliceaccount", ToWalletAddress = "bobaccount11", Amount = 1.5m,
            OwnerPrivateKey = caller.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(LocalEosioStub.TransactionId, result.Result.TransactionResult);
        Assert.AreEqual(1, chain.Pushes);
        CollectionAssert.AreEqual(new[] { await PublicKeyOf(caller.PrivateKey) }, chain.OfferedKeys.ToList());
        CollectionAssert.AreEqual(new[] { "aliceaccount" }, chain.Actors.ToList());
    }

    [TestMethod]
    public async Task BurnIsSignedByTheBurnersOwnKeyAndNeverByTheServer()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var burner = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        // Without the burner's account and key (which WalletManager takes from the proven wallet) nothing is signed.
        var unsigned = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
        {
            BurntByAvatarId = Guid.NewGuid(), Amount = 1, TokenAddress = "eosio.token",
            OwnerPrivateKey = null!, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });
        Assert.IsTrue(unsigned.IsError);
        Assert.AreEqual(0, chain.Pushes);

        var burnt = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
        {
            BurntByAvatarId = Guid.NewGuid(), Amount = 2, TokenAddress = "eosio.token", FromWalletAddress = "aliceaccount",
            OwnerPrivateKey = burner.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsFalse(burnt.IsError, burnt.Message);
        Assert.AreEqual(1, chain.Pushes);
        CollectionAssert.AreEqual(new[] { await PublicKeyOf(burner.PrivateKey) }, chain.OfferedKeys.ToList());
        CollectionAssert.AreEqual(new[] { "aliceaccount" }, chain.Actors.ToList());
        CollectionAssert.AreEqual(new[] { LocalEosioStub.EosName("eosio.null") }, chain.Recipients.ToList());
    }
}
