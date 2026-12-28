using Moq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>What a store that does not declare itself private is handed, and whose HyperDrive settings steer a save.</summary>
// These classes register storage admission, which sets the node-wide query-only store list, so they do not run in parallel.
[Xunit.Collection("Node storage admission")]
public sealed partial class PublicStoreAccountRecordTests
{
    private const ProviderType Main = ProviderType.MongoDBOASIS;
    private const ProviderType Outside = ProviderType.IPFSOASIS;
    private const ProviderType Chain = ProviderType.TRONOASIS;

    public static TheoryData<string, bool> Paths => new()
    {
        { HyperDriveModes.V2, true }, { HyperDriveModes.V2, false }, { HyperDriveModes.Legacy, true }, { HyperDriveModes.Legacy, false }
    };

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AStoreThatIsNotPrivateNeverHoldsTheOnlyCopyOfAnAccountWithSecrets(string mode, bool sync)
    {
        using var rig = new Rig(mode, main: Outside);
        Avatar avatar = Create();
        // Pending reset fields are saved only after the stored account was read from a private store, and there is none here.
        avatar.ResetToken = null;
        avatar.ResetTokenExpires = null;

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.True(saved.IsError);
        Assert.Equal(Refused, saved.ErrorCode);
        Assert.Empty(rig.Received[Outside]);
        Assert.Equal("hash", avatar.Password);
        Assert.Equal("encrypted-key", avatar.ProviderWallets[Chain].Single().PrivateKey);
        Assert.Equal("encrypted-phrase", avatar.ProviderWallets[Chain].Single().SecretRecoveryPhrase);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ACopyToAnOutsideStoreCarriesNoSecrets(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { Outside }, replicate: true);

        var saved = await rig.SaveAsync(Create(), sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.NotEmpty(rig.Received[Outside]);
        Assert.All(rig.Received[Outside], AssertNoSecrets);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ASignedInPersonsSettingsDoNotSteerTheSaveOfSomeoneElse(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { ProviderType.Neo4jOASIS }, replicate: false);
        OASISRequestContext.CurrentAvatarId = Guid.NewGuid();
        OASISRequestContext.AvatarRoutingOverrides = new ProviderRoutingOverrides(autoReplicationEnabled: true);
        OASISRequestContext.RequestRoutingOverrides = new ProviderRoutingOverrides(autoReplicationEnabled: true);

        var saved = await rig.SaveAsync(Create(), sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Empty(rig.Received[ProviderType.Neo4jOASIS]);
        Assert.True(OASISRequestContext.AvatarRoutingOverrides!.AutoReplicationEnabled);
    }

    // Legacy only: a V2 avatar save does not act on the replication setting today, with or without this change.
    [Theory]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    public async Task TheOwnersOwnSettingsStillApply(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { ProviderType.Neo4jOASIS }, replicate: false);
        Avatar avatar = Create();
        OASISRequestContext.CurrentAvatarId = avatar.Id;
        OASISRequestContext.AvatarRoutingOverrides = new ProviderRoutingOverrides(autoReplicationEnabled: true);

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.NotEmpty(rig.Received[ProviderType.Neo4jOASIS]);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task APersonsOwnHolonStillGoesToTheStoreTheyName(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { Outside }, replicate: false);
        Guid owner = Guid.NewGuid();
        OASISRequestContext.CurrentAvatarId = owner;
        var holons = new HolonManager(rig.Stores[Main], rig.Dna, rig.Providers);
        var holon = new Holon { Id = Guid.NewGuid(), Name = "mine", CreatedByAvatarId = owner };

        var saved = sync ? holons.SaveHolon(holon, owner, providerType: Outside)
            : await holons.SaveHolonAsync(holon, owner, providerType: Outside);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal(1, rig.HolonWrites[Outside]);
        Assert.Equal("mine", saved.Result.Name);
    }

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public async Task ASystemRecordDoesNotGoToAStoreThatIsNotPrivate(string mode)
    {
        using var rig = new Rig(mode, main: Outside);
        Guid owner = Guid.NewGuid();
        var holons = new HolonManager(rig.Stores[Outside], rig.Dna, rig.Providers);
        var record = new Holon { Id = Guid.NewGuid(), Name = "message", CreatedByAvatarId = owner };
        record.MetaData["oasisEntityType"] = "message";

        var saved = await holons.SaveSystemRecordAsync(record, owner);

        Assert.True(saved.IsError);
        Assert.Equal(0, rig.HolonWrites[Outside]);
    }

    private static Avatar Create()
    {
        var id = Guid.NewGuid();
        return new Avatar
        {
            Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true,
            CreatedDate = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            Password = "hash", VerificationToken = "verify", ResetToken = "reset", ResetTokenExpires = DateTime.UtcNow.AddHours(1),
            JwtToken = "jwt", RefreshToken = "refresh",
            RefreshTokens = new() { new RefreshToken { Token = "refresh", Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7) } },
            ProviderWallets = new() { [Chain] = new() { new ProviderWallet
            {
                WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "address", PublicKey = "public-key",
                PrivateKey = "encrypted-key", SecretRecoveryPhrase = "encrypted-phrase", IsDefaultWallet = true
            } } }
        };
    }

