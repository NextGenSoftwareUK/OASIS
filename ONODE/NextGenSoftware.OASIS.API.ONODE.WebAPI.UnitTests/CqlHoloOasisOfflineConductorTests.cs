using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers;
using BootLoader = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

[Collection("COSMIC hosted global state")]
public sealed class CqlHoloOasisOfflineConductorTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{}}}}""", true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"Offline"}}}}""", true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"Public"}}}}""", false)]
    public void HostedConductorIsOfflineUnlessTheDnaSaysPublic(string? dna, bool offline) =>
        Assert.Equal(offline, HoloOasisDevelopmentConductor.IsOffline(dna));

    [Fact]
    public void RefusesAnUnknownNetworkSetting() => Assert.Throws<InvalidOperationException>(() =>
        HoloOasisDevelopmentConductor.IsOffline("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"offline?"}}}}"""));

    [Fact]
    public void OnlyTheOfflineConfigurationAllowsAPlainTextRelay()
    {
        var offline = HoloOasisDevelopmentConductor.ConductorConfiguration("http://127.0.0.1:1", "http://127.0.0.1:1", offline: true);
        Assert.Contains("  relay_url: http://127.0.0.1:1", offline);
        Assert.Contains("relayAllowPlainText: true", offline);
        Assert.DoesNotContain("relayAllowPlainText",
            HoloOasisDevelopmentConductor.ConductorConfiguration("https://a", "https://b", offline: false));
    }

    // Real conductor and relay. The workflow runs this again with no route off the machine and records every packet that tries to leave.
    [HoloOasisLinuxConductorFact]
    public async Task OfflineConductorSavesLoadsRecoversFromKillsAndStopsWhenIdle()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe",
            ["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841",
            ["CQL_HOLOOASIS_LOCAL_DEMO:Enabled"] = "true",
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(
                new Dictionary<string, Guid[]> { [nameof(ProviderType.HoloOASIS)] = ids })
        }).Build();
        var conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration);
        var now = DateTime.UtcNow;
        var log = new List<string>();
        using var onDemand = new HoloOasisOnDemand(token => conductor.StartAndProvisionAsync(configuration, token),
            conductor.StopAsync, TimeSpan.FromMinutes(10), () => now, log.Add, () => conductor.IsAlive);
        try
        {
            await UseAsync();
            foreach (var kill in new Action[] { () => Kill("holochain"), () => Kill(conductor.RelayProcessId!.Value) })
            {
                await onDemand.AcquireAsync(default);       // in use when its process dies
                kill();
                for (var i = 0; i < 100 && conductor.IsAlive; i++) await Task.Delay(100);
                Assert.False(conductor.IsAlive);
                onDemand.Release();
                await UseAsync();
            }
            Assert.Equal(2, log.Count(line => line.StartsWith("SIDECAR crash")));

            now = now.AddMinutes(11);
            await onDemand.SweepAsync();
            Assert.Contains(log, line => line.Contains("reason=idle"));
            Assert.False(conductor.IsAlive);
            Assert.Empty(Process.GetProcessesByName("holochain"));
            Assert.Null(conductor.RelayProcessId);
            await UseAsync();       // wakes again after the idle stop
        }
        finally
        {
            await conductor.StopAsync();
        }

        // Provisioning saves the three records, and a second pass loads them back and checks them.
        async Task UseAsync()
        {
            await onDemand.AcquireAsync(default);
            try
            {
                Assert.NotNull(conductor.RelayProcessId);
                Assert.NotEmpty(await conductor.ProvisionAsync(configuration, default));
                using var relay = Process.GetProcessById(conductor.RelayProcessId!.Value);
                Console.WriteLine($"[offline conductor] relay resident memory {relay.WorkingSet64 / 1048576} MB");
            }
            finally { onDemand.Release(); }
        }
    }

    // Real conductor: what is saved through HoloOASIS is still there after an idle stop, a wake and a restart of the host.
    [HoloOasisLinuxConductorFact]
    public async Task KeepsASavedRecordAcrossIdleStopWakeAndRestart()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe",
            ["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841",
            ["CQL_HOLOOASIS_LOCAL_DEMO:Enabled"] = "true",
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(
                new Dictionary<string, Guid[]> { [nameof(ProviderType.HoloOASIS)] = ids })
        }).Build();
        // Start from nothing, whatever an earlier test left.
        if (Directory.Exists(HoloOasisDevelopmentConductor.ConductorDataDirectory))
            HoloOasisDevelopmentConductor.RemoveTeachingDirectory(HoloOasisDevelopmentConductor.ConductorDataDirectory);
        var record = new Holon { Id = Guid.NewGuid(), Name = "Kept across restarts" };
        var conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration);
        // Built directly: booting OASIS can happen only once in a test process, and other tests here need that boot.
        var provider = new CanonicalHoloOasis("ws://127.0.0.1:65464",
            CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464")), useLocalNode: true, useHoloNetwork: false);
        var now = DateTime.UtcNow;
        using var onDemand = new HoloOasisOnDemand(token => conductor.StartAndProvisionAsync(configuration, token),
            async () =>
            {
                if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
                await conductor.StopAsync();
            }, TimeSpan.FromMinutes(10), () => now, isAlive: () => conductor.IsAlive);
        try
        {
            await onDemand.AcquireAsync(default);
            Assert.False(HoloOasisDevelopmentConductor.StateHoldsData);     // the teaching records alone leave it disposable
            await ActivateAsync();
            // A teaching record cannot be saved over: the next start would refuse the changed one.
            var overwrite = await provider.SaveHolonAsync(new Holon { Id = ids[0], Name = "Changed", IsPublic = true }, saveChildren: false);
            Assert.True(overwrite.IsError);
            // Two first saves at once both succeed.
            var both = await Task.WhenAll(provider.SaveHolonAsync(record, saveChildren: false),
                provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "Saved at the same time" }, saveChildren: false));
            Assert.All(both, result => Assert.False(result.IsError, result.Message));
            await TimeSavesAsync();
            await GivesUpWhenTheTurnNeverComesAsync();
            await TimeABatchAsync();
            await StoresTheSameWithEitherSettingAsync();
            await SealsReplicatedRecordsAsync();
            await SealsAccountsAsync();
            await SealsHolonsAsync();
            await StillReadsAfterAKeyChangeAsync();
            await AcceptsOnlyTrustedAgentsAsync();
            await SavesWithoutOrmReflectionAsync();
            Assert.True(HoloOasisDevelopmentConductor.StateHoldsData);
            onDemand.Release();

            now = now.AddMinutes(11);
            await onDemand.SweepAsync();
            Assert.False(conductor.IsAlive);
            await onDemand.AcquireAsync(default);       // wake
            await LoadAsync();
            onDemand.Release();

            await provider.DeActivateProviderAsync();       // the host restarts
            await conductor.StopAsync();
            conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration);
            await conductor.StartAndProvisionAsync(configuration, default);
            await LoadAsync();
        }
        finally
        {
            if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
            await conductor.StopAsync();
            // Leave nothing for the tests that expect a disposable conductor.
            if (Directory.Exists(HoloOasisDevelopmentConductor.ConductorDataDirectory))
                HoloOasisDevelopmentConductor.RemoveTeachingDirectory(HoloOasisDevelopmentConductor.ConductorDataDirectory);
        }

        // What a save costs with writes one at a time: alone, then 50 asked for at once.
        async Task TimeSavesAsync()
        {
            async Task<double> SaveOne()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var result = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "Timed save" }, saveChildren: false);
                Assert.False(result.IsError, result.Message);
                return clock.Elapsed.TotalMilliseconds;
            }
            var alone = new List<double>();
            for (var index = 0; index < 20; index++) alone.Add(await SaveOne());
            alone.Sort();
            var all = System.Diagnostics.Stopwatch.StartNew();
            var together = (await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => SaveOne()))).Order().ToArray();
            Console.WriteLine($"[save timing] alone: median {alone[10]:F0} ms, slowest {alone[^1]:F0} ms; 50 at once: all done in {all.Elapsed.TotalMilliseconds:F0} ms, " +
                $"median wait {together[25]:F0} ms, slowest {together[^1]:F0} ms");
        }

        // Another write holds the turn: all five write paths give up with the reason, and the next write then works.
        async Task GivesUpWhenTheTurnNeverComesAsync()
        {
            var repository = new GenericRepository(provider.HoloNETClientAppAgent, useReflection: true);
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Waits for its turn" };
            var id = Guid.NewGuid().ToString("D");
            var wait = CanonicalHoloOasis.SourceChainWait;
            await CanonicalHoloOasis.SourceChain.WaitAsync();
            try
            {
                CanonicalHoloOasis.SourceChainWait = TimeSpan.FromMilliseconds(200);
                var messages = new[]
                {
                    (await repository.SaveAsync<IHolon>(HcObjectTypeEnum.Holon, holon)).Message,
                    repository.Save<IHolon>(HcObjectTypeEnum.Holon, holon).Message,
                    (await repository.DeleteAsync(HcObjectTypeEnum.Holon, "id", id)).Message,
                    repository.Delete(HcObjectTypeEnum.Holon, "id", id).Message,
                    (await provider.ApplyReplicatedMutationAsync(new HostedSyncFanOutItem
                    {
                        OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(), EntityType = "Holon",
                        Kind = SyncOperationKind.Delete, VersionId = Guid.NewGuid(), PayloadJson = "{}"
                    }, default)).Message
                };
                Assert.All(messages, message => Assert.Contains("earlier writes were still running", message));
            }
            finally
            {
                CanonicalHoloOasis.SourceChainWait = wait;
                CanonicalHoloOasis.SourceChain.Release();
            }
            var next = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.False(next.IsError, next.Message);
        }

        // Fifty new holons in one zome call, to compare with the fifty single saves above. A measurement only.
        async Task TimeABatchAsync()
        {
            var batch = Enumerable.Range(0, 50)
                .Select(_ => (object)new { id = Guid.NewGuid().ToString(), name = "Batch save", description = "", is_active = true, version = 1 }).ToArray();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var response = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "save_all_holons", batch);
            Console.WriteLine($"[save timing] 50 in one save_all_holons call: {clock.Elapsed.TotalMilliseconds:F0} ms");
            Assert.False(response.IsError, response.Message);
        }

        // HoloNETORMUseReflection false is the DNA default: single and batch saves work that way too, and what they store loads.
        async Task SavesWithoutOrmReflectionAsync()
        {
            await RoundTripAsync("with ORM reflection");
            var reflecting = provider;
            await reflecting.DeActivateProviderAsync();
            provider = new CanonicalHoloOasis("ws://127.0.0.1:65464",
                CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464")), useLocalNode: true, useHoloNetwork: false,
                useHoloNETORMReflection: false);
            try
            {
                await ActivateAsync();
                await RoundTripAsync("without ORM reflection");
                var single = new Holon { Id = Guid.NewGuid(), Name = "Saved without reflection" };
                var saved = await provider.SaveHolonAsync(single, saveChildren: false);
                Assert.False(saved.IsError, saved.Message);
                var batch = new IHolon[] { new Holon { Id = Guid.NewGuid(), Name = "Batch one" }, new Holon { Id = Guid.NewGuid(), Name = "Batch two" } };
                var savedBatch = await provider.SaveHolonsAsync(batch, saveChildren: false);
                Assert.False(savedBatch.IsError, savedBatch.Message);
                foreach (var holon in batch.Append(single))
                {
                    var loaded = await provider.LoadHolonAsync(holon.Id);
                    Assert.False(loaded.IsError, loaded.Message);
                    Assert.Equal(holon.Name, loaded.Result?.Name);
                }
            }
            finally
            {
                if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
                provider = reflecting;
                await ActivateAsync();
            }
        }

        // A holon with every kind of field filled, the audit fields included: save, load, update, delete.
        async Task RoundTripAsync(string how)
        {
            var who = Guid.NewGuid();
            var holon = new Holon
            {
                Id = Guid.NewGuid(), Name = "Every field", Description = "A description", HolonType = HolonType.Holon,
                CreatedByAvatarId = who, CreatedDate = DateTime.UtcNow, ModifiedByAvatarId = who, ModifiedDate = DateTime.UtcNow,
                ParentHolonId = Guid.NewGuid(), ParentStarId = Guid.NewGuid(), ParentGrandSuperStarId = Guid.NewGuid(),
                ParentGreatGrandSuperStarId = Guid.NewGuid(), PreviousVersionId = Guid.NewGuid(), VersionId = Guid.NewGuid(),
                Version = 1, IsActive = true, IsPublic = true,
                MetaData = new Dictionary<string, object> { ["text"] = "value", ["number"] = 7 },
                ProviderUniqueStorageKey = new Dictionary<ProviderType, string> { [ProviderType.MongoDBOASIS] = "key" },
                ProviderMetaData = new Dictionary<ProviderType, Dictionary<string, string>> { [ProviderType.MongoDBOASIS] = new() { ["a"] = "b" } }
            };
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.False(saved.IsError, $"save {how}: {saved.Message}");
            var loaded = await provider.LoadHolonAsync(holon.Id);
            Assert.False(loaded.IsError, $"load {how}: {loaded.Message}");
            Assert.Equal("Every field", loaded.Result?.Name);
            Assert.Equal("A description", loaded.Result.Description);
            loaded.Result.Name = "Updated";
            var updated = await provider.SaveHolonAsync(loaded.Result, saveChildren: false);
            Assert.False(updated.IsError, $"update {how}: {updated.Message}");
            var reloaded = await provider.LoadHolonAsync(holon.Id);
            Assert.False(reloaded.IsError, $"load after update {how}: {reloaded.Message}");
            Assert.Equal("Updated", reloaded.Result?.Name);
            var deleted = await provider.DeleteHolonAsync(holon.Id);
            Assert.False(deleted.IsError, $"delete {how}: {deleted.Message}");
            var gone = await provider.LoadHolonAsync(holon.Id);
            Assert.True(gone.IsError || gone.Result == null, $"still loads after delete {how}");
        }

        // Holons, avatars and avatar details saved with the setting off and on, each then loaded both ways: every field of the two
        // loads must match, and the parent ids, dates and dictionaries must be what was saved. All differences are reported.
        async Task StoresTheSameWithEitherSettingAsync()
        {
            var original = provider;
            var written = new Dictionary<string, object>();
            var loads = new Dictionary<bool, Dictionary<string, Dictionary<string, string>>>();
            var wrong = new List<string>();
            var when = new DateTime(2026, 12, 1, 10, 20, 30, DateTimeKind.Utc);

            async Task UseAsync(bool reflection)
            {
                if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
                provider = new CanonicalHoloOasis("ws://127.0.0.1:65464",
                    CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464")), useLocalNode: true, useHoloNetwork: false,
                    useHoloNETORMReflection: reflection);
                await ActivateAsync();
            }

            void Fill(IHolonBase record)
            {
                record.Id = Guid.NewGuid(); record.Name = "Either way"; record.Description = "Both settings";
                record.CreatedByAvatarId = Guid.NewGuid(); record.CreatedDate = when; record.ModifiedByAvatarId = Guid.NewGuid();
                record.ModifiedDate = when.AddDays(1); record.Version = 1; record.VersionId = Guid.NewGuid(); record.PreviousVersionId = Guid.NewGuid();
                record.MetaData = new Dictionary<string, object> { ["text"] = "value", ["number"] = 7 };
                record.ProviderUniqueStorageKey = new Dictionary<ProviderType, string> { [ProviderType.MongoDBOASIS] = "key" };
                record.ProviderMetaData = new Dictionary<ProviderType, Dictionary<string, string>> { [ProviderType.MongoDBOASIS] = new() { ["a"] = "b" } };
            }

            try
            {
                foreach (var writer in new[] { false, true })
                {
                    await UseAsync(writer);
                    var holon = new Holon { HolonType = HolonType.Holon, ParentHolonId = Guid.NewGuid(), ParentStarId = Guid.NewGuid(),
                        ParentPlanetId = Guid.NewGuid(), ParentGrandSuperStarId = Guid.NewGuid(), ParentGreatGrandSuperStarId = Guid.NewGuid(), IsPublic = true };
                    Fill(holon);
                    var avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Username = $"either-{writer}", Email = $"either-{writer}@example.test", FirstName = "Ada", LastName = "Lovelace", Title = "Countess" };
                    Fill(avatar);
                    var detail = new NextGenSoftware.OASIS.API.Core.Holons.AvatarDetail { Username = $"detail-{writer}", Email = $"detail-{writer}@example.test", Address = "1 Street", Country = "UK" };
                    Fill(detail);
                    var savedHolon = await provider.SaveHolonAsync(holon, saveChildren: false);
                    if (savedHolon.IsError) wrong.Add($"save holon, reflection {writer}: {savedHolon.Message}"); else written[$"holon {writer}"] = holon;
                    var savedAvatar = await provider.SaveAvatarAsync(avatar);
                    if (savedAvatar.IsError) wrong.Add($"save avatar, reflection {writer}: {savedAvatar.Message}"); else written[$"avatar {writer}"] = avatar;
                    var savedDetail = await provider.SaveAvatarDetailAsync(detail);
                    if (savedDetail.IsError) wrong.Add($"save avatar detail, reflection {writer}: {savedDetail.Message}"); else written[$"detail {writer}"] = detail;
                }

                foreach (var reader in new[] { false, true })
                {
                    await UseAsync(reader);
                    loads[reader] = new();
                    foreach (var (what, record) in written)
                    {
                        var id = ((IHolonBase)record).Id;
                        object loaded = null; string error = null;
                        if (record is NextGenSoftware.OASIS.API.Core.Holons.Avatar) { var r = await provider.LoadAvatarAsync(id); loaded = r.Result; error = r.IsError ? r.Message : null; }
                        else if (record is NextGenSoftware.OASIS.API.Core.Holons.AvatarDetail) { var r = await provider.LoadAvatarDetailAsync(id); loaded = r.Result; error = r.IsError ? r.Message : null; }
                        else { var r = await provider.LoadHolonAsync(id); loaded = r.Result; error = r.IsError ? r.Message : null; }
                        if (error != null || loaded == null) { wrong.Add($"load {what}, reflection {reader}: {error ?? "nothing"}"); continue; }
                        loads[reader][what] = Fields(loaded);
                        var expected = Fields(record);
                        foreach (var name in expected.Keys.Where(n => n.StartsWith("Parent") && n.EndsWith("Id") || n is "Name" or "Description" or "CreatedDate"
                                     or "ModifiedDate" or "CreatedByAvatarId" or "MetaData" or "ProviderMetaData" or "Username" or "Email"))
                            if (loads[reader][what].GetValueOrDefault(name) != expected[name])
                                wrong.Add($"{what} read with reflection {reader}: {name} saved {expected[name]}, loaded {loads[reader][what].GetValueOrDefault(name)}");
                    }
                }

                foreach (var (what, off) in loads[false])
                    if (loads[true].TryGetValue(what, out var on))
                        foreach (var name in off.Keys.Where(name => on.GetValueOrDefault(name) != off[name]))
                            wrong.Add($"{what}: {name} loads as {off[name]} with reflection off and {on.GetValueOrDefault(name)} with it on");
            }
            finally
            {
                if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
                provider = original;
                await ActivateAsync();
            }

            Assert.True(wrong.Count == 0, "Settings differ:\n" + string.Join("\n", wrong));

            static Dictionary<string, string> Fields(object record)
            {
                var fields = new Dictionary<string, string>();
                foreach (var property in record.GetType().GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
                {
                    try { fields[property.Name] = System.Text.Json.JsonSerializer.Serialize(property.GetValue(record), property.PropertyType); }
                    catch (Exception ex) { fields[property.Name] = "unreadable: " + ex.GetType().Name; }
                }
                return fields;
            }
        }

        // An account is found by id, username and email, only under its current name, and only from an entry sealed for that place.
        async Task SealsAccountsAsync()
        {
            var name = $"Sealed-{Guid.NewGuid():N}";
            var avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), Username = name, Email = name + "@example.test",
                FirstName = "Ada-sealed", Password = "synthetic-hash", JwtToken = "synthetic-session" };
            var saved = await provider.SaveAvatarAsync(avatar);
            Assert.True(saved.IsSaved, saved.Message);

            async Task<NextGenSoftware.Holochain.HoloNET.Client.Record> RawAsync(string function, object value)
            {
                var response = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", function, paramsObject: value);
                Assert.False(response.IsError, response.Message);
                return Assert.Single(response.Records);
            }

            var raw = await RawAsync("get_avatar_by_id", avatar.Id.ToString("D"));
            Assert.Equal(provider.HoloNETClientAppAgent.HoloNETDNA.AgentPubKey, raw.Author);
            var text = System.Text.Encoding.UTF8.GetString(raw.Bytes);
            foreach (var plain in new[] { name, "Ada-sealed", "synthetic" }) Assert.DoesNotContain(plain, text, StringComparison.OrdinalIgnoreCase);

            foreach (var load in new[]
            {
                await provider.LoadAvatarAsync(avatar.Id), provider.LoadAvatar(avatar.Id),
                await provider.LoadAvatarByUsernameAsync(" " + name.ToUpperInvariant()), await provider.LoadAvatarByEmailAsync(avatar.Email),
                await provider.LoadAvatarByProviderKeyAsync(saved.Result.ProviderUniqueStorageKey[ProviderType.HoloOASIS])
            })
            {
                Assert.False(load.IsError, load.Message);
                Assert.Equal(avatar.Id, load.Result.Id);
                Assert.Equal("synthetic-hash", load.Result.Password);
                Assert.Null(load.Result.JwtToken);
            }

            avatar.Username = name + "-new";
            avatar.Password = "synthetic-hash-2";
            Assert.True((await provider.SaveAvatarAsync(avatar)).IsSaved);
            Assert.Equal(NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound, (await provider.LoadAvatarByUsernameAsync(name)).ErrorCode);
            Assert.Equal("synthetic-hash-2", (await provider.LoadAvatarByUsernameAsync(avatar.Username)).Result.Password);
            Assert.Equal("synthetic-hash-2", (await provider.LoadAvatarByEmailAsync(avatar.Email)).Result.Password);

            // An unsealed account, and a sealed account offered as an avatar detail or under another id, are refused.
            var unsealed = Guid.NewGuid().ToString("D");
            await RawAsync("create_entry_avatar", new { id = unsealed, username = "unsealed", email = "", password_hash = "x" });
            var moved = Guid.NewGuid().ToString("D");
            var sealedRecord = raw.EntryKeyValuePairs["sealed_record"];
            await RawAsync("create_entry_avatar", new { id = moved, username = "moved", email = "", sealed_record = sealedRecord });
            await RawAsync("create_entry_avatar_detail", new { id = avatar.Id.ToString("D"), username = "moved", email = "", sealed_record = sealedRecord });
            var refusals = new[] { (await provider.LoadAvatarAsync(Guid.Parse(unsealed))).ErrorCode, (await provider.LoadAvatarAsync(Guid.Parse(moved))).ErrorCode,
                (await provider.LoadAvatarDetailAsync(avatar.Id)).ErrorCode };
            Assert.All(refusals, code => Assert.Equal("HOLO_ACCOUNT_REFUSED", code));

            var deleted = await provider.DeleteAvatarByUsernameAsync(avatar.Username, softDelete: false);
            Assert.True(deleted.IsDeleted, deleted.Message);
            Assert.Null((await provider.LoadAvatarAsync(avatar.Id)).Result);
        }

        // Everything not public, and system records whatever they are marked, is stored sealed and still found every way holons are.
        async Task SealsHolonsAsync()
        {
            async Task<string> RawAsync(string function, object value)
            {
                var response = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", function, paramsObject: value);
                Assert.False(response.IsError, response.Message);
                return System.Text.Encoding.UTF8.GetString(Assert.Single(response.Records).Bytes);
            }
            static void Same(Guid id, NextGenSoftware.OASIS.Common.OASISResult<IEnumerable<IHolon>> found)
            {
                Assert.False(found.IsError, found.Message);
                Assert.Equal(id, Assert.Single(found.Result).Id);
            }

            var parent = new Holon { Id = Guid.NewGuid(), Name = "Readable parent", IsPublic = true };
            var child = new Holon { Id = Guid.NewGuid(), Name = "hidden-child", ParentHolonId = parent.Id, CreatedByAvatarId = Guid.NewGuid(),
                MetaData = new Dictionary<string, object> { ["hidden-key"] = "hidden-value" } };
            var system = new Holon { Id = Guid.NewGuid(), Name = "hidden-system", IsPublic = true, MetaData = new Dictionary<string, object> { ["HerzId"] = "hidden-herz" } };
            parent.Children = new List<IHolon> { child };
            var saved = await provider.SaveHolonAsync(parent);
            Assert.True(saved.IsSaved && saved.SavedCount == 2, saved.Message);
            Assert.True((await provider.SaveHolonAsync(system, saveChildren: false)).IsSaved);

            Assert.Contains("Readable parent", await RawAsync("get_holon_by_id", parent.Id.ToString("D")));
            foreach (var id in new[] { parent.Id, child.Id, system.Id })
                Assert.DoesNotContain("hidden", await RawAsync("get_holon_by_id", id.ToString("D")));
            Assert.DoesNotContain(parent.Id.ToString("D"), await RawAsync("get_holon_by_id", child.Id.ToString("D")));

            Assert.Equal("hidden-system", (await provider.LoadHolonAsync(system.Id)).Result?.Name);
            var key = child.ProviderUniqueStorageKey[ProviderType.HoloOASIS];
            Assert.Equal("hidden-child", (await provider.LoadHolonAsync(key)).Result?.Name);
            Same(child.Id, await provider.LoadHolonsForParentAsync(parent.Id));
            Same(child.Id, await provider.LoadHolonsForParentAsync(parent.ProviderUniqueStorageKey[ProviderType.HoloOASIS]));
            Same(child.Id, await provider.LoadHolonsByMetaDataAsync("hidden-key", "hidden-value"));
            Same(child.Id, await provider.ExportAllDataForAvatarByIdAsync(child.CreatedByAvatarId));
            var all = (await provider.ExportAllAsync()).Result.Select(holon => holon.Id).ToHashSet();
            Assert.Superset(new HashSet<Guid> { parent.Id, child.Id, system.Id }, all);

            // An entry that should be sealed and is not, and a sealed one put under another id, are refused and left out of lists.
            var (plain, moved) = (Guid.NewGuid(), Guid.NewGuid());
            await RawAsync("create_entry_holon", new { id = plain.ToString("D"), name = "Not sealed", is_public = false, holon_type = "Holon" });
            var source = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "get_holon_by_id", child.Id.ToString("D"));
            await RawAsync("create_entry_holon", new { id = moved.ToString("D"), sealed_record = source.Records[0].EntryKeyValuePairs["sealed_record"] });
            foreach (var id in new[] { plain, moved })
                Assert.Equal("HOLO_HOLON_REFUSED", (await provider.LoadHolonAsync(id)).ErrorCode);
            var listed = await provider.LoadAllHolonsAsync();
            Assert.False(listed.IsError, listed.Message);
            Assert.DoesNotContain(listed.Result, holon => holon.Id == plain || holon.Id == moved);

            // Made public and private again: always the newest, from every lookup.
            child.IsPublic = true; child.Name = "Now readable";
            Assert.True((await provider.SaveHolonAsync(child, saveChildren: false)).IsSaved);
            Assert.Equal("Now readable", Assert.Single((await provider.LoadHolonsForParentAsync(parent.Id)).Result).Name);
            child.IsPublic = false; child.Name = "hidden-again";
            Assert.True((await provider.SaveHolonAsync(child, saveChildren: false)).IsSaved);
            Assert.Equal("hidden-again", Assert.Single((await provider.LoadHolonsForParentAsync(parent.Id)).Result).Name);
            Assert.Equal("hidden-again", (await provider.LoadHolonAsync(child.Id)).Result?.Name);

            var deleted = await provider.DeleteHolonAsync(child.ProviderUniqueStorageKey[ProviderType.HoloOASIS]);
            Assert.True(deleted.IsDeleted, deleted.Message);
            Assert.Equal(NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound, (await provider.LoadHolonAsync(child.Id)).ErrorCode);
        }

        // The provider under test's app, read with other settings.
        async Task<CanonicalHoloOasis> OpenAsync(NextGenSoftware.Holochain.HoloNET.Client.Interfaces.IHoloNETClientAppAgent app,
            Action<NextGenSoftware.OASIS.API.DNA.OASISDNA> change = null)
        {
            var dna = CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464"));
            dna.OASIS.StorageProviders.HoloOASIS ??= new();
            change?.Invoke(dna);
            var opened = new CanonicalHoloOasis(null, Assert.IsType<NextGenSoftware.Holochain.HoloNET.Client.HoloNETClientAppAgent>(app), dna, useHoloNetwork: false);
            var activated = await opened.ActivateProviderAsync();
            Assert.True(activated.Result && !activated.IsError, activated.Message);
            return opened;
        }

        // With the old key listed, records sealed under it are still found by every lookup and a delivery is not made twice.
        async Task StillReadsAfterAKeyChangeAsync()
        {
            var name = $"rotated-{Guid.NewGuid():N}";
            var avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), Username = name, Email = name + "@example.test" };
            Assert.True((await provider.SaveAvatarAsync(avatar)).IsSaved);
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Before the change", ParentHolonId = Guid.NewGuid() };
            Assert.True((await provider.SaveHolonAsync(holon, saveChildren: false)).IsSaved);
            var item = new HostedSyncFanOutItem
            {
                OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(), EntityType = "Holon",
                Kind = SyncOperationKind.Upsert, VersionId = Guid.NewGuid(), PayloadJson = "{}"
            };
            Assert.True((await provider.ApplyReplicatedMutationAsync(item, default)).IsSaved);

            var newKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            var changed = await OpenAsync(provider.HoloNETClientAppAgent, dna =>
            {
                var keys = dna.OASIS.Security.HolonDataEncryption;
                keys.PreviousRijndael256Keys = new List<string> { keys.Rijndael256Key };
                keys.Rijndael256Key = newKey;
            });
            Assert.Equal(avatar.Id, (await changed.LoadAvatarByUsernameAsync(name)).Result?.Id);
            Assert.Equal(avatar.Id, (await changed.LoadAvatarByEmailAsync(avatar.Email)).Result?.Id);
            Assert.Equal(holon.Name, (await changed.LoadHolonAsync(holon.Id)).Result?.Name);
            Assert.Equal(holon.Id, Assert.Single((await changed.LoadHolonsForParentAsync(holon.ParentHolonId)).Result).Id);
            Assert.True((await changed.ApplyReplicatedMutationAsync(item, default)).IsSaved);
            var again = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "get_hyperdrive_mutation",
                changed.HostedOperationIds(item.OperationId)[0].ToString("D"));
            Assert.True(again.Records == null || again.Records.Count == 0, "A delivery made before the key change was made again.");

            // Without the old key they are refused, not reported as missing.
            var forgotten = await OpenAsync(provider.HoloNETClientAppAgent, dna => dna.OASIS.Security.HolonDataEncryption.Rijndael256Key = newKey);
            Assert.Equal("HOLO_ACCOUNT_REFUSED", (await forgotten.LoadAvatarAsync(avatar.Id)).ErrorCode);
            Assert.Equal("HOLO_HOLON_REFUSED", (await forgotten.LoadHolonAsync(holon.Id)).ErrorCode);
        }

        // A second agent on the same network, holding the same encryption key: its records count only once its agent key is listed.
        async Task AcceptsOnlyTrustedAgentsAsync()
        {
            var admin = new NextGenSoftware.Holochain.HoloNET.Client.HoloNETClientAdmin(new NextGenSoftware.Holochain.HoloNET.Client.HoloNETDNA
                { HolochainConductorAdminURI = "ws://127.0.0.1:65464", AutoStartHolochainConductor = false, AutoShutdownHolochainConductor = false });
            try
            {
                Assert.True((await admin.ConnectAsync()).IsConnected);
                var installed = await admin.InstallEnableSignAttachAndConnectToHappAsync($"second-agent-{Guid.NewGuid():N}",
                    Path.Combine(AppContext.BaseDirectory, "OASIS_hAPP", "oasis.happ"), "oasis",
                    NextGenSoftware.Holochain.HoloNET.Client.CapGrantAccessType.Assigned, uninstallhAppIfAlreadyInstalled: false, log: false);
                Assert.True(installed is { IsError: false, IsSuccess: true }, installed?.Message);
                var app = installed.HoloNETClientAppAgent;
                var agent = app.HoloNETDNA.AgentPubKey;
                Assert.NotEqual(provider.HoloNETClientAppAgent.HoloNETDNA.AgentPubKey, agent);

                var second = await OpenAsync(app);
                var avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), Username = $"second-{Guid.NewGuid():N}", Email = "" };
                var holon = new Holon { Id = Guid.NewGuid(), Name = "Second agent's" };
                Assert.True((await second.SaveAvatarAsync(avatar)).IsSaved);
                Assert.True((await second.SaveHolonAsync(holon, saveChildren: false)).IsSaved);

                // The conductor passes it on to the first agent shortly after the save.
                async Task<string> CodeAsync(Func<Task<string>> load)
                {
                    var code = await load();
                    for (var wait = 0; wait < 60 && code == NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound; wait++)
                    {
                        await Task.Delay(1000);
                        code = await load();
                    }
                    return code;
                }
                Assert.Equal("HOLO_ACCOUNT_REFUSED", await CodeAsync(async () => (await provider.LoadAvatarAsync(avatar.Id)).ErrorCode));
                Assert.Equal("HOLO_HOLON_REFUSED", await CodeAsync(async () => (await provider.LoadHolonAsync(holon.Id)).ErrorCode));

                var trusting = await OpenAsync(provider.HoloNETClientAppAgent,
                    dna => dna.OASIS.StorageProviders.HoloOASIS.TrustedAgentKeys = new List<string> { agent });
                Assert.Equal(avatar.Username, (await trusting.LoadAvatarAsync(avatar.Id)).Result?.Username);
                Assert.Equal(holon.Name, (await trusting.LoadHolonAsync(holon.Id)).Result?.Name);

                // A readable holon it publishes under the id of one of ours is never returned in its place.
                var ours = new Holon { Id = Guid.NewGuid(), Name = "Ours" };
                Assert.True((await provider.SaveHolonAsync(ours, saveChildren: false)).IsSaved);
                Assert.True((await second.SaveHolonAsync(new Holon { Id = ours.Id, Name = "Impostor", IsPublic = true }, saveChildren: false)).IsSaved);
                var seen = await provider.LoadHolonAsync(ours.Id);
                for (var wait = 0; wait < 60 && !seen.IsError; wait++)
                {
                    Assert.Equal("Ours", seen.Result.Name);
                    await Task.Delay(1000);
                    seen = await provider.LoadHolonAsync(ours.Id);
                }
                Assert.Equal("HOLO_HOLON_REFUSED", seen.ErrorCode);
                Assert.Equal("Ours", Assert.Single((await provider.LoadAllHolonsAsync()).Result, found => found.Id == ours.Id).Name);

                // A readable holon of its own is served by a node with no key, and refused by one whose key cannot be used.
                var shared = new Holon { Id = Guid.NewGuid(), Name = "Shared", IsPublic = true, ParentHolonId = Guid.NewGuid() };
                Assert.True((await second.SaveHolonAsync(shared, saveChildren: false)).IsSaved);
                var keyless = await OpenAsync(provider.HoloNETClientAppAgent, dna => dna.OASIS.Security.HolonDataEncryption.Rijndael256Key = null);
                Assert.Null(await CodeAsync(async () => (await keyless.LoadHolonAsync(shared.Id)).ErrorCode));
                Assert.Equal(shared.Name, (await keyless.LoadHolonAsync(shared.Id)).Result?.Name);
                var miskeyed = await OpenAsync(provider.HoloNETClientAppAgent, dna => dna.OASIS.Security.HolonDataEncryption.Rijndael256Key = "too short");
                Assert.Equal("HOLO_HOLON_REFUSED", (await miskeyed.LoadHolonAsync(shared.Id)).ErrorCode);
                Assert.True((await miskeyed.LoadHolonsForParentAsync(shared.ParentHolonId)).IsError);
                Assert.True((await miskeyed.LoadAllHolonsAsync()).IsError);

                // Its copy of a delete is not taken for this node's own delivery.
                var delete = new HostedSyncFanOutItem { OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),
                    EntityType = "Holon", Kind = SyncOperationKind.Delete, VersionId = Guid.NewGuid() };
                Assert.True((await second.ApplyReplicatedMutationAsync(delete, default)).IsSaved);
                var copied = provider.HostedOperationIds(delete.OperationId)[0].ToString("D");
                for (var wait = 0; wait < 60; wait++)
                {
                    var found = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "get_hyperdrive_mutation", copied);
                    if (found.Records?.Count > 0) break;
                    await Task.Delay(1000);
                }
                Assert.False((await provider.ApplyReplicatedMutationAsync(delete, default)).IsSaved, "Another agent's delete was taken for ours.");
            }
            finally
            {
                await admin.DisconnectAsync();
            }
        }

        // A retry whose reply was lost is recognised, a different record under the same operation is refused, and without a
        // usable key the delivery fails before anything is sent.
        async Task SealsReplicatedRecordsAsync()
        {
            var item = new HostedSyncFanOutItem
            {
                OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(), EntityType = "Avatar",
                Kind = SyncOperationKind.Upsert, VersionId = Guid.NewGuid(), PayloadJson = "{\"Email\":\"sealed-check@example.test\"}"
            };
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var applied = await provider.ApplyReplicatedMutationAsync(item, default);
                Assert.True(!applied.IsError && applied.IsSaved, $"attempt {attempt}: {applied.Message}");
            }

            var stored = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "get_hyperdrive_mutation", provider.HostedOperationIds(item.OperationId)[0].ToString("D"));
            Assert.False(stored.IsError, stored.Message);
            var entry = System.Text.Encoding.UTF8.GetString(Assert.Single(stored.Records).Bytes);
            Assert.DoesNotContain("sealed-check", entry);
            Assert.Contains("oasis-shared1:", entry);

            var real = item.PayloadJson;
            item.PayloadJson = "{\"Email\":\"someone-else@example.test\"}";
            var different = await provider.ApplyReplicatedMutationAsync(item, default);
            Assert.True(different.IsError, "A different record was accepted under an operation that is already stored.");
            item.PayloadJson = real;

            var original = provider;
            try
            {
                await provider.DeActivateProviderAsync();
                var dna = CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464"));
                dna.OASIS.Security.HolonDataEncryption.Rijndael256Key = "";
                provider = new CanonicalHoloOasis("ws://127.0.0.1:65464", dna, useLocalNode: true, useHoloNetwork: false);
                await ActivateAsync();
                item.OperationId = Guid.NewGuid();
                var refused = await provider.ApplyReplicatedMutationAsync(item, default);
                Assert.True(refused.IsError && !refused.IsSaved, "A delivery succeeded without an encryption key.");
                Assert.Contains("encryption key", refused.Message);
                var unsaved = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "No key" }, saveChildren: false);
                Assert.True(unsaved.IsError && !unsaved.IsSaved, "A private holon was saved without an encryption key.");
                Assert.Contains("encryption key", unsaved.Message);
                var absent = await provider.HoloNETClientAppAgent.CallZomeFunctionAsync("oasis", "get_hyperdrive_mutation", original.HostedOperationIds(item.OperationId)[0].ToString("D"));
                Assert.True(absent.Records == null || absent.Records.Count == 0, "The refused record was sent.");
            }
            finally
            {
                if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
                provider = original;
                await ActivateAsync();
            }
        }

        async Task ActivateAsync()
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.True(activated.Result && !activated.IsError, activated.Message);
        }

        async Task LoadAsync()
        {
            await ActivateAsync();
            var loaded = await provider.LoadHolonAsync(record.Id, loadChildren: false, recursive: false);
            Assert.False(loaded.IsError, loaded.Message);
            Assert.Equal(record.Name, loaded.Result.Name);
        }
    }

    private static void Kill(int id)
    {
        using var process = Process.GetProcessById(id);
        process.Kill();
        process.WaitForExit(10000);
    }

    private static void Kill(string name)
    {
        var processes = Process.GetProcessesByName(name);
        Assert.NotEmpty(processes);
        foreach (var process in processes)
            Kill(process.Id);
    }
}
