using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed class SqlitePlaceVisitAttributionTests
{
    [Fact]
    public async Task SharedPlaceVisitsPersistAppAttributionAndAwardKarmaOnce()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-place-visits-");
        try
        {
            using var provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(directory.FullName, "visits.db")};Pooling=False");
            var activation = await provider.ActivateProviderAsync();
            Assert.False(activation.IsError, activation.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                    Security = new SecuritySettings { RecordIdKey = "place-visit-record-id-key-0123456789" } } };
            var providers = new ProviderManager(provider, dna)
                { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            providers.RegisterProvider(provider);
            // The managers register it in the process-wide list; a later test registers its own SQLite provider.
            using var registration = new ProcessRegistration(provider);
            var selected = providers.SetAndActivateCurrentStorageProvider(provider);
            Assert.False(selected.IsError, selected.Message);

            var avatarId = Guid.NewGuid();
            const string username = "sqlite-place-visitor";
            const string email = "sqlite-place-visitor@example.invalid";
            var account = await provider.SaveAvatarAsync(new Avatar { Id = avatarId, Username = username, Email = email, IsActive = true });
            Assert.True(account.IsSaved && !account.IsError, account.Message);
            var profile = await provider.SaveAvatarDetailAsync(new AvatarDetail { Id = avatarId, Username = username, Email = email, IsActive = true });
            Assert.True(profile.IsSaved && !profile.IsError, profile.Message);

            PlaceVisitRecord Place(string app) => new()
            {
                PlaceId = "osm:node:123", Name = "SQLite Venue", Category = "Yoga", Latitude = 21, Longitude = -86, OApp = app
            };
            var manager = new KarmaManager(provider, dna, providers);
            var firstId = Guid.NewGuid();
            var first = await manager.ObservePlaceVisitAsync(avatarId, Place("Our World"), true, firstId);
            Assert.False(first.IsError || first.IsWarning, first.Message);
            Assert.True(first.Result.FirstVisit);
            Assert.Equal(100, first.Result.Karma);

            var collision = await manager.ObservePlaceVisitAsync(avatarId, Place("OPORTAL"), true, firstId);
            Assert.True(collision.IsError);
            Assert.Contains("another place or source app", collision.Message);
            var stillInside = await manager.ObservePlaceVisitAsync(avatarId, Place("OPORTAL"), true, Guid.NewGuid());
            Assert.False(stillInside.IsError, stillInside.Message);
            Assert.Null(stillInside.Result);
            var departure = await manager.ObservePlaceVisitAsync(avatarId, Place("OPORTAL"), false, Guid.NewGuid());
            Assert.False(departure.IsError, departure.Message);

            var returnId = Guid.NewGuid();
            var returned = await manager.ObservePlaceVisitAsync(avatarId, Place("OPORTAL"), true, returnId);
            Assert.False(returned.IsError || returned.IsWarning, returned.Message);
            Assert.False(returned.Result.FirstVisit);
            Assert.Equal(50, returned.Result.Karma);

            var fresh = new KarmaManager(provider, dna, providers);
            var replay = await fresh.ObservePlaceVisitAsync(avatarId, Place("OPORTAL"), true, returnId);
            Assert.False(replay.IsError || replay.IsWarning, replay.Message);
            Assert.Equal(returnId, replay.Result.Id);
            var visits = await fresh.GetPlaceVisitsAsync(avatarId);
            Assert.False(visits.IsError, visits.Message);
            Assert.Equal(new[] { "OPORTAL", "Our World" }, visits.Result.Select(visit => visit.OApp).OrderBy(app => app, StringComparer.Ordinal));
            var active = await fresh.GetActivePlaceVisitsAsync(avatarId);
            Assert.False(active.IsError, active.Message);
            Assert.Equal(returnId, Assert.Single(active.Result).Id);
            var balance = await fresh.GetKarmaAsync(avatarId);
            Assert.False(balance.IsError, balance.Message);
            Assert.Equal(150L, balance.Result);
            var transactions = await fresh.GetKarmaHistoryAsync(avatarId);
            Assert.False(transactions.IsError, transactions.Message);
            Assert.Equal(2, transactions.Result.Count);
            Assert.StartsWith("Our World | First visit |", Assert.Single(transactions.Result, entry => entry.Id == firstId).Description);
            Assert.StartsWith("OPORTAL | Return visit |", Assert.Single(transactions.Result, entry => entry.Id == returnId).Description);
            var persistedProfile = await provider.LoadAvatarDetailAsync(avatarId);
            Assert.False(persistedProfile.IsError, persistedProfile.Message);
            Assert.Equal(150L, persistedProfile.Result.Karma);
            Assert.Equal(2, persistedProfile.Result.KarmaAkashicRecords.Count);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class ProcessRegistration(SQLLiteDBOASIS provider) : IDisposable
    {
        public void Dispose() => ProviderManager.Instance.UnRegisterProvider(provider);
    }
}
