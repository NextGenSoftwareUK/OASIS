using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

[Collection("COSMIC hosted global state")]
public sealed class MapVisitStorageTests
{
    [Fact]
    public async Task NativeMapVisitSurvivesNewManagersAndKeepsAvatarHistoryPrivate()
    {
        // A private temporary SQLite store: the visit and its competition scores never leave it.
        var folder = Directory.CreateTempSubdirectory("oasis-map-visits-");
        try
        {
            var connection = $"Data Source={Path.Combine(folder.FullName, "visits.db")};Pooling=False";
            var avatar = Guid.NewGuid();
            var otherAvatar = Guid.NewGuid();
            var location = Guid.NewGuid();
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = HyperDriveModes.V2,
                    StorageProviders = new StorageProviderSettings(),
                    Security = new SecuritySettings { SecretKey = "map-storage-test-secret-key-0123456789", RecordIdKey = "map-storage-record-id-key-0123456789" }
                }
            };

            // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
            NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
            using (var writer = new SQLLiteDBOASIS(connection))
            {
                try
                {
                    var activation = await writer.ActivateProviderAsync();
                    Assert.False(activation.IsError, activation.Message);
                    var manager = ForAvatar(writer, avatar, dna);
                    var seeded = await manager.SaveLocationAsync(new MapLocation { Id = location, Name = "Harbour", Latitude = 50.1, Longitude = -5.5, Type = LocationType.Social, IsActive = true });
                    Assert.False(seeded.IsError, seeded.Message);
                    var empty = await manager.GetMapStatsAsync(avatar);
                    Assert.False(empty.IsError, empty.Message);
                    Assert.Equal(0, Assert.IsType<int>(empty.Result["totalVisits"]));

                    var visit = await manager.VisitLocationAsync(avatar, location, "Exploration");
                    Assert.False(visit.IsError, visit.Message);
                    Assert.True(visit.Result);
                    // Repeat visits the same day raise the count on the one row; they add no rows.
                    for (var repeat = 0; repeat < 2; repeat++)
                    {
                        var again = await manager.VisitLocationAsync(avatar, location);
                        Assert.False(again.IsError, again.Message);
                    }
                }
                finally
                {
                    UnregisterOwnedProvider(writer);
                }
            }

            using var reader = new SQLLiteDBOASIS(connection);
            try
            {
                var readActivation = await reader.ActivateProviderAsync();
                Assert.False(readActivation.IsError, readActivation.Message);
                var reopened = ForAvatar(reader, avatar, dna);
                var history = await reopened.GetVisitHistoryAsync(avatar);
                Assert.False(history.IsError, history.Message);
                var stored = Assert.Single(history.Result);
                Assert.Equal(location, stored.LocationId);
                Assert.Equal(avatar, stored.AvatarId);
                Assert.Equal("Exploration", stored.Purpose);
                Assert.Equal(3, stored.Count);
                Assert.NotEqual(default(DateTime), stored.VisitedAt);

                var stats = await reopened.GetMapStatsAsync(avatar);
                Assert.False(stats.IsError, stats.Message);
                Assert.Equal(3, Assert.IsType<int>(stats.Result["totalVisits"]));
                var unrelated = await ForAvatar(reader, otherAvatar, dna).GetVisitHistoryAsync(otherAvatar);
                Assert.False(unrelated.IsError, unrelated.Message);
                Assert.Empty(unrelated.Result);
            }
            finally
            {
                UnregisterOwnedProvider(reader);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void UnregisterOwnedProvider(SQLLiteDBOASIS provider)
    {
        var shared = ProviderManager.Instance;
        if (ReferenceEquals(shared.GetStorageProvider(ProviderType.SQLLiteDBOASIS), provider))
            shared.UnRegisterProvider(provider);
    }

    private static MapManager ForAvatar(SQLLiteDBOASIS provider, Guid avatar, OASISDNA dna)
    {
        var providers = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider);
        return new MapManager(provider, avatar, dna) { Data = new HolonManager(provider, dna, providers), CatalogueWriterCheck = _ => Task.FromResult(true) };
    }
}
