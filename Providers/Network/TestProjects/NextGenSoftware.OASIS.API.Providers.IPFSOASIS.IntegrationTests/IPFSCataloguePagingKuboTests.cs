using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IntegrationTests;

/// <summary>Ten thousand records in one paged catalogue on a real Kubo node, far past the former single-block limit.</summary>
public sealed class IPFSCataloguePagingKuboTests
{
    [Fact]
    public async Task TenThousandRecordsAreSavedAndReadBack()
    {
        var endpoint = Environment.GetEnvironmentVariable("IPFSOASIS_TEST_API");
        Assert.False(string.IsNullOrWhiteSpace(endpoint), "Configure the dedicated disposable Kubo test repository.");
        var folder = Path.Combine(Path.GetTempPath(), "ipfsoasis-paging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "dna.json");
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings
        {
            IPFSOASIS = new IPFSOASISSettings { ConnectionString = endpoint }
        };
        var provider = new IPFSOASIS(dna, path);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.True(active.Result && !active.IsError, active.Message);
            var actor = Guid.NewGuid();
            var records = new List<Holon>();
            ConditionalHolonWriteRequest? firstBatch = null;
            for (var batch = 0; batch < 20; batch++)
            {
                var holons = Enumerable.Range(0, 500).Select(index => new Holon
                {
                    Id = Guid.NewGuid(), Name = $"record-{batch}-{index}", HolonType = HolonType.Holon
                }).ToList();
                var write = new ConditionalHolonWrite(Guid.NewGuid(), actor, ProviderType.IPFSOASIS,
                    holons.Select(holon => new HolonWriteCondition(holon.Id, null)).ToArray());
                var request = new ConditionalHolonWriteRequest(write, ConditionalHolonOperation.Save, holons, saveChildren: false);
                var saved = await provider.ExecuteConditionalHolonWriteAsync(request);
                Assert.True(saved.IsSaved && !saved.IsError, saved.Message + saved.Exception);
                records.AddRange(saved.Result.Cast<Holon>());
                firstBatch ??= request;
            }
            var last = new Holon { Id = Guid.NewGuid(), Name = "after ten thousand", HolonType = HolonType.Holon };
            var single = await provider.SaveHolonAsync(last, saveChildren: false);
            Assert.True(single.IsSaved && !single.IsError, single.Message + single.Exception);

            // A new provider has no page cache, so everything below comes from Kubo.
            var persisted = OASISDNAManager.LoadDNA(path);
            Assert.False(persisted.IsError, persisted.Message);
            var reader = new IPFSOASIS(Assert.IsType<OASISDNA>(persisted.Result), path);
            Assert.False((await reader.ActivateProviderAsync()).IsError);
            var index = await reader.LoadLookupToJson();
            Assert.Equal(records.Select(row => row.Id).Append(last.Id).Order(), index.Values.Select(row => row.Id).Order());

            var target = records[7321];
            var loaded = await reader.LoadHolonAsync(target.Id, loadChildren: false);
            Assert.True(loaded.IsLoaded && !loaded.IsError, loaded.Message);
            Assert.Equal(target.Name, loaded.Result.Name);

            var cid = target.ProviderUniqueStorageKey[ProviderType.IPFSOASIS];
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.IPFSOASIS).Result)
                .Where(h => CosmicQueryMetadata.Value<string>(h, IPFSOASIS.CqlRecordCidKey) == cid).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.IPFSOASIS,
                new[] { new CosmicQueryTarget(ProviderType.IPFSOASIS, reader.QueryCapabilities) });
            Assert.False(plan.IsError, plan.Message);
            var found = await reader.ExecuteCosmicQueryAsync(plan.Result);
            Assert.False(found.IsError, found.Message + found.Exception);
            Assert.Equal(target.Id, Assert.Single(found.Result).Id);

            var root = persisted.Result.OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress;
            var replayed = await reader.ExecuteConditionalHolonWriteAsync(firstBatch!);
            Assert.True(replayed.IsSaved && !replayed.IsError, replayed.Message + replayed.Exception);
            Assert.Equal(500, replayed.Result.Count());
            Assert.Equal(root, Assert.IsType<OASISDNA>(OASISDNAManager.LoadDNA(path).Result).OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress);
            await reader.DeActivateProviderAsync();
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            Directory.Delete(folder, recursive: true);
        }
    }
}
