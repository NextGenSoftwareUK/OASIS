using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.IntegrationTests;

/// <summary>Phase 2 native CQL on a real JetStream key-value bucket. Opt-in: the
/// nats-native-cql workflow seeds once, restarts the server over its file store and reuses.</summary>
[TestClass]
public class NatsCqlNativeTests
{
    private sealed record Seed(Guid Actor, Guid[] Ids, Guid Missing);

    [TestMethod]
    public async Task NativeRecordsAnswerMembershipQueriesAndSurviveRestart()
    {
        var root = Environment.GetEnvironmentVariable("OASIS_NATS_CQL_STATE");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("Run through nats-native-cql.yml.");
        Directory.CreateDirectory(root!);
        var manifest = Path.Combine(root!, "demo-seed.json");
        var pending = Path.Combine(root!, "demo-seed.pending.json");
        Assert.IsFalse(File.Exists(pending), "Preserve an unfinished seed; never replay it.");
        var provider = new NATSJetStreamOASIS("nats://127.0.0.1:14222", "oasis_cql");
        var active = await provider.ActivateProviderAsync();
        Assert.IsFalse(active.IsError, active.Exception?.ToString() ?? active.Message);
        Seed seed;
        if (!File.Exists(manifest))
        {
            seed = new Seed(Guid.NewGuid(), Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray(), Guid.NewGuid());
            File.WriteAllText(pending, JsonSerializer.Serialize(seed));
            for (var i = 0; i < seed.Ids.Length; i++)
            {
                var saved = await provider.SaveHolonAsync(new Holon { Id = seed.Ids[i], Name = $"NATS CQL demo {i + 1}",
                    CreatedByAvatarId = seed.Actor, HolonType = HolonType.Holon, IsNewHolon = true }, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Exception?.ToString() ?? saved.Message);
            }
            var deleted = await provider.DeleteHolonAsync(seed.Ids[3]);
            Assert.IsFalse(deleted.IsError, deleted.Exception?.ToString() ?? deleted.Message);
            File.Move(pending, manifest);
        }
        else seed = JsonSerializer.Deserialize<Seed>(File.ReadAllText(manifest))!;

        var ids = seed.Ids;
        var catalogue = ids.Append(seed.Missing).ToArray();
        var scope = CosmicQueryScope.Named(ProviderType.NATSJetStreamOASIS).Result;
        var access = CosmicQueryReadAccess.AuthoritativeRecords(seed.Actor, ProviderType.NATSJetStreamOASIS, catalogue).Result;
        var query = CosmicQuery<Holon>.Create(scope).WithReadAccess(access).Result;
        async Task<Guid[]> Read(CosmicQuery<Holon> request)
        {
            var plan = CosmicQueryPlanner.Plan(request, ProviderType.NATSJetStreamOASIS,
                new[] { new CosmicQueryTarget(ProviderType.NATSJetStreamOASIS, provider.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var result = await provider.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(result.IsError, result.Exception?.ToString() ?? result.Message);
            return result.Result.Select(row => row.Id).ToArray();
        }
        static Guid[] Ordered(IEnumerable<Guid> values) => values.OrderBy(v => v.ToString("D"), StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(Ordered(ids.Take(3)), Ordered(await Read(query)));
        var selected = new[] { ids[0], ids[2], ids[3], seed.Missing };
        var filtered = query.Where(row => selected.Contains(row.Id)).Result;
        CollectionAssert.AreEqual(Ordered(new[] { ids[0], ids[2] }), Ordered(await Read(filtered)));
        Assert.AreEqual(1, (await Read(filtered.Skip(1).Result.Take(1).Result)).Length);
        var unsupported = query.Where(row => row.Name == "unsupported").Result;
        Assert.IsTrue(CosmicQueryPlanner.Plan(unsupported, ProviderType.NATSJetStreamOASIS,
            new[] { new CosmicQueryTarget(ProviderType.NATSJetStreamOASIS, provider.QueryCapabilities) }).IsError);
        Assert.IsFalse((await provider.DeActivateProviderAsync()).IsError);
    }
}