    private sealed record Secrets(string? Password, string? Verification, string? Reset, string? Jwt, string? Refresh, int Sessions,
        string? Key, string? Phrase);

    private static void AssertNoSecrets(Secrets received)
        => Assert.Equal(new Secrets(null, null, null, null, null, 0, null, null), received);

    private sealed class Rig : IDisposable
    {
        public readonly Dictionary<ProviderType, List<Secrets>> Received = new();
        public readonly Dictionary<ProviderType, IOASISStorageProvider> Stores = new();
        private readonly AvatarManager _avatars;
        public readonly HashSet<ProviderType> Down = new();
        public AvatarManager Avatars => _avatars;
        public readonly Dictionary<ProviderType, int> HolonWrites = new();
        public readonly List<IHolon> Written = new();
        public readonly ProviderManager Providers;
        public readonly OASISDNA Dna;
        private readonly Action<Mock<IOASISStorageProvider>, ProviderType>? _configure;

        public Rig(string mode, ProviderType main = Main, ProviderType[]? replicas = null, bool replicate = false,
            Action<Mock<IOASISStorageProvider>, ProviderType>? configure = null, bool failover = false)
        {
            _configure = configure;
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = mode,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ProviderMethodCallTimeOutSeconds = 30 },
                Security = new SecuritySettings(),
                SubscriptionConfig = new() { PlanType = "Gold" }
            } };
            var providers = Providers = new ProviderManager(null, Dna = dna);
            var listed = replicas ?? Array.Empty<ProviderType>();
            foreach (var type in listed.Prepend(main))
                providers.RegisterProvider(Store(type, active: true));
            Assert.False(providers.PublishRoutingOverrides(new ProviderRoutingOverrides(failover, replicate, false,
                failover ? listed.Prepend(main).ToArray() : new[] { main }, listed, new[] { main })).IsError);
            Assert.False(providers.SetAndActivateCurrentStorageProvider(Stores[main]).IsError);
            _avatars = new AvatarManager(Stores[main], dna, providers);
        }

        public Task<OASISResult<IAvatar>> SaveAsync(IAvatar avatar, bool sync, ProviderType providerType = ProviderType.Default)
            => sync ? Task.FromResult(_avatars.SaveAvatar(avatar, providerType: providerType, hideAuthDetails: false))
                : _avatars.SaveAvatarAsync(avatar, providerType: providerType, hideAuthDetails: false);

        private IOASISStorageProvider Store(ProviderType type, bool active)
        {
            var received = Received[type] = new List<Secrets>();
            var store = new Mock<IOASISStorageProvider>();
            if (type != Outside) store.As<IPrivateAccountStore>();
            OASISResult<IHolon> NoHolon() => new() { IsError = false };
            store.Setup(p => p.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<int>())).Returns(() => NoHolon());
            store.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<int>())).ReturnsAsync(() => NoHolon());
            OASISResult<IAvatar> Absent() => new() { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound };
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => Absent());
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => Absent());
            _configure?.Invoke(store, type);
            store.SetupAllProperties();
            store.Object.ProviderType = new EnumValue<ProviderType>(type);
            store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
            store.Object.ProviderName = type.ToString();
            store.Object.IsProviderActivated = active;
            OASISResult<bool> Activate() { store.Object.IsProviderActivated = true; return new OASISResult<bool>(true); }
            store.Setup(p => p.ActivateProvider()).Returns(Activate);
            store.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(Activate);
            OASISResult<IAvatar> Save(IAvatar avatar)
            {
                if (Down.Contains(type)) return new OASISResult<IAvatar> { IsError = true, Message = "The store is down." };
                var wallet = avatar.ProviderWallets?.GetValueOrDefault(Chain)?.SingleOrDefault();
                received.Add(new Secrets(avatar.Password, avatar.VerificationToken, avatar.ResetToken, avatar.JwtToken,
                    avatar.RefreshToken, avatar.RefreshTokens?.Count ?? 0, wallet?.PrivateKey, wallet?.SecretRecoveryPhrase));
                avatar.ProviderUniqueStorageKey[type] = "key-on-" + type;
                return new OASISResult<IAvatar>(avatar) { IsSaved = true };
            }
            store.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
            store.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
            HolonWrites[type] = 0;
            OASISResult<IHolon> SaveHolon(IHolon holon) { HolonWrites[type]++; Written.Add(holon); return new OASISResult<IHolon>(holon) { IsSaved = true }; }
            store.Setup(p => p.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
                It.IsAny<bool>())).Returns((IHolon holon, bool _, bool _, int _, bool _, bool _) => SaveHolon(holon));
            store.Setup(p => p.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(),
                It.IsAny<bool>())).ReturnsAsync((IHolon holon, bool _, bool _, int _, bool _, bool _) => SaveHolon(holon));
            return Stores[type] = store.Object;
        }

        public void Dispose()
        {
            OASISRequestContext.CurrentAvatarId = null;
            OASISRequestContext.AvatarRoutingOverrides = null;
            OASISRequestContext.RequestRoutingOverrides = null;
        }
    }
}
