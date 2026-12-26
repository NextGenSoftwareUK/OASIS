using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.HashgraphOASIS.UnitTests;

// NFTManager.ValidateNFTRequest is the one recipient rule: it accepts any wallet linked to the recipient avatar (not
// only its default) and sets SendToAddressAfterMinting. The Hedera provider delivers to that address and looks up no
// recipient wallet itself. The SDK bridge is a fixture (Fixtures/nft-mint-recipient.mjs); nothing reaches a network.
[TestClass]
public sealed class HederaNftMintRecipientTests
{
    private const string Minter = "0.0.1001", RecipientDefault = "0.0.2001", RecipientLinked = "0.0.2002";

    private sealed class WalletRecords(params IAvatar[] avatars) : HashgraphOASIS
    {
        public override Task<OASISResult<bool>> ActivateProviderAsync()
        { IsProviderActivated = true; return Task.FromResult(new OASISResult<bool>(true)); }
        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0)
            => Loaded(avatars.SingleOrDefault(avatar => avatar.Id == id));
        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string username, int version = 0)
            => Loaded(avatars.SingleOrDefault(avatar => avatar.Username == username));
        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string email, int version = 0)
            => Loaded(avatars.SingleOrDefault(avatar => avatar.Email == email));
        private static Task<OASISResult<IAvatar>> Loaded(IAvatar? avatar)
            => Task.FromResult(new OASISResult<IAvatar> { Result = avatar!, IsLoaded = avatar != null });
    }

    private static Core.Holons.Avatar Avatar(Guid id, string name, params ProviderWallet[] wallets)
    {
        foreach (var wallet in wallets) { wallet.AvatarId = id; wallet.ProviderType = ProviderType.HashgraphOASIS; }
        return new Core.Holons.Avatar { Id = id, Username = name, Email = name + "@example.invalid", IsActive = true,
            ProviderWallets = new() { [ProviderType.HashgraphOASIS] = wallets.Cast<IProviderWallet>().ToList() } };
    }

    private static async Task<OASISResult<Core.Interfaces.NFT.Responses.IWeb3NFTTransactionResponse>> MintAsync(MintWeb3NFTRequest request)
    {
        var minter = Avatar(request.MintedByAvatarId, "minter", new ProviderWallet { Id = Guid.NewGuid(), IsDefaultWallet = true, WalletAddress = Minter,
            PublicKey = "fixture-public", PrivateKey = Rijndael256.Rijndael.Encrypt("test-only-explicit", new string('k', 32), Rijndael256.KeySize.Aes256) });
        var recipient = Avatar(request.SendToAvatarAfterMintingId == Guid.Empty ? Guid.NewGuid() : request.SendToAvatarAfterMintingId, "recipient",
            new ProviderWallet { Id = Guid.NewGuid(), IsDefaultWallet = true, WalletAddress = RecipientDefault },
            new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = RecipientLinked });
        var storage = new WalletRecords(minter, recipient);
        var dna = new DNA.OASISDNA(); dna.OASIS.HyperDriveMode = DNA.HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new() { LogSwitchingProviders = false };
        dna.OASIS.Security = new() { OASISProviderPrivateKeys = new() { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) } };
        var providers = new ProviderManager(null, dna); providers.RegisterProvider(storage);
        Assert.IsFalse(providers.SetAndActivateCurrentStorageProvider(storage).IsError);
        var ctor = typeof(WalletManager).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single(c => c.GetParameters().Length == 4);
        var manager = (WalletManager)ctor.Invoke(new object?[] { storage, dna, providers, null });
        var previous = Environment.GetEnvironmentVariable("OASIS_HEDERA_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_HEDERA_SDK_BRIDGE", Path.Combine(AppContext.BaseDirectory, "Fixtures", "nft-mint-recipient.mjs"));
        try { return await new HashgraphOASIS(network: "testnet", walletManager: manager).MintNFTAsync(request); }
        finally { Environment.SetEnvironmentVariable("OASIS_HEDERA_SDK_BRIDGE", previous); }
    }

    private static MintWeb3NFTRequest Request() => new()
    {
        MintedByAvatarId = Guid.NewGuid(), CollectionPublicKey = "0.0.3001", NumberToMint = 1, MemoText = "mint memo",
        JSONMetaDataURL = "https://example.invalid/original.json", NFTStandardType = NFTStandardType.HederaHTS
    };

    [TestMethod]
    public async Task MintToAnAccountLinkedToTheRecipientAvatarIsDeliveredThereNotToItsDefault()
    {
        var request = Request();
        request.SendToAvatarAfterMintingId = Guid.NewGuid();
        request.SendToAvatarAfterMintingUsername = "recipient";
        request.SendToAvatarAfterMintingEmail = "recipient@example.invalid";
        request.SendToAddressAfterMinting = RecipientLinked;

        var result = await MintAsync(request);

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(RecipientLinked, result.Result.Web3NFT.SendToAddressAfterMinting);
        Assert.IsFalse(string.IsNullOrWhiteSpace(result.Result.SendNFTTransactionResult));
    }

    // A recipient avatar with no account never passed the manager's rule, so it is refused before the mint, and the NFT
    // is never minted to the minter or delivered to the avatar's default instead.
    [DataTestMethod]
    [DataRow("id")] [DataRow("username")] [DataRow("email")]
    public async Task MintToARecipientAvatarWithoutAnAccountIsRefusedBeforeMinting(string selector)
    {
        var request = Request();
        request.SendToAvatarAfterMintingId = selector == "id" ? Guid.NewGuid() : Guid.Empty;
        request.SendToAvatarAfterMintingUsername = selector == "username" ? "recipient" : null;
        request.SendToAvatarAfterMintingEmail = selector == "email" ? "recipient@example.invalid" : null;

        var result = await MintAsync(request);

        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
        StringAssert.Contains(result.Message, "SendToAddressAfterMinting");
    }

    [TestMethod]
    public async Task ARecipientThatIsNotANumericHederaAccountIsRefusedBeforeMinting()
    {
        var request = Request();
        request.SendToAddressAfterMinting = "not-an-account";

        var result = await MintAsync(request);

        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
        StringAssert.Contains(result.Message, "numeric Hedera account");
    }
}
