using FluentAssertions;
using NBitcoin;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers.Crypto;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Newtonsoft.Json.Linq;
using Xunit;
using Key = NBitcoin.Key;
using Encoding = System.Text.Encoding;
using Fixture = NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.KeyManagerWalletOwnershipTests.Fixture;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// Linking a wallet by a signature, over a real local SQLite store: the owner's key never reaches OASIS, a nonce works once and for
/// five minutes, and nothing that was linked before changes. Every key is made in the test and thrown away.
/// </summary>
public sealed class WalletLinkProofTests
{
    private const ProviderType Evm = ProviderType.EthereumOASIS;
    private const string Site = "https://oasisomniverse.one";

    /// <summary>A wallet app: it has the key and signs the text it is given.</summary>
    private sealed record WalletApp(Key Key)
    {
        public static WalletApp New() => new(new Key());
        public string Evm => ChainAddress.FromPublicKey(ProviderType.EthereumOASIS, Key.PubKey.ToHex(), Network.Main).Address;
        public string Bitcoin => Key.PubKey.GetAddress(ScriptPubKeyType.Legacy, Network.Main).ToString();

        public string PersonalSign(string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            byte[] prefix = Encoding.UTF8.GetBytes($"\u0019Ethereum Signed Message:\n{body.Length}");
            CompactSignature signature = Key.SignCompact(new uint256(ChainAddress.Keccak256(prefix.Concat(body).ToArray())));
            return "0x" + Convert.ToHexString(signature.Signature).ToLowerInvariant() + (27 + signature.RecoveryId).ToString("x2");
        }

        /// <summary>The usual Bitcoin signed message: base64 of a header byte (31 and up for a compressed key) and the signature.</summary>
        public string BitcoinSign(string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            byte[] prefix = Encoding.UTF8.GetBytes("\u0018Bitcoin Signed Message:\n");
            byte[] length = body.Length < 0xFD ? new[] { (byte)body.Length } : new byte[] { 0xFD, (byte)body.Length, (byte)(body.Length >> 8) };
            CompactSignature signature = Key.SignCompact(NBitcoin.Crypto.Hashes.DoubleSHA256(prefix.Concat(length).Concat(body).ToArray()));
            return Convert.ToBase64String(new[] { (byte)(31 + signature.RecoveryId) }.Concat(signature.Signature).ToArray());
        }
    }

    private static Task AsCallerAsync(Func<Fixture, Guid, Task> verify, params ProviderWallet[] wallets) => AsCallerAsync(HyperDriveModes.V2, Fixture.RecordIdKey, verify, wallets);

