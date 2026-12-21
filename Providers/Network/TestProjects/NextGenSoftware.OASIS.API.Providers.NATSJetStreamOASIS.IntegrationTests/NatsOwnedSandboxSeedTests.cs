using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.IntegrationTests;

[TestClass]
public class NatsOwnedSandboxSeedTests
{
    [TestMethod]
    public async Task SeedPublicAndForeignBucketsOnOwnedJetStream()
    {
        var output = Environment.GetEnvironmentVariable("OASIS_NATS_SANDBOX_DESCRIPTOR");
        Assert.IsFalse(string.IsNullOrWhiteSpace(output), "An owned CI descriptor path is required.");
        Assert.IsFalse(File.Exists(output), "The owned CI descriptor must be new.");

        var sourceOwner = Guid.NewGuid();
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        await SeedBucket("cosmic_cql_public", sourceOwner, ids, true);
        await SeedBucket("cosmic_cql_foreign", Guid.NewGuid(), [Guid.NewGuid()], false);

        using var descriptor = new FileStream(output!, FileMode.CreateNew);
        await JsonSerializer.SerializeAsync(descriptor, new
        {
            schema = 1,
            endpoint = NatsPublicCqlProfile.OwnedEndpoint,
            bucket = NatsPublicCqlProfile.OwnedBucket,
            sourceOwner,
            ids
        });
    }

    private static async Task SeedBucket(string bucket, Guid owner, IReadOnlyList<Guid> ids, bool isPublic)
    {
        var provider = new NATSJetStreamOASIS("nats://127.0.0.1:14222", bucket);
        var active = await provider.ActivateProviderAsync();
        Assert.IsFalse(active.IsError, active.Message);
        try
        {
            for (var i = 0; i < ids.Count; i++)
            {
                var record = new Holon
                {
                    Id = ids[i],
                    Name = $"JetStream sandbox record {i + 1}",
                    Description = "Owned browser qualification",
                    CreatedByAvatarId = owner,
                    HolonType = HolonType.Holon,
                    IsNewHolon = true,
                    IsPublic = isPublic
                };
                var saved = await provider.SaveHolonAsync(record, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }
        }
        finally
        {
            var result = await provider.DeActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
        }
    }
}
