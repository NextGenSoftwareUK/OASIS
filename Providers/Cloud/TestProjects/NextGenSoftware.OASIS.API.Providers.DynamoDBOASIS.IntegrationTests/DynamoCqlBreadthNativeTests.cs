using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.IntegrationTests;

/// <summary>Phase 2b: DynamoDB CQL content (Id, ==, !=, NOT/AND/OR, Contains, StartsWith/EndsWith) on DynamoDB Local.
/// Every predicate is a native PartiQL filter over the typed CQL attributes, including text, whole-number and true/false
/// metadata; ordering stays refused.</summary>
[TestClass, DoNotParallelize]
public class DynamoCqlBreadthNativeTests
{
    [TestMethod]
    public async Task ContentPredicatesAreNativeAndRefusalsAreExplicit()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_DYNAMO_CQL_BREADTH_ENDPOINT");
        if (string.IsNullOrEmpty(endpoint)) Assert.Inconclusive("Disposable CI DynamoDB Local endpoint required.");
        var provider = new DynamoDBOASIS("cqlbreadth", "cqlbreadth", "us-east-1", endpoint);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            ids[index] = Guid.NewGuid();
            var saved = await provider.SaveHolonAsync(new Holon { Id = ids[index], Name = names[index],
                Description = index == 2 ? null! : "fruit " + index, CreatedByAvatarId = actor, IsNewHolon = true,
                // Damson has no metadata; Cherry stores rank and ripe as text, which must not match typed comparisons.
                MetaData = index == 4 ? new() : new() { ["colour"] = new[] { "green", "yellow", "red", "Green" }[index],
                    ["rank"] = index == 2 ? "30" : (object)(long)(index * 10), ["ripe"] = index == 2 ? "true" : (object)(index % 2 == 0) } }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.DynamoDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.DynamoDBOASIS, ids).Result).Result;
        async Task<OASISResult<IReadOnlyList<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>>> Execute(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.DynamoDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.DynamoDBOASIS, provider.QueryCapabilities) });
            if (planned.IsError) return new() { IsError = true, ErrorCode = planned.ErrorCode, Message = planned.Message };
            return await provider.ExecuteCosmicQueryAsync(planned.Result);
        }
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected)
        {
            var loaded = await Execute(query);
            Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
            var actual = loaded.Result.Select(holon => holon.Name).ToArray();
            CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual));
        }

        await Set(Query().Where(h => h.Name == "Apple"), "Apple");
        await Set(Query().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query().Where(h => h.Name.EndsWith("an", StringComparison.Ordinal)), Array.Empty<string>());
        await Set(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => h.Name.Contains("an")), "Banana");
        await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Description != "fruit 0"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => !h.Description.Contains("fruit")), "Cherry");
        await Set(Query().Where(h => h.Description.StartsWith("", StringComparison.Ordinal)), "Apple", "Banana", "apple", "Damson");
        var firstId = ids[0];
        await Set(Query().Where(h => h.Id != firstId && h.Name.Contains("a")), "Banana", "apple", "Damson");

        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", (await Execute(Query().OrderBy(h => h.Name))).ErrorCode);

        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour") == "green"), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour") != "green"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour").Contains("ree")), "Apple", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour").StartsWith("G", StringComparison.Ordinal)), "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour").EndsWith("low", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 10), "Apple", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > 10), "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10), "Banana", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") < 10), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") <= 10), "Apple", "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "apple");
        await provider.DeActivateProviderAsync();
    }
}
