using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// What leaves the box when an avatar is saved: a store outside the OASIS databases is written the storage record, which
/// never carries credentials; a non-local OASIS store is given a copy without wallet private keys, and the caller's avatar
/// (with its keys) is never changed by a save.
/// </summary>
public class AvatarProviderStorageTests
{
    private const string PasswordHash = "$2a$11$stored-password-hash";

    private static Avatar AvatarWithCredentials() => new()
    {
        Id = Guid.NewGuid(), Username = "storage-user", Email = "storage@example.invalid", FirstName = "Store", LastName = "Tester",
        Password = PasswordHash, VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
        ResetTokenExpires = DateTime.UtcNow.AddHours(1), JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
        RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
        HerzVoiceprintId = "voiceprint-reference-value", VoiceprintId = "voiceprint-reference-value-2",
        ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
        {
            [ProviderType.EOSIOOASIS] = new() { new ProviderWallet { WalletAddress = "storageuser1", PrivateKey = "wallet-private-key-value",
                SecretRecoveryPhrase = "wallet-recovery-phrase-value", ProviderType = ProviderType.EOSIOOASIS } }
        }
    };

    public static readonly string[] Secrets =
    {
        PasswordHash, "verification-token-value", "reset-token-value", "jwt-token-value", "refresh-token-value",
        "stored-refresh-token-value", "wallet-private-key-value", "wallet-recovery-phrase-value", "voiceprint-reference-value"
    };

    [Fact]
    public void TheStorageRecordCarriesTheProfileAndNoCredentialWhicheverSerialiserWritesIt()
    {
        var avatar = AvatarWithCredentials();
        var record = AvatarStorageRecord.From(avatar);

        foreach (var json in new[]
        {
            System.Text.Json.JsonSerializer.Serialize(record),
            Newtonsoft.Json.JsonConvert.SerializeObject(record)
        })
        {
            foreach (var secret in Secrets)
                Assert.DoesNotContain(secret, json);
            foreach (var withheld in new[] { "Password", "Token", "ProviderWallets", "Voiceprint", "ResetTokenExpires" })
                Assert.DoesNotContain(withheld, json);
            Assert.Contains("storage-user", json);
            Assert.Contains(avatar.Id.ToString(), json);
        }

        // Read back as an avatar the listed fields arrive and the withheld ones are empty.
        var read = Newtonsoft.Json.JsonConvert.DeserializeObject<Avatar>(Newtonsoft.Json.JsonConvert.SerializeObject(record));
        Assert.Equal(avatar.Id, read.Id);
        Assert.Equal("storage-user", read.Username);
        Assert.Equal("storage@example.invalid", read.Email);
        Assert.Null(read.Password);
        Assert.Null(read.ResetToken);
    }

    [Fact]
    public void TheStorageRecordIsACopy()
    {
        var avatar = AvatarWithCredentials();
        avatar.ProviderUniqueStorageKey = new Dictionary<ProviderType, string> { [ProviderType.EOSIOOASIS] = "row-1" };
        var record = AvatarStorageRecord.From(avatar);

        record.ProviderUniqueStorageKey[ProviderType.EOSIOOASIS] = "changed";
        record.Username = "changed";

        Assert.Equal("row-1", avatar.ProviderUniqueStorageKey[ProviderType.EOSIOOASIS]);
        Assert.Equal("storage-user", avatar.Username);
    }

    private static (AvatarManager Manager, List<IAvatar> Saved) ManagerOver(ProviderCategory category)
    {
        var saved = new List<IAvatar>();
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(category));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => { saved.Add(a); return new OASISResult<IAvatar>(a) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => { saved.Add(a); return new OASISResult<IAvatar>(a) { IsSaved = true }; });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security = new SecuritySettings();
        var routing = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return (new AvatarManager(provider.Object, dna, routing), saved);
    }

    [Fact]
    public async Task ANonLocalStoreGetsNoPrivateKeysAndTheCallersAvatarKeepsThem()
    {
        var (manager, saved) = ManagerOver(ProviderCategory.StorageAndNetwork);
        var avatar = AvatarWithCredentials();
        var wallet = avatar.ProviderWallets[ProviderType.EOSIOOASIS][0];

        var result = await manager.SaveAvatarForProviderAsync(avatar, new OASISResult<IAvatar>(), SaveMode.FirstSaveAttempt, ProviderType.MongoDBOASIS);

        Assert.False(result.IsError, result.Message);
        var stored = Assert.Single(saved);
        Assert.NotSame(avatar, stored);
        Assert.Null(stored.ProviderWallets[ProviderType.EOSIOOASIS][0].PrivateKey);
        Assert.Equal("storageuser1", stored.ProviderWallets[ProviderType.EOSIOOASIS][0].WalletAddress);
        Assert.Equal(PasswordHash, stored.Password);
        Assert.Equal("refresh-token-value", stored.RefreshToken);
        Assert.Equal("wallet-private-key-value", wallet.PrivateKey);
        Assert.Same(wallet, avatar.ProviderWallets[ProviderType.EOSIOOASIS][0]);
    }

    [Theory]
    [InlineData(ProviderCategory.StorageLocal)]
    [InlineData(ProviderCategory.StorageLocalAndNetwork)]
    public async Task ALocalStoreIsGivenTheAvatarItselfWithItsKeys(ProviderCategory category)
    {
        var (manager, saved) = ManagerOver(category);
        var avatar = AvatarWithCredentials();

        var result = await manager.SaveAvatarForProviderAsync(avatar, new OASISResult<IAvatar>(), SaveMode.FirstSaveAttempt, ProviderType.MongoDBOASIS);

        Assert.False(result.IsError, result.Message);
        Assert.Same(avatar, Assert.Single(saved));
        Assert.Equal("wallet-private-key-value", avatar.ProviderWallets[ProviderType.EOSIOOASIS][0].PrivateKey);
    }
}
