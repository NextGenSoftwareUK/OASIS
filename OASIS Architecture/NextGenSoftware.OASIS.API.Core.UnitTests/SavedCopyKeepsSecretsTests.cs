using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>An avatar loaded with its secrets hidden and then saved leaves the wallet keys, recovery phrases and tokens as
/// they were in every store that is written: the first store, a failover store and a replica, in both HyperDrive modes.</summary>
public sealed class SavedCopyKeepsSecretsTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;

    public static TheoryData<HyperDriveModes, bool, string> Cases
    {
        get
        {
            var data = new TheoryData<HyperDriveModes, bool, string>();
            foreach (var mode in new[] { HyperDriveModes.V2, HyperDriveModes.Legacy })
                foreach (var sync in new[] { true, false })
                    foreach (var path in new[] { "first", "failover", "replica" })
                        data.Add(mode, sync, path);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task SavingAHiddenCopyKeepsTheStoredSecrets(HyperDriveModes mode, bool sync, string path)
    {
        var id = Guid.NewGuid();
        var stored = new Avatar
        {
            Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = DateTime.UtcNow, Version = 1,
            VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), Password = BCrypt.Net.BCrypt.HashPassword("made-up password", 4),
            VerificationToken = "made-up-verify", ResetToken = "made-up-reset", ResetTokenExpires = DateTime.UtcNow.AddHours(1), RefreshToken = "made-up-refresh",
            RefreshTokens = new() { new RefreshToken { Token = "made-up-refresh", Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7) } },
            ProviderWallets = new() { [Chain] = new() { new ProviderWallet
            {
                WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "address", PublicKey = "public-key",
                PrivateKey = "made-up-encrypted-key", SecretRecoveryPhrase = "made-up-encrypted-phrase", IsDefaultWallet = true
            } } }
        };

        var writes = new List<(ProviderType Store, IAvatar Avatar)>();
        var database = new Dictionary<Guid, IAvatar> { [id] = AvatarAuthResponse.Detach(stored) };

        IOASISStorageProvider Store(ProviderType type, bool refuses)
        {
            var store = new Mock<IOASISStorageProvider>();
            store.SetupAllProperties();
            store.Object.ProviderType = new EnumValue<ProviderType>(type);
            store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
            store.Object.ProviderName = "secrets-" + type;
            store.Object.IsProviderActivated = true;
            store.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
            store.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            OASISResult<IAvatar> Load(Guid wanted) => database.TryGetValue(wanted, out IAvatar? found)
                ? new OASISResult<IAvatar>(AvatarAuthResponse.Detach(found)) { IsLoaded = true }
                : new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "not found" };
            OASISResult<IAvatar> Save(IAvatar avatar)
            {
                writes.Add((type, AvatarAuthResponse.Detach(avatar)));
                return refuses
                    ? new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, Message = "the store is down" }
                    : new OASISResult<IAvatar>(avatar) { IsSaved = true };
            }
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid wanted, int _) => Load(wanted));
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid wanted, int _) => Load(wanted));
            store.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
            store.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
            return store.Object;
        }

        var primary = Store(ProviderType.MongoDBOASIS, refuses: path == "failover");
        var second = Store(ProviderType.Neo4jOASIS, refuses: false);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = mode,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
            Security = new SecuritySettings()
        } };
        var providers = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = path == "failover", IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = path == "replica"
        };
        providers.RegisterProvider(primary);
        providers.RegisterProvider(second);
        var list = new List<EnumValue<ProviderType>> { new(ProviderType.MongoDBOASIS), new(ProviderType.Neo4jOASIS) };
        providers.SetAndReplaceAutoFailOverListForProviders(list);
        providers.SetAndReplaceAutoReplicationListForProviders(list);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(primary).IsError);
        var avatars = new AvatarManager(primary, dna, providers);

        IAvatar hidden = avatars.HideAuthDetails(AvatarAuthResponse.Detach(stored));
        Assert.Null(hidden.ProviderWallets[Chain].Single().PrivateKey);
        hidden.FirstName = "Renamed";

        var saved = sync
            ? avatars.SaveAvatar(hidden, waitForAutoReplicationResult: true)
            : await avatars.SaveAvatarAsync(hidden, waitForAutoReplicationResult: true);

        var expectedStore = path == "first" ? ProviderType.MongoDBOASIS : ProviderType.Neo4jOASIS;
        Assert.True(writes.Any(write => write.Store == expectedStore),
            $"no write reached {expectedStore}: {saved.Message}; wrote to {string.Join(",", writes.Select(write => write.Store))}");
        Assert.All(writes, write =>
        {
            IProviderWallet wallet = Assert.Single(write.Avatar.ProviderWallets[Chain]);
            Assert.Equal("made-up-encrypted-key", wallet.PrivateKey);
            Assert.Equal("made-up-encrypted-phrase", wallet.SecretRecoveryPhrase);
            Assert.Equal(stored.Password, write.Avatar.Password);
            Assert.Equal("made-up-verify", write.Avatar.VerificationToken);
            Assert.Equal("made-up-reset", write.Avatar.ResetToken);
            Assert.Equal("made-up-refresh", Assert.Single(write.Avatar.RefreshTokens).Token);
        });
        Assert.Null(hidden.ProviderWallets[Chain].Single().PrivateKey);
    }
}
