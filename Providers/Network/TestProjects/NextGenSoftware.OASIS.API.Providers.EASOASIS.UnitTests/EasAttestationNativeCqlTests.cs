using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.EASOASIS.UnitTests
{
    [TestClass]
    public sealed class EasAttestationNativeCqlTests
    {
        // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
        [TestMethod]
        [TestCategory("NativeEasPublic")]
        [TestCategory("RequiresSetting")]
        public async Task RetainedNativeCatalogueReturnsThreeAndFilteredTwo()
        {
            string path = Environment.GetEnvironmentVariable("COSMIC_EAS_PUBLIC_SOURCE")
                ?? throw new InvalidOperationException("Explicit retained catalogue required.");
            string json = await File.ReadAllTextAsync(path);
            using var document = JsonDocument.Parse(json);
            var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
            var uids = document.RootElement.GetProperty("uids").EnumerateArray().Select(row => row.GetString()).ToArray();
            using var source = EasAttestationQuerySource.FromJson(json);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var activation = await source.ActivateQuerySourceAsync(deadline.Token);
            Assert.IsFalse(activation.IsError, activation.Exception?.ToString());
            var ids = uids.Select(uid => NativeRecordHolonMapper.StableHolonId(owner, ProviderType.EASOASIS, "eas-ethereum-attestation-metadata", uid)).ToArray();
            foreach (int count in new[] { 3, 2 })
            {
                var selected = ids.Take(count).ToArray();
                var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.EASOASIS).Result)
                    .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(owner, ProviderType.EASOASIS, selected).Result).Result
                    .Where(row => selected.Contains(row.Id));
                Assert.IsFalse(query.IsError, query.Message);
                var plan = CosmicQueryPlanner.Plan(query.Result, ProviderType.EASOASIS, new[] { new CosmicQueryTarget(ProviderType.EASOASIS, source.QueryCapabilities) });
                Assert.IsFalse(plan.IsError, plan.Message);
                var result = await source.ExecuteCosmicQueryAsync(plan.Result, cancellationToken: deadline.Token);
                Assert.IsFalse(result.IsError, result.Exception?.ToString());
                CollectionAssert.AreEquivalent(selected, result.Result.Select(row => row.Id).ToArray());
            }
        }
    }
}
