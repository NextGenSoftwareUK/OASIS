using NextGenSoftware.OASIS.API.Core.Helpers.Crypto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NBitcoin;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Newtonsoft.Json;
using Rijndael256;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Wallet files: nothing readable or unusable reaches a store, and a refused file leaves nothing behind.</summary>
public sealed partial class PublicStoreAccountRecordTests
{
    private const string NodeKey = "this-node-wallet-key-for-tests";

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public async Task ASaveToMongoDbKeepsTheWalletKeys(string mode)
    {
        using var rig = new Rig(mode);

        var saved = await rig.SaveAsync(Create(), sync: false);

        Assert.False(saved.IsError, saved.Message);
        var stored = rig.Received[Main].Last();
        Assert.Equal(("encrypted-key", "encrypted-phrase"), (stored.Key, stored.Phrase));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AReadableKeyAndPhraseAreStoredEncryptedAndTheFileIsLeftAlone(bool whole, bool sync)
    {
        var (key, publicKey, phrase) = NewSecrets();
        using var files = new WalletFile(whole, Wallet(key, publicKey, phrase));
        using var import = new ImportRig();

        var (error, message) = await import.ImportAsync(files.Path, whole, sync);

        Assert.False(error, message);
        Assert.Contains("readable private keys", message);
        var stored = import.Rig.Received[Main].Last();
        Assert.Equal(key, Decrypt(stored.Key!));
        Assert.Equal(phrase, Decrypt(stored.Phrase!));
        Assert.Contains(key, File.ReadAllText(files.Path));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ValuesThisNodeEncryptedAreKeptAsTheyAre(bool whole, bool sync)
    {
        var (key, publicKey, phrase) = NewSecrets();
        string encryptedKey = Encrypt(key, NodeKey), encryptedPhrase = Encrypt(phrase, NodeKey);
        using var files = new WalletFile(whole, Wallet(encryptedKey, publicKey, encryptedPhrase));
        using var import = new ImportRig();

        var (error, message) = await import.ImportAsync(files.Path, whole, sync);

        Assert.False(error, message);
        Assert.DoesNotContain("readable private keys", message);
        var stored = import.Rig.Received[Main].Last();
        Assert.Equal((encryptedKey, encryptedPhrase), (stored.Key, stored.Phrase));
    }

    public static TheoryData<string> Refusals => new() { "otherNodeKey", "otherNodePhrase", "unknownKey", "keyOfAnotherWallet", "notAPhrase" };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task AValueThatCannotBeCheckedRefusesTheWholeFile(string reason)
    {
        var (key, publicKey, phrase) = NewSecrets();
        var good = Wallet(key, publicKey, phrase);
        var (badKey, badPublic, badPhrase) = NewSecrets();
        string bad = reason switch
        {
            "otherNodeKey" => Encrypt(badKey, "another-node-wallet-key"),
            "otherNodePhrase" => Encrypt(badPhrase, "another-node-wallet-key"),
            "unknownKey" => "a key in a format OASIS cannot check",
            "keyOfAnotherWallet" => NewSecrets().Key,
            _ => "these words are not a recovery phrase at all"
        };
        bool inPhrase = reason is "otherNodePhrase" or "notAPhrase";
        var refused = Wallet(inPhrase ? badKey : bad, badPublic, inPhrase ? bad : badPhrase);
        refused.Name = "the-bad-one";
        using var files = new WalletFile(true, good, refused);
        using var import = new ImportRig();

        var (error, message) = await import.ImportAsync(files.Path, whole: true, sync: false);

        Assert.True(error);
        Assert.Contains("the-bad-one", message);
        Assert.Contains("Nothing was imported", message);
        Assert.DoesNotContain(bad, message);
        Assert.DoesNotContain(key, message);
        Assert.Empty(import.Rig.Received[Main]);
    }

    [Theory]
    [InlineData(true, "already linked to another avatar")]
    [InlineData(false, "could not check whether another avatar already holds it")]
    public async Task AKeyThatMayBelongToAnotherAvatarRefusesTheFile(bool held, string why)
    {
        var (key, publicKey, phrase) = NewSecrets();
        using var files = new WalletFile(true, Wallet(key, publicKey, phrase));
        using var import = new ImportRig();
        import.KeyHolder = () => new()
        {
            IsError = true, Message = "The store could not be read.",
            ErrorCode = held ? OASISResultErrorCodes.AmbiguousIdentity : null
        };

        var (error, message) = await import.ImportAsync(files.Path, whole: true, sync: false);

        Assert.True(error);
        Assert.Contains(why, message);
        Assert.Contains("Nothing was imported", message);
        Assert.DoesNotContain(key, message);
        Assert.Empty(import.Rig.Received[Main]);
    }

    [Fact]
    public async Task AnExportFromThisNodeImportsBack()
    {
        var (key, publicKey, phrase) = NewSecrets();
        string encryptedKey = Encrypt(key, NodeKey), encryptedPhrase = Encrypt(phrase, NodeKey);
        using var source = new ImportRig(Wallet(encryptedKey, publicKey, encryptedPhrase));
        string path = Path.Combine(Path.GetTempPath(), "oasis-wallet-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var exported = await source.Wallets.ExportAllWalletsByIdAsync(source.Account.Id, path);
            Assert.False(exported.IsError, exported.Message);
            using var target = new ImportRig();

            var (error, message) = await target.ImportAsync(path, whole: true, sync: false);

            Assert.False(error, message);
            var stored = target.Rig.Received[Main].Last();
            Assert.Equal((encryptedKey, encryptedPhrase), (stored.Key, stored.Phrase));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task AnImportNoPrivateStoreTakesReturnsTheError()
    {
        var (key, publicKey, phrase) = NewSecrets();
        using var files = new WalletFile(false, Wallet(key, publicKey, phrase));
        using var import = new ImportRig();
        import.Rig.Down.Add(Main);

        var (error, message) = await import.ImportAsync(files.Path, whole: false, sync: false);

        Assert.True(error);
        Assert.Empty(import.Rig.Received[Main]);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Addresses = new();

    private static (string Key, string PublicKey, string Phrase) NewSecrets()
    {
        string key = Convert.ToHexString(new NBitcoin.Key().ToBytes()).ToLowerInvariant();
        // The import check works the public key and address out from the key, so a wallet file has to name the real ones.
        ChainIdentity identity = ChainAddress.FromPrivateKey(Chain, key, Network.Main);
        Addresses[identity.PublicKey] = identity.Address;
        return (key, identity.PublicKey, new Mnemonic(Wordlist.English, WordCount.Twelve).ToString());
    }

    private static ProviderWallet Wallet(string key, string publicKey, string phrase) => new()
    {
        WalletId = Guid.NewGuid(), Id = Guid.NewGuid(), Name = "from-file", ProviderType = Chain,
        PublicKey = publicKey, WalletAddress = Addresses[publicKey], PrivateKey = key, SecretRecoveryPhrase = phrase
    };

    private static string Encrypt(string value, string nodeKey) => Rijndael.Encrypt(value, nodeKey, KeySize.Aes256);
    private static string Decrypt(string value) => Rijndael.Decrypt(value, NodeKey, KeySize.Aes256);

    private sealed class WalletFile : IDisposable
    {
        public readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "oasis-wallet-" + Guid.NewGuid().ToString("N") + ".json");

        public WalletFile(bool whole, params ProviderWallet[] wallets)
            => File.WriteAllText(Path, whole
                ? JsonConvert.SerializeObject(new Dictionary<ProviderType, List<ProviderWallet>> { [Chain] = wallets.ToList() })
                : JsonConvert.SerializeObject(wallets.Single()));

        public void Dispose() => File.Delete(Path);
    }

    private sealed class ImportRig : IDisposable
    {
        public readonly Avatar Account = Create();
        public readonly Rig Rig;
        public readonly WalletManager Wallets;

        /// <summary>What the store answers when asked who holds a public key; nobody, unless a test says otherwise.</summary>
        public Func<OASISResult<IAvatar>> KeyHolder = () => new() { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound };

        public ImportRig(params ProviderWallet[] held)
        {
            Account.ProviderWallets = new() { [Chain] = held.Cast<IProviderWallet>().ToList() };
            Rig = new Rig(HyperDriveModes.V2, configure: (store, type) =>
            {
                store.Setup(p => p.LoadAvatar(Account.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(Account));
                store.Setup(p => p.LoadAvatarAsync(Account.Id, It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(Account));
                store.Setup(p => p.LoadAvatarByPublicKey(It.IsAny<string>(), It.IsAny<int>())).Returns(() => KeyHolder());
                store.Setup(p => p.LoadAvatarByPublicKeyAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(() => KeyHolder());
            });
            Rig.Dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256Key = NodeKey };
            Wallets = new WalletManager(Rig.Stores[Main], Rig.Dna, Rig.Providers, Rig.Avatars);
        }

        public async Task<(bool Error, string Message)> ImportAsync(string path, bool whole, bool sync)
        {
            if (whole)
            {
                var all = sync ? Wallets.ImportAllWalletsUsingJSONFileById(Account.Id, path)
                    : await Wallets.ImportAllWalletsUsingJSONFileByIdAsync(Account.Id, path);
                return (all.IsError, all.Message ?? string.Empty);
            }

            var one = sync ? Wallets.ImportWalletUsingJSONFileById(Account.Id, path)
                : await Wallets.ImportWalletUsingJSONFileByIdAsync(Account.Id, path);
            return (one.IsError, one.Message ?? string.Empty);
        }

        public void Dispose() => Rig.Dispose();
    }
}
