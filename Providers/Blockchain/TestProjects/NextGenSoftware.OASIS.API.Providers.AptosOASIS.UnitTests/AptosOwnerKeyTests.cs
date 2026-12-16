using System.Reflection;
using System.Text;
using Aptos;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Serialization;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.UnitTests;

/// <summary>
/// Token and NFT changes are signed only with the key of the wallet that holds the asset. Aptos has no id-bound
/// escrow, so locks are refused, and caller input never reaches a node URL unvalidated. A loopback fullnode stub
/// records every request; keys are throwaway and never funded.
/// </summary>
[TestClass]
public class AptosOwnerKeyTests
{
    private const string EscrowCapabilityRequired = "OASIS_ESCROW_CAPABILITY_REQUIRED";
    private const string OwnershipNotProven = "WALLET_OWNERSHIP_NOT_PROVEN";
    private const string AddressInvalid = "APTOS_ADDRESS_INVALID";

    private static Ed25519PrivateKey NewKey() =>
        new("0x" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), strict: false);

    private static string Canonical(AccountAddress address) =>
        "0x" + address.ToString().ToLowerInvariant()[2..].PadLeft(64, '0');

    private static string Normalized(AccountAddress address) =>
        "0x" + address.ToString().ToLowerInvariant()[2..].TrimStart('0');

    private static async Task<(AptosOASIS Provider, Ed25519Account Hot, AptosFullnodeStub Node)> StartAsync()
    {
        var node = new AptosFullnodeStub(serveTransactions: true);
        var hotKey = NewKey();
        var hot = new Ed25519Account(hotKey);
        var provider = new AptosOASIS(node.Url, "local", hotKey.ToString(), hot.Address.ToString());
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        node.Recording = true;
        return (provider, hot, node);
    }

    private static string NftRecord(string key, Ed25519Account mintedBy, string? holder) =>
        StoredRecordJson.Serialize(new Web3NFT
        {
            Id = Guid.NewGuid(), NFTTokenAddress = key, Title = "throwaway",
            NFTMintedUsingWalletAddress = mintedBy.Address.ToString(), OASISMintWalletAddress = mintedBy.Address.ToString(),
            SendToAddressAfterMinting = holder
        });

    private static string TokenRecord(string symbol, IDictionary<string, decimal> balances)
    {
        var stateType = typeof(AptosOASIS).GetNestedType("AptosTokenState", BindingFlags.NonPublic)!;
        var state = Activator.CreateInstance(stateType)!;
        stateType.GetProperty("Symbol")!.SetValue(state, symbol);
        stateType.GetProperty("Supply")!.SetValue(state, balances.Values.Sum());
        var stored = (IDictionary<string, decimal>)stateType.GetProperty("Balances")!.GetValue(state)!;
        foreach (var balance in balances) stored[balance.Key] = balance.Value;
        return (string)typeof(StoredRecordJson).GetMethod(nameof(StoredRecordJson.Serialize))!
            .MakeGenericMethod(stateType).Invoke(null, new[] { state })!;
    }

    /// <summary>The OASIS record JSON carried by the last submitted upsert_record transaction.</summary>
    private static JObject SubmittedRecord(AptosFullnodeStub node)
    {
        var text = Encoding.UTF8.GetString(node.LastSubmission!);
        using var reader = new JsonTextReader(new StringReader(text[text.IndexOf("{\"", StringComparison.Ordinal)..]));
        return JObject.Load(reader);
    }

    [TestMethod]
    public async Task TokenLockAndUnlock_AreRefusedAsNotEscrowCapable_WithoutContactingTheNode()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            var results = new[]
            {
                await provider.LockTokenAsync(new LockWeb3TokenRequest { TokenAddress = "OASIS" }),
                await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { TokenAddress = "OASIS" }),
                provider.LockToken(new LockWeb3TokenRequest { TokenAddress = "OASIS" }),
                provider.UnlockToken(new UnlockWeb3TokenRequest { TokenAddress = "OASIS" })
            };

            foreach (var result in results)
            {
                Assert.IsTrue(result.IsError);
                Assert.AreEqual(EscrowCapabilityRequired, result.ErrorCode);
                Assert.IsNull(result.Result);
            }
            Assert.AreEqual(0, node.Requests.Count, "A refused lock must not read or write anything: " + string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task NftLockUnlockAndDeposit_AreRefusedAsNotEscrowCapable_WithoutContactingTheNode()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            node.Record = NftRecord("nft1", hot, null);
            var locked = await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = "nft1", LockedByAvatarId = Guid.NewGuid() });
            var unlocked = await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = "nft1", UnlockedByAvatarId = Guid.NewGuid() });
            var deposited = await provider.DepositNFTAsync("nft1", "nft1", "0x2", "0x" + new string('a', 64));

            foreach (var code in new[] { locked.ErrorCode, unlocked.ErrorCode, deposited.ErrorCode })
                Assert.AreEqual(EscrowCapabilityRequired, code);
            Assert.IsTrue(locked.IsError && unlocked.IsError && deposited.IsError);
            Assert.IsFalse(deposited.Result?.IsSuccessful ?? false);
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task NftSend_WithoutTheHoldersKey_IsRefusedBeforeAnySubmission()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holder = new Ed25519Account(NewKey());
            node.Record = NftRecord("nft1", hot, holder.Address.ToString());

            foreach (var key in new[] { "", NewKey().ToString(), hot.PrivateKey.ToString() })
            {
                var result = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = "0x2", OwnerPrivateKey = key });
                Assert.IsTrue(result.IsError, "A send must be signed for the NFT's holder.");
                Assert.AreEqual(OwnershipNotProven, result.ErrorCode);
            }
            Assert.AreEqual(0, node.Submissions, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task NftSend_WithTheHoldersKey_SubmitsTheTransfer()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holderKey = NewKey();
            var holder = new Ed25519Account(holderKey);
            node.Record = NftRecord("nft1", hot, holder.Address.ToString());

            var result = await provider.SendNFTAsync(new SendWeb3NFTRequest
            {
                TokenId = "nft1", FromWalletAddress = holder.Address.ToString(), ToWalletAddress = "0x2", OwnerPrivateKey = holderKey.ToString()
            });

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(1, node.Submissions);
            Assert.AreEqual("0x2", (string?)SubmittedRecord(node)["SendToAddressAfterMinting"]);
        }
    }

    [TestMethod]
    public async Task NftSend_AcceptsTheKeyFormatOfWalletsTheProviderGenerates()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var wallet = (await provider.GenerateKeyPairAsync()).Result;
            node.Record = NftRecord("nft1", hot, wallet.WalletAddressLegacy);

            var result = await provider.SendNFTAsync(new SendWeb3NFTRequest
            {
                TokenId = "nft1", FromWalletAddress = wallet.WalletAddressLegacy, ToWalletAddress = "0x2", OwnerPrivateKey = wallet.PrivateKey
            });

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(1, node.Submissions);
        }
    }

    [TestMethod]
    public async Task NftSend_OfAnNftNeverDelivered_NeedsTheMintAccountsKey()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            // Minted with no recipient: OASIS's own mint account holds it, so no caller's key moves it.
            node.Record = NftRecord("nft1", hot, null);
            var callerKey = NewKey();

            var result = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = "0x2", OwnerPrivateKey = callerKey.ToString() });

            Assert.AreEqual(OwnershipNotProven, result.ErrorCode);
            Assert.AreEqual(0, node.Submissions);
        }
    }

    [TestMethod]
    public async Task NftSend_MakesTheRecipientTheHolder_SoTheFormerHoldersKeyNoLongerMovesIt()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var firstKey = NewKey();
            var secondKey = NewKey();
            var second = new Ed25519Account(secondKey);
            node.Record = NftRecord("nft1", hot, new Ed25519Account(firstKey).Address.ToString());

            var sent = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = second.Address.ToString(), OwnerPrivateKey = firstKey.ToString() });
            Assert.IsFalse(sent.IsError, sent.Message);
            Assert.AreEqual(1, node.Submissions);

            // The node now holds the record the send wrote: the former holder can neither send nor burn it.
            var resent = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = "0x2", OwnerPrivateKey = firstKey.ToString() });
            Assert.AreEqual(OwnershipNotProven, resent.ErrorCode, resent.Message);
            var burned = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = "nft1", OwnerPublicKey = "", OwnerPrivateKey = firstKey.ToString(), OwnerSeedPhrase = "" });
            Assert.AreEqual(OwnershipNotProven, burned.ErrorCode, burned.Message);
            Assert.AreEqual(1, node.Submissions, string.Join(", ", node.Requests));

            var onward = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = "0x2", OwnerPrivateKey = secondKey.ToString() });
            Assert.IsFalse(onward.IsError, onward.Message);
            Assert.AreEqual(2, node.Submissions);
        }
    }

    [TestMethod]
    public async Task NftSend_OfARecordThatNamesAnotherKey_WritesNothing()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            // The configured account writes the record to the key the record names. A record found under one key that
            // names another must not let the holder it lists rewrite that other NFT.
            var callerKey = NewKey();
            node.Record = NftRecord("someone-elses-nft", hot, new Ed25519Account(callerKey).Address.ToString());

            var sent = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = "0x2", OwnerPrivateKey = callerKey.ToString() });
            var burned = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = "nft1", OwnerPublicKey = "", OwnerPrivateKey = callerKey.ToString(), OwnerSeedPhrase = "" });

            Assert.IsTrue(sent.IsError, "A send must write only the record it proved ownership of.");
            Assert.IsTrue(burned.IsError);
            Assert.AreEqual(0, node.Submissions, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task NftSend_MatchesTheHolderWhateverTheAddressCaseOrLeadingZeros()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            // An address with a leading zero nibble, so it also has a shorter written form.
            Ed25519PrivateKey key;
            do key = NewKey(); while (!Canonical(new Ed25519Account(key).Address).StartsWith("0x0", StringComparison.Ordinal));
            var holder = new Ed25519Account(key).Address;
            var forms = new[] { "0x" + Canonical(holder)[2..].ToUpperInvariant(), Normalized(holder) };

            foreach (var form in forms)
            {
                node.Record = NftRecord("nft1", hot, form);
                var sent = await provider.SendNFTAsync(new SendWeb3NFTRequest
                {
                    TokenId = "nft1", FromWalletAddress = form, ToWalletAddress = "0x2", OwnerPrivateKey = key.ToString()
                });
                Assert.IsFalse(sent.IsError, $"Holder written as {form}: {sent.Message}");
            }
            Assert.AreEqual(forms.Length, node.Submissions);
        }
    }

    [TestMethod]
    public async Task NftBurn_IsSignedOnlyForTheHolder()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holderKey = NewKey();
            node.Record = NftRecord("nft1", hot, new Ed25519Account(holderKey).Address.ToString());

            foreach (var key in new[] { "", NewKey().ToString() })
            {
                var refused = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = "nft1", OwnerPublicKey = "", OwnerPrivateKey = key, OwnerSeedPhrase = "" });
                Assert.AreEqual(OwnershipNotProven, refused.ErrorCode);
            }
            Assert.AreEqual(0, node.Submissions, string.Join(", ", node.Requests));

            var burned = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = "nft1", OwnerPublicKey = "", OwnerPrivateKey = holderKey.ToString(), OwnerSeedPhrase = "" });
            Assert.IsFalse(burned.IsError, burned.Message);
            Assert.AreEqual(1, node.Submissions);
        }
    }

    [TestMethod]
    public async Task NftWithdraw_EvenByTheHolder_IsRefusedAsNotEscrowCapable_WithoutContactingTheNode()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holderKey = NewKey();
            var holder = new Ed25519Account(holderKey);
            var record = NftRecord("nft1", hot, holder.Address.ToString());
            node.Record = record;

            // A bridge withdrawal must hold the NFT until it is released or returned. Aptos has no id-bound escrow to
            // hold it, and release (deposit) and unlock are refused, so a withdrawal would report a hold that nothing
            // enforces while the NFT stays transferable.
            foreach (var key in new[] { holderKey.ToString(), NewKey().ToString(), "" })
            {
                var withdrawn = await provider.WithdrawNFTAsync("nft1", "nft1", holder.Address.ToString(), key);
                Assert.IsTrue(withdrawn.IsError);
                Assert.AreEqual(EscrowCapabilityRequired, withdrawn.ErrorCode, withdrawn.Message);
                Assert.IsFalse(withdrawn.Result?.IsSuccessful ?? false);
            }
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));
            Assert.AreEqual(record, node.Record, "A refused withdrawal writes no lock marker.");
        }
    }

    [TestMethod]
    public async Task NftMint_WithARecipient_DeliversInTheMintTransaction()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            var recipient = new Ed25519Account(NewKey()).Address.ToString();
            var minted = await provider.MintNFTAsync(new MintWeb3NFTRequest { Title = "throwaway", Symbol = "OASIS", SendToAddressAfterMinting = recipient });

            Assert.IsFalse(minted.IsError, minted.Message);
            Assert.AreEqual(1, node.Submissions);
            Assert.AreEqual(recipient, (string?)SubmittedRecord(node)["SendToAddressAfterMinting"]);
            // One signed write both mints and delivers, so the mint result carries the delivery transaction too.
            Assert.AreEqual(minted.Result.TransactionResult, minted.Result.SendNFTTransactionResult);
            Assert.AreEqual(minted.Result.TransactionResult, minted.Result.Web3NFT.SendNFTTransactionHash);
        }
    }

    [TestMethod]
    public async Task NftMint_ForARecipientAvatarWithoutItsAddress_IsRefusedNotMintedToTheMintAccount()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            // The NFT manager checks the address is linked to the recipient avatar and sets SendToAddressAfterMinting.
            // An avatar named without that address must not leave the NFT with OASIS's own mint account instead.
            var requests = new[]
            {
                new MintWeb3NFTRequest { Title = "throwaway", Symbol = "OASIS", SendToAvatarAfterMintingId = Guid.NewGuid() },
                new MintWeb3NFTRequest { Title = "throwaway", Symbol = "OASIS", SendToAvatarAfterMintingUsername = "recipient" },
                new MintWeb3NFTRequest { Title = "throwaway", Symbol = "OASIS", SendToAvatarAfterMintingEmail = "recipient@example.test" }
            };

            foreach (var request in requests)
            {
                var minted = await provider.MintNFTAsync(request);
                Assert.IsTrue(minted.IsError, "A recipient avatar without its address must not be minted to the mint account.");
                Assert.AreEqual(AddressInvalid, minted.ErrorCode, minted.Message);
            }
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task TokenBurn_WithoutAKey_IsRefusedBeforeAnyRequest()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            node.Record = TokenRecord("OASIS", new Dictionary<string, decimal> { [Normalized(hot.Address)] = 10m });

            var result = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
            {
                Amount = 1, TokenAddress = "OASIS", OwnerPublicKey = "", OwnerPrivateKey = "", OwnerSeedPhrase = ""
            });

            Assert.IsTrue(result.IsError, "A burn without the holder's key must not debit the configured account.");
            Assert.AreEqual(OwnershipNotProven, result.ErrorCode);
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task TokenBurn_DebitsOnlyTheWalletWhoseKeySignedIt()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holderKey = NewKey();
            var holder = Normalized(new Ed25519Account(holderKey).Address);
            node.Record = TokenRecord("OASIS", new Dictionary<string, decimal> { [Normalized(hot.Address)] = 10m, [holder] = 5m });

            var result = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
            {
                BurntByAvatarId = Guid.NewGuid(), Amount = 2, TokenAddress = "OASIS",
                FromWalletAddress = holder, OwnerPublicKey = "", OwnerPrivateKey = holderKey.ToString(), OwnerSeedPhrase = ""
            });

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(1, node.Submissions);
            var stored = SubmittedRecord(node);
            Assert.AreEqual(3m, (decimal)stored["Balances"]![holder]!);
            Assert.AreEqual(10m, (decimal)stored["Balances"]![Normalized(hot.Address)]!);
            Assert.AreEqual(13m, (decimal)stored["Supply"]!);
        }
    }

    [TestMethod]
    public async Task TokenBurn_ShapedLikeTheWalletManagers_SignsWithTheBurnersOwnGeneratedWallet()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            // WalletManager.BurnTokenAsync passes the burning avatar's own proven wallet: its decrypted private key,
            // public key and address, in the formats this provider generated them.
            var wallet = (await provider.GenerateKeyPairAsync()).Result;
            var other = (await provider.GenerateKeyPairAsync()).Result;
            var holder = Normalized(new Ed25519Account(new Ed25519PrivateKey(wallet.PrivateKey, strict: false)).Address);
            node.Record = TokenRecord("OASIS", new Dictionary<string, decimal> { [Normalized(hot.Address)] = 10m, [holder] = 5m });

            var wrongPublicKey = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
            {
                BurntByAvatarId = Guid.NewGuid(), Amount = 1, TokenAddress = "OASIS", FromWalletAddress = wallet.WalletAddressLegacy,
                OwnerPublicKey = other.PublicKey, OwnerPrivateKey = wallet.PrivateKey, OwnerSeedPhrase = null
            });
            Assert.AreEqual(OwnershipNotProven, wrongPublicKey.ErrorCode, wrongPublicKey.Message);
            var wrongWallet = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
            {
                BurntByAvatarId = Guid.NewGuid(), Amount = 1, TokenAddress = "OASIS", FromWalletAddress = other.WalletAddressLegacy,
                OwnerPublicKey = wallet.PublicKey, OwnerPrivateKey = wallet.PrivateKey, OwnerSeedPhrase = null
            });
            Assert.AreEqual(OwnershipNotProven, wrongWallet.ErrorCode, wrongWallet.Message);
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));

            var burned = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
            {
                BurntByAvatarId = Guid.NewGuid(), Amount = 2, TokenAddress = "OASIS", FromWalletAddress = wallet.WalletAddressLegacy,
                OwnerPublicKey = wallet.PublicKey, OwnerPrivateKey = wallet.PrivateKey, OwnerSeedPhrase = null
            });
            Assert.IsFalse(burned.IsError, burned.Message);
            Assert.AreEqual(1, node.Submissions);
            var stored = SubmittedRecord(node);
            Assert.AreEqual(3m, (decimal)stored["Balances"]![holder]!);
            Assert.AreEqual(10m, (decimal)stored["Balances"]![Normalized(hot.Address)]!);
        }
    }

    [TestMethod]
    public async Task Transfers_ToAnythingButAnAptosAddress_AreRefusedBeforeAnyRequest()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var holderKey = NewKey();
            var holder = new Ed25519Account(holderKey);
            node.Record = TokenRecord("OASIS", new Dictionary<string, decimal> { [Normalized(holder.Address)] = 5m });

            foreach (var recipient in new[] { "not-an-address", "0x", "0xg", "0x" + new string('1', 65), "1234", "0x1/../x" })
            {
                // A custom-token credit to a string that is not an account address could never be spent again.
                foreach (var token in new[] { "OASIS", null })
                {
                    var sent = await provider.SendTokenAsync(new SendWeb3TokenRequest
                    {
                        FromTokenAddress = token, ToWalletAddress = recipient, Amount = 1, OwnerPrivateKey = holderKey.ToString()
                    });
                    Assert.AreEqual(AddressInvalid, sent.ErrorCode, $"{token ?? "APT"} to '{recipient}': {sent.Message}");
                }
                var paidOut = await provider.DepositAsync(1, recipient);
                Assert.AreEqual(AddressInvalid, paidOut.ErrorCode, $"Bridge payout to '{recipient}': {paidOut.Message}");
                Assert.IsFalse(paidOut.Result?.IsSuccessful ?? false);
                var nft = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenId = "nft1", ToWalletAddress = recipient, OwnerPrivateKey = holderKey.ToString() });
                Assert.AreEqual(AddressInvalid, nft.ErrorCode, $"NFT to '{recipient}': {nft.Message}");
            }
            Assert.AreEqual(0, node.Requests.Count, "An invalid recipient must not reach the node: " + string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task GetTransactions_RefusesAnythingButAnAptosAddress()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            foreach (var address in new[] { "../../v1/accounts/0x1/resources", "0x1/../../transactions/by_hash/0x1",
                         "0x1?limit=1", "0x1#", "0x", "1234", "0x" + new string('1', 65), "0xg", "", null })
            {
                var result = await provider.GetTransactionsAsync(new GetWeb3TransactionsRequest { WalletAddress = address });
                Assert.IsTrue(result.IsError, $"'{address}' must be refused.");
            }
            Assert.AreEqual(0, node.Requests.Count, "Caller input must not reach the node: " + string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task GetTransactions_UsesTheCanonicalAccountPath()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            await provider.GetTransactionsAsync(new GetWeb3TransactionsRequest { WalletAddress = "0xA" });

            CollectionAssert.AreEqual(new[] { $"get /v1/accounts/0x{new string('0', 63)}a/transactions" },
                node.Requests.Select(request => request.ToLowerInvariant()).ToArray());
        }
    }

    [TestMethod]
    public async Task GetTransactionStatus_RefusesAnythingButATransactionHash()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            foreach (var hash in new[] { "../accounts/0x1/resources", "0x1", "0x" + new string('a', 63) + "/../x",
                         "0x" + new string('a', 65), "0x" + new string('g', 64), "", null })
            {
                var result = await provider.GetTransactionStatusAsync(hash!);
                Assert.IsTrue(result.IsError, $"'{hash}' must be refused.");
            }
            Assert.AreEqual(0, node.Requests.Count, string.Join(", ", node.Requests));
        }
    }

    [TestMethod]
    public async Task GetTransactionStatus_AsksForTheCanonicalHash()
    {
        var (provider, _, node) = await StartAsync();
        using (node)
        {
            var hash = "0x" + new string('A', 64);
            var status = await provider.GetTransactionStatusAsync(hash);

            Assert.IsFalse(status.IsError, status.Message);
            CollectionAssert.AreEqual(new[] { "GET /v1/transactions/by_hash/0x" + new string('a', 64) }, node.Requests.ToArray());
        }
    }

    [TestMethod]
    public void TheHotAccountEntryFunctionRunner_IsNotPublic()
    {
        var exposed = typeof(AptosOASIS).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .Where(method => method.Name.StartsWith("SendSmartContractFunction", StringComparison.Ordinal))
            .Select(method => method.Name).ToArray();

        Assert.AreEqual(0, exposed.Length, "Public hot-key entry function runners: " + string.Join(", ", exposed));
    }
}
