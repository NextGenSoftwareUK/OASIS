using FluentAssertions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed partial class MongoSqliteRealProviderRoutingTests
{
    [Fact]
    public async Task SigningInOnARestartedHostLeavesTheMainStoreAccountAsItIs()
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != uri)
            throw new InvalidOperationException("Owned reusable Mongo runner required.");

        var folder = Directory.CreateTempSubdirectory("restarted-");
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var database = "hyperdrive_restarted_" + suffix;
        var client = new MongoClient(uri);
        var mongo = new MongoDBOASIS(uri, database);
        using var sqlite = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "copy.db")};Pooling=False");
        const string earlier = "Fixture-Login-9!";
        const string later = "Fixture-Login-10!";
        const string ip = "127.0.0.1";

        try
        {
            (await mongo.ActivateProviderAsync()).IsError.Should().BeFalse();
            (await sqlite.ActivateProviderAsync()).IsError.Should().BeFalse();
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = HyperDriveModes.V2,
                    StorageProviders = new() { ProviderMethodCallTimeOutSeconds = 3 },
                    Security = new() { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N") },
                    SubscriptionConfig = new() { PlanType = "Gold" }
                }
            };
            var providers = new[]
            {
                new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
                new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS)
            };
            var manager = new ProviderManager(null, dna)
            {
                IsAutoFailOverEnabled = true,
                IsAutoReplicationEnabled = true,
                IsAutoLoadBalanceEnabled = false
            };
            manager.RegisterProvider(mongo);
            manager.RegisterProvider(sqlite);
            manager.SetAndReplaceAutoFailOverListForProviders(providers).IsError.Should().BeFalse();
            manager.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(providers).IsError.Should().BeFalse();
            manager.SetAndReplaceAutoReplicationListForProviders(providers).IsError.Should().BeFalse();
            // A host that started while the main store was away is left on its own file.
            (await manager.SetAndActivateCurrentStorageProviderAsync(ProviderType.SQLLiteDBOASIS)).IsError.Should().BeFalse();

            var account = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = "restarted-" + suffix,
                Email = "restarted-" + suffix + "@example.invalid",
                IsActive = true,
                Verified = DateTime.UtcNow,
                Password = BCrypt.Net.BCrypt.HashPassword(earlier),
                AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard)
            };
            (await sqlite.SaveAvatarAsync(account)).IsError.Should().BeFalse();
            (await mongo.SaveAvatarAsync(account)).IsError.Should().BeFalse();
            var changed = (await mongo.LoadAvatarAsync(account.Id)).Result;
            changed.Password = BCrypt.Net.BCrypt.HashPassword(later);
            changed.AvatarType = new EnumValue<AvatarType>(AvatarType.User);
            (await mongo.SaveAvatarAsync(changed)).IsError.Should().BeFalse();
            var current = (await mongo.LoadAvatarAsync(account.Id)).Result;

            async Task MainStoreIsUnchanged()
            {
                var stored = (await mongo.LoadAvatarAsync(account.Id)).Result;
                stored.Password.Should().Be(current.Password);
                stored.AvatarType.Value.Should().Be(AvatarType.User);
            }

            var avatars = new AvatarManager(sqlite, dna, manager);
            // Which credentials this host accepts is unchanged: it may still answer from its own file.
            var login = await avatars.AuthenticateAsync(account.Username, earlier, ip);
            login.IsError.Should().BeFalse(login.Message);
            await MainStoreIsUnchanged();
            avatars.RefreshToken(login.Result.RefreshToken, ip).IsError.Should().BeFalse();
            await MainStoreIsUnchanged();
            (await avatars.CompleteSecondFactorAsync(account.Id, ip)).IsError.Should().BeFalse();
            await MainStoreIsUnchanged();
        }
        finally
        {
            await mongo.DeActivateProviderAsync();
            await sqlite.DeActivateProviderAsync();
            await client.DropDatabaseAsync(database);
            folder.Delete(true);
        }
    }
}
