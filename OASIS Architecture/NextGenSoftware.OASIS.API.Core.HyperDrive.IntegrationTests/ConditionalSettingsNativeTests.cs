using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed class ConditionalSettingsNativeTests
{
    [Fact]
    public async Task StaleCatalogueSettingsCannotOverwriteTheCommittedVersion()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-catalogue-settings-");
        try
        {
            var connection = $"Data Source={Path.Combine(directory.FullName, "catalogue.db")};Pooling=False";
            using var first = new SQLLiteDBOASIS(connection);
            using var second = new SQLLiteDBOASIS(connection);
            using var reader = new SQLLiteDBOASIS(connection);
            var delayedWriter = await OpenAsync(first);
            var currentWriter = await OpenAsync(second);
            var independentReader = await OpenAsync(reader);
            var avatarId = Guid.NewGuid();
            var account = await first.SaveAvatarAsync(new Avatar
            {
                Id = avatarId, Username = "catalogue-owner", Email = "catalogue-owner@example.invalid", IsActive = true
            });
            Assert.True(account.IsSaved && !account.IsError, account.Message);
            const string category = "web6-model-catalogue";

            OASISResult<Dictionary<string, object>> Publication(string version) => new()
            {
                Result = new() { ["activeVersion"] = version, ["version:" + version] = "payload:" + version }
            };

            var seeded = await currentWriter.SaveSettingsConditionallyAsync(avatarId, category, existing =>
            {
                Assert.Empty(existing);
                return Publication("bootstrap");
            });
            Assert.True(seeded.IsSaved && !seeded.IsError, seeded.Exception?.ToString() ?? seeded.Message);

            using var release = new ManualResetEventSlim();
            var observed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = Task.Run(() => delayedWriter.SaveSettingsConditionallyAsync(avatarId, category, existing =>
            {
                observed.SetResult(existing["activeVersion"].ToString()!);
                if (!release.Wait(TimeSpan.FromSeconds(30)))
                    throw new TimeoutException("The competing write was not released.");
                return Publication("stale");
            }));
            try
            {
                Assert.Equal("bootstrap", await observed.Task.WaitAsync(TimeSpan.FromSeconds(15)));
                var winner = await currentWriter.SaveSettingsConditionallyAsync(avatarId, category, existing =>
                {
                    Assert.Equal("bootstrap", existing["activeVersion"].ToString());
                    return Publication("winner");
                });
                Assert.True(winner.IsSaved && !winner.IsError, winner.Exception?.ToString() ?? winner.Message);
            }
            finally
            {
                release.Set();
                await pending;
            }

            var loser = await pending;
            Assert.True(loser.IsError);
            Assert.False(loser.IsSaved);
            var settings = await independentReader.ReadAllSettingsAsync(avatarId, category);
            Assert.False(settings.IsError, settings.Message);
            Assert.Equal("winner", settings.Result["activeVersion"].ToString());
            Assert.Equal("payload:bootstrap", settings.Result["version:bootstrap"].ToString());
            Assert.Equal("payload:winner", settings.Result["version:winner"].ToString());
            Assert.DoesNotContain("version:stale", settings.Result.Keys);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HistoricalCatalogueVersionRemainsReadableFromTheNativeAuthority()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-catalogue-history-");
        try
        {
            var connection = $"Data Source={Path.Combine(directory.FullName, "history.db")};Pooling=False";
            using var writerStorage = new SQLLiteDBOASIS(connection);
            using var readerStorage = new SQLLiteDBOASIS(connection);
            var writer = await OpenAsync(writerStorage);
            var reader = await OpenAsync(readerStorage);
            var avatarId = Guid.NewGuid();
            var account = await writerStorage.SaveAvatarAsync(new Avatar
            {
                Id = avatarId, Username = "catalogue-history-owner",
                Email = "catalogue-history-owner@example.invalid", IsActive = true
            });
            Assert.True(account.IsSaved && !account.IsError, account.Message);
            const string category = "web6-model-catalogue";

            var absent = await reader.ReadAllSettingsFromWriteAuthorityAsync(avatarId, category);
            Assert.False(absent.IsError || absent.IsWarning, absent.Message);
            Assert.Empty(absent.Result);

            foreach (var version in new[] { "recorded", "successor" })
            {
                var saved = await writer.SaveSettingsConditionallyAsync(avatarId, category, existing =>
                    new OASISResult<Dictionary<string, object>>
                    {
                        Result = new() { ["activeVersion"] = version, ["version:" + version] = "payload:" + version }
                    });
                Assert.True(saved.IsSaved && !saved.IsError, saved.Exception?.ToString() ?? saved.Message);
            }

            var durable = await reader.ReadAllSettingsFromWriteAuthorityAsync(avatarId, category);
            Assert.False(durable.IsError || durable.IsWarning, durable.Message);
            Assert.Equal("successor", durable.Result["activeVersion"].ToString());
            Assert.Equal("payload:recorded", durable.Result["version:recorded"].ToString());
            Assert.Equal("payload:successor", durable.Result["version:successor"].ToString());
            Assert.DoesNotContain("version:missing", durable.Result.Keys);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<HolonManager> OpenAsync(SQLLiteDBOASIS provider)
    {
        var activation = await provider.ActivateProviderAsync();
        Assert.False(activation.IsError, activation.Message);
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() }
        };
        var providers = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
        };
        providers.RegisterProvider(provider);
        var selected = providers.SetAndActivateCurrentStorageProvider(provider);
        Assert.False(selected.IsError, selected.Message);
        return new HolonManager(provider, dna, providers);
    }
}