    private static Task AsCallerAsync(string mode, string recordIdKey, Func<Fixture, Guid, Task> verify, params ProviderWallet[] wallets) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        Guid avatar = await fixture.SeedAvatarAsync(wallets);
        await AsAsync(avatar, () => verify(fixture, avatar));
    }, mode, recordIdKey);

    private static async Task AsAsync(Guid caller, Func<Task> action)
    {
        Guid? previous = OASISRequestContext.CurrentAvatarId;
        OASISRequestContext.CurrentAvatarId = caller;
        try { await action(); }
        finally { OASISRequestContext.CurrentAvatarId = previous; }
    }

    private static async Task<WalletLinkChallenge> ChallengeAsync(Fixture fixture, Guid avatar, string address, ProviderType chain = Evm)
    {
        var challenge = await fixture.Keys.CreateWalletLinkChallengeAsync(avatar, chain, address, Site);
        challenge.IsError.Should().BeFalse(challenge.Message);
        return challenge.Result;
    }

    private static async Task<List<IProviderWallet>> StoredAsync(Fixture fixture, Guid avatar, ProviderType chain = Evm)
        => (await fixture.StoredWalletsAsync(avatar)).TryGetValue(chain, out var wallets) ? wallets : new List<IProviderWallet>();

    private static void Refused<T>(OASISResult<T> result, string errorCode)
    {
        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(errorCode, result.Message);
        result.Result.Should().BeNull();
    }

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public Task ASignatureLinksAProvenWalletThatOasisCannotSignWith(string mode) => AsCallerAsync(mode, Fixture.RecordIdKey, async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        challenge.Message.Should().StartWith("oasisomniverse.one wants you to sign in with your Ethereum account:\n" + app.Evm + "\n").And.Contain(avatar.ToString()).And.Contain(challenge.Nonce);
        challenge.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(5), TimeSpan.FromSeconds(30));

        var linked = await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message));

        linked.IsError.Should().BeFalse(linked.Message);
        linked.Result.WalletAddress.Should().Be(app.Evm);
        linked.Result.MetaData.Should().Contain("controlProven", true).And.NotContainKey(WalletLinkProof.MetaDataKey);
        IProviderWallet stored = (await StoredAsync(fixture, avatar)).Should().ContainSingle().Subject;
        KeyManager.IsWalletControlProven(stored).Should().BeTrue();
        KeyManager.CanOasisSign(stored).Should().BeFalse();
        stored.IsDefaultWallet.Should().BeTrue("the chain had no default");
        var owner = fixture.Keys.GetAvatarIdForProviderPublicKey(stored.PublicKey);
        owner.IsError.Should().BeFalse(owner.Message);
        owner.Result.Should().Be(avatar);
    });

    [Fact]
    public Task ABitcoinWalletIsLinkedByItsOwnKindOfSignature() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Bitcoin, ProviderType.BitcoinOASIS);

        var linked = await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.BitcoinSign(challenge.Message));

        linked.IsError.Should().BeFalse(linked.Message);
        KeyManager.IsWalletControlProven((await StoredAsync(fixture, avatar, ProviderType.BitcoinOASIS)).Single()).Should().BeTrue();
    });

    [Fact]
    public Task AWatchOnlyWalletIsProvenInPlaceAndAKeyedDefaultStays()
    {
        WalletApp app = WalletApp.New();
        var watchOnly = new ProviderWallet { WalletId = Guid.NewGuid(), ProviderType = Evm, WalletAddress = app.Evm.ToLowerInvariant(), Name = "my ledger" };
        return KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
        {
            ProviderWallet keyed = fixture.ProvenWallet(Evm, out _);
            Guid avatar = await fixture.SeedAvatarAsync(keyed, watchOnly);
            await AsAsync(avatar, async () =>
            {
                WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
                var linked = await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message));

                linked.IsError.Should().BeFalse(linked.Message);
                List<IProviderWallet> stored = await StoredAsync(fixture, avatar);
                stored.Should().HaveCount(2);
                IProviderWallet proven = stored.Single(x => x.WalletId == watchOnly.WalletId);
                proven.Name.Should().Be("my ledger");
                proven.WalletAddress.Should().Be(watchOnly.WalletAddress);
                proven.IsDefaultWallet.Should().BeFalse();
                KeyManager.IsWalletControlProven(proven).Should().BeTrue();
                IProviderWallet untouched = stored.Single(x => x.WalletId == keyed.WalletId);
                untouched.IsDefaultWallet.Should().BeTrue();
                (untouched.PrivateKey == keyed.PrivateKey).Should().BeTrue("the stored key of another wallet must not change");
            });
        });
    }

    [Fact]
    public Task AWalletThatWasNeverProvenKeepsItsAddressAndItsPlaceAsDefault() => AsCallerAsync(async (fixture, avatar) =>
    {
        IProviderWallet before = (await StoredAsync(fixture, avatar)).Single();
        WalletApp other = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, other.Evm);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, other.PersonalSign(challenge.Message))).IsError.Should().BeFalse();

        IProviderWallet after = (await StoredAsync(fixture, avatar)).Single(x => x.WalletId == before.WalletId);
        after.WalletAddress.Should().Be(before.WalletAddress);
        after.IsDefaultWallet.Should().BeTrue("a wallet the owner relies on for receiving is not replaced by itself");
        KeyManager.IsWalletControlProven(after).Should().BeFalse();
    }, new ProviderWallet { WalletId = Guid.NewGuid(), ProviderType = Evm, WalletAddress = "0x00000000000000000000000000000000000000aa", IsDefaultWallet = true });

    [Fact]
    public Task AWrongSignatureIsRefusedAndTheRightOneStillWorks() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);

        foreach (string signature in new[] { WalletApp.New().PersonalSign(challenge.Message), app.PersonalSign(challenge.Message + " "), app.PersonalSign("hello"), "", null! })
            Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature), KeyManager.WalletProofInvalidErrorCode);

        (await StoredAsync(fixture, avatar)).Should().BeEmpty();
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message))).IsError.Should().BeFalse();
    });

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public Task ANonceWorksOnce(string mode) => AsCallerAsync(mode, Fixture.RecordIdKey, async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        string signature = app.PersonalSign(challenge.Message);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature)).IsError.Should().BeFalse();

        Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature), KeyManager.WalletProofChallengeUsedErrorCode);
        (await StoredAsync(fixture, avatar)).Should().ContainSingle();
    });

    [Fact]
    public Task TwoRequestsWithOneNonceLinkOneWallet() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        string signature = app.PersonalSign(challenge.Message);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature))));

        results.Count(x => !x.IsError).Should().Be(1, string.Join(" | ", results.Select(x => x.Message)));
        (await StoredAsync(fixture, avatar)).Should().ContainSingle();
    });

    [Fact]
    public Task ANewRequestReplacesTheOldOne() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge first = await ChallengeAsync(fixture, avatar, app.Evm);
        WalletLinkChallenge second = await ChallengeAsync(fixture, avatar, app.Evm);
        second.Nonce.Should().NotBe(first.Nonce);

        Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, first.Nonce, app.PersonalSign(first.Message)), KeyManager.WalletProofChallengeNotFoundErrorCode);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, second.Nonce, app.PersonalSign(second.Message))).IsError.Should().BeFalse();
    });

    [Fact]
    public Task AnExpiredRequestIsRefused() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        // Moves the stored request into the past, as if the owner had waited.
        const string key = "walletLinkChallengeText";
        Guid id = KeyManager.WalletLinkChallengeId(Fixture.RecordIdKey, avatar);
        IHolon record = (await fixture.Provider.LoadHolonAsync(id)).Result;
        JObject text = JObject.Parse(record.MetaData[key].ToString()!);
        text["IssuedAt"] = DateTime.UtcNow.AddMinutes(-6);
        text["ExpiresAt"] = DateTime.UtcNow.AddMinutes(-1);
        record.MetaData[key] = text.ToString();
        var saved = await fixture.Provider.SaveHolonAsync(record);
        saved.IsError.Should().BeFalse(saved.Message);

        Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message)), KeyManager.WalletProofChallengeExpiredErrorCode);
        (await StoredAsync(fixture, avatar)).Should().BeEmpty();
    });

    // An ordinary save cannot carry the system's entity type, so a record without it was not written by KeyManager.
    [Fact]
    public Task ARequestThatOasisDidNotWriteIsNotOpenAndTheNextOneReplacesIt() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        var invented = new WalletLinkProof
        {
            AvatarId = avatar, ProviderType = Evm, Address = app.Evm, Origin = "https://example.test", Nonce = "00112233445566778899aabbccddeeff",
            IssuedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddYears(1)
        };
        Guid id = KeyManager.WalletLinkChallengeId(Fixture.RecordIdKey, avatar);
        var written = await fixture.Provider.SaveHolonAsync(new Holon
        {
            Id = id, Name = "invented", CreatedByAvatarId = avatar, Version = 1, VersionId = Guid.NewGuid(),
            MetaData = new() { ["walletLinkChallengeText"] = invented.ToJson(), ["walletLinkChallengeUsed"] = "false" }
        });
        written.IsError.Should().BeFalse(written.Message);

        Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, invented.Nonce, app.PersonalSign(invented.Message)), KeyManager.WalletProofChallengeNotFoundErrorCode);
        (await StoredAsync(fixture, avatar)).Should().BeEmpty();

        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message))).IsError.Should().BeFalse();
    });

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public Task WithoutARecordIdKeyNothingIsStoredOrLinked(string? recordIdKey) => AsCallerAsync(HyperDriveModes.V2, recordIdKey!, async (fixture, avatar) =>
    {
        Refused(await fixture.Keys.CreateWalletLinkChallengeAsync(avatar, Evm, WalletApp.New().Evm, Site), KeyManager.WalletLinkNotConfiguredErrorCode);
        Refused(await fixture.Keys.LinkWalletWithSignatureAsync(avatar, "00", "0x00"), KeyManager.WalletLinkNotConfiguredErrorCode);
        (await StoredAsync(fixture, avatar)).Should().BeEmpty();
    });

    [Fact]
    public void TheRequestsPlaceDependsOnTheAvatarAndTheServersKey()
    {
        Guid avatar = Guid.NewGuid();
        Guid id = KeyManager.WalletLinkChallengeId("one key", avatar);

        KeyManager.WalletLinkChallengeId("one key", avatar).Should().Be(id);
        KeyManager.WalletLinkChallengeId("another key", avatar).Should().NotBe(id);
        KeyManager.WalletLinkChallengeId("one key", Guid.NewGuid()).Should().NotBe(id);
    }

    [Fact]
    public Task AnotherAvatarCannotUseTheNonceOrTheSignature() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        string signature = app.PersonalSign(challenge.Message);
        Guid thief = await fixture.SeedAvatarAsync();

        await AsAsync(thief, async () =>
        {
            Refused(await fixture.Keys.LinkWalletWithSignatureAsync(thief, challenge.Nonce, signature), KeyManager.WalletProofChallengeNotFoundErrorCode);
            WalletLinkChallenge own = await ChallengeAsync(fixture, thief, app.Evm);
            Refused(await fixture.Keys.LinkWalletWithSignatureAsync(thief, own.Nonce, signature), KeyManager.WalletProofInvalidErrorCode);
            // Nor act for the avatar itself.
            (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature)).IsError.Should().BeTrue();
            (await fixture.Keys.CreateWalletLinkChallengeAsync(avatar, Evm, app.Evm, Site)).IsError.Should().BeTrue();
        });

        (await StoredAsync(fixture, thief)).Should().BeEmpty();
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, signature)).IsError.Should().BeFalse("the owner's own request is still open");
    });

    [Fact]
    public Task AKeyAnotherAvatarHasProvenIsRefused() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge first = await ChallengeAsync(fixture, avatar, app.Evm);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, first.Nonce, app.PersonalSign(first.Message))).IsError.Should().BeFalse();
        Guid second = await fixture.SeedAvatarAsync();

        await AsAsync(second, async () =>
        {
            WalletLinkChallenge challenge = await ChallengeAsync(fixture, second, app.Evm);
            var refused = await fixture.Keys.LinkWalletWithSignatureAsync(second, challenge.Nonce, app.PersonalSign(challenge.Message));
            Refused(refused, KeyManager.WalletKeyAlreadyLinkedErrorCode);
            refused.Message.Should().NotContain(avatar.ToString());
        });

        (await StoredAsync(fixture, second)).Should().BeEmpty();
    });

    [Theory]
    [InlineData(ProviderType.CardanoOASIS, "addr1qx2fxv2umyhttkxyxp8x0dlpdt3k6cwng5pxj3jhsydzer3n0d3vllmyqwsx5wktcd8cc3sq835lu7drv2xwl2wywfgse35a3x", Site, KeyManager.WalletProofUnsupportedErrorCode)]
    [InlineData(ProviderType.BitcoinOASIS, "bc1p5cyxnuxmeuwuvkwfem96lqzszd02n6xdcjrs20cac6yqjjwudpxqkedrcr", Site, KeyManager.WalletProofUnsupportedErrorCode)]
    [InlineData(Evm, "0x1234", Site, KeyManager.WalletAddressInvalidErrorCode)]
    [InlineData(Evm, "0x00000000000000000000000000000000000000aa\nURI: https://example.test", Site, KeyManager.WalletAddressInvalidErrorCode)]
    [InlineData(Evm, "0x00000000000000000000000000000000000000aa", "https://example.test", KeyManager.WalletLinkOriginNotAllowedErrorCode)]
    [InlineData(Evm, "0x00000000000000000000000000000000000000aa", "http://oasisomniverse.one", KeyManager.WalletLinkOriginNotAllowedErrorCode)]
    [InlineData(Evm, "0x00000000000000000000000000000000000000aa", "https://oasisomniverse.one.example.test", KeyManager.WalletLinkOriginNotAllowedErrorCode)]
    [InlineData(Evm, "0x00000000000000000000000000000000000000aa", "null", KeyManager.WalletLinkOriginNotAllowedErrorCode)]
    public Task ARequestThatCannotBeProvenIsRefusedWithoutARecord(ProviderType chain, string address, string origin, string errorCode) => AsCallerAsync(async (fixture, avatar) =>
    {
        Refused(await fixture.Keys.CreateWalletLinkChallengeAsync(avatar, chain, address, origin), errorCode);
        (await fixture.Provider.LoadHolonAsync(KeyManager.WalletLinkChallengeId(Fixture.RecordIdKey, avatar))).Result.Should().BeNull();
    });

    // The wallet list is written by its owner, so a proof in it could be anything. Only the stored one counts.
    [Fact]
    public Task AProofSentWithAWalletSaveIsIgnoredAndTheStoredOneIsKept() => AsCallerAsync(async (fixture, avatar) =>
    {
        WalletApp app = WalletApp.New();
        WalletLinkChallenge challenge = await ChallengeAsync(fixture, avatar, app.Evm);
        (await fixture.Keys.LinkWalletWithSignatureAsync(avatar, challenge.Nonce, app.PersonalSign(challenge.Message))).IsError.Should().BeFalse();
        IProviderWallet proven = (await StoredAsync(fixture, avatar)).Single();
        string proof = proven.MetaData[WalletLinkProof.MetaDataKey].ToString()!;
        var fromCaller = new Dictionary<ProviderType, List<IProviderWallet>> { [Evm] = new()
        {
            new ProviderWallet { WalletId = proven.WalletId, AvatarId = avatar, ProviderType = Evm, WalletAddress = proven.WalletAddress, PublicKey = proven.PublicKey, Name = "renamed", IsDefaultWallet = true, MetaData = new() { ["controlProven"] = true } },
            new ProviderWallet { WalletId = Guid.NewGuid(), AvatarId = avatar, ProviderType = Evm, WalletAddress = WalletApp.New().Evm, MetaData = new() { [WalletLinkProof.MetaDataKey] = proof, ["controlProven"] = true, ["note"] = "mine" } }
        } };

        var saved = await fixture.Wallets.SaveCallerProviderWalletsForAvatarByIdAsync(avatar, fromCaller);

        saved.IsError.Should().BeFalse(saved.Message);
        List<IProviderWallet> stored = await StoredAsync(fixture, avatar);
        IProviderWallet kept = stored.Single(x => x.WalletId == proven.WalletId);
        kept.Name.Should().Be("renamed");
        KeyManager.IsWalletControlProven(kept).Should().BeTrue();
        IProviderWallet added = stored.Single(x => x.WalletId != proven.WalletId);
        added.MetaData.Should().ContainKey("note").And.NotContainKey(WalletLinkProof.MetaDataKey).And.NotContainKey("controlProven");
        KeyManager.IsWalletControlProven(added).Should().BeFalse();
    });

    [Theory]
    [InlineData(Evm)]
    [InlineData(ProviderType.TRONOASIS)]
    [InlineData(ProviderType.BitcoinOASIS)]
    public Task AWalletLinkedByPrivateKeyHasTheChainsOwnAddress(ProviderType chain) => AsCallerAsync(async (fixture, avatar) =>
    {
        var key = new Key();
        string expected = ChainAddress.FromPublicKey(chain, key.PubKey.ToHex(), Network.Main).Address;

        var linked = fixture.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar, chain, key.GetWif(Network.Main).ToString());

        linked.IsError.Should().BeFalse(linked.Message);
        linked.Result.WalletAddress.Should().Be(expected);
        IProviderWallet stored = (await StoredAsync(fixture, avatar, chain)).Single();
        stored.WalletAddress.Should().Be(expected).And.StartWith(chain == Evm ? "0x" : chain == ProviderType.TRONOASIS ? "T" : "1");
    });

    [Fact]
    public Task AKeyForAChainWithNoRuleIsRefusedInsteadOfGettingAWrongAddress() => AsCallerAsync(async (fixture, avatar) =>
    {
        var key = new Key();

        Refused(fixture.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar, ProviderType.CardanoOASIS, key.GetWif(Network.Main).ToString()), KeyManager.WalletKeyFormatUnsupportedErrorCode);
        Refused(fixture.Keys.LinkProviderPublicKeyToAvatarById(Guid.Empty, avatar, ProviderType.CardanoOASIS, key.PubKey.ToHex(), null), KeyManager.WalletAddressRequiredErrorCode);
        (await StoredAsync(fixture, avatar, ProviderType.CardanoOASIS)).Should().BeEmpty();
    });
}
