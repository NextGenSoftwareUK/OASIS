#:project ../../ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/NextGenSoftware.OASIS.API.ONODE.WebAPI.csproj

using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS;

if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
    throw new InvalidOperationException("This test requires an owned CI runner.");

static string Required(string name) => Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"Missing owned fixture setting {name}.");

const ProviderType authority = ProviderType.MotherDuckOASIS;
var database = Required("OASIS_MOTHERDUCK_TEST_DATABASE");
var ids = Required("OASIS_MOTHERDUCK_TEST_RECORDS").Split(',').Select(Guid.Parse).ToArray();
if (!database.StartsWith("oasis_sandy_track9_", StringComparison.Ordinal) ||
    ids.Length != 3 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != 3)
    throw new InvalidOperationException("Invalid isolated MotherDuck fixture.");

var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["CQL_MOTHERDUCK_QUERY_DATABASE"] = database,
    ["CQL_MOTHERDUCK_QUERY_READER_TOKEN"] = Required("OASIS_MOTHERDUCK_TEST_READER"),
    ["CQL_MOTHERDUCK_QUERY_PROBE_ID"] = ids[0].ToString("D"),
    [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(new Dictionary<string, Guid[]>
    {
        [nameof(ProviderType.MotherDuckOASIS)] = ids
    })
}).Build();
var services = new ServiceCollection();
services.AddReviewedNetworkReadSources(configuration, sandboxEnabled: true);
CqlPublicReadCatalogue.Enroll(services, configuration);
using var container = services.BuildServiceProvider();
var profile = container.GetServices<CqlReadSourceProfile>().Single(entry => entry.Storage.ProviderType.Value == authority);
if (profile.Storage is not MotherDuckQuerySource adapter)
    throw new InvalidOperationException("WEB4 did not resolve the bounded MotherDuck reader.");

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
var activation = await adapter.ActivateQuerySourceAsync(deadline.Token);
if (activation.IsError || !activation.Result)
    throw new InvalidOperationException($"MotherDuck probe failed: {activation.ErrorCode}");

var actor = Guid.NewGuid();
var access = container.GetRequiredKeyedService<ICqlReadAccessPolicy>(authority).Authorize(actor, authority);
if (access.IsError)
    throw new InvalidOperationException($"MotherDuck catalogue authorization failed: {access.ErrorCode}");

CqlV1Request Request(Guid[] keys) => JsonSerializer.Deserialize<CqlV1Request>(JsonSerializer.Serialize(new
{
    provider = authority.ToString(),
    orderBy = "None",
    take = keys.Length,
    filters = new[] { new { field = "Id", scalar = "Guid", @operator = "In", value = keys } }
}), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

foreach (var requested in new[] { ids, ids.Take(2).ToArray() })
{
    var query = CqlV1Compiler.Compile(Request(requested), actor, authority, access.Result);
    if (!adapter.AdmitsPublicIdentityLookup(query))
        throw new InvalidOperationException("The adapter rejected reviewed MotherDuck GUIDs.");
    var plan = CosmicQueryPlanner.Plan(query, authority, new[] { new CosmicQueryTarget(authority, adapter.QueryCapabilities) });
    if (plan.IsError)
        throw new InvalidOperationException($"MotherDuck planning failed: {plan.ErrorCode}");
    var result = await adapter.ExecuteCosmicQueryAsync(plan.Result, requested.Length, deadline.Token);
    if (result.IsError || !result.Result.Select(row => row.Id).Order().SequenceEqual(requested.Order()) ||
        result.Result.Any(row => !row.IsPublic || row.IsDeleted ||
            row.Name != $"Owned MotherDuck lesson {Array.IndexOf(ids, row.Id) + 1}"))
        throw new InvalidOperationException($"MotherDuck returned different reviewed rows: {result.ErrorCode}");
}

var outside = CqlV1Compiler.Compile(Request(new[] { Guid.NewGuid() }), actor, authority, access.Result);
if (adapter.AdmitsPublicIdentityLookup(outside))
    throw new InvalidOperationException("The adapter admitted an unreviewed native GUID.");

Console.WriteLine(JsonSerializer.Serialize(new { exactRows = 3, subsetRows = 2, outsideCatalogueDenied = true }));
