// QdrantOASIS test harness: activates the real provider against a real backend and round-trips a holon (save, load, delete).
// Exit codes: 0 all steps passed, 1 a step failed, 2 a required environment variable is missing.
// Environment variables:
//   OASIS_QDRANT_HOST (required)
//   OASIS_QDRANT_API_KEY (optional)
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.QdrantOASIS;

static string E(string name) => Environment.GetEnvironmentVariable(name);
static string O(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OASIS_QDRANT_HOST"))) { Console.WriteLine("OASIS_QDRANT_HOST must be set."); return 2; }

var failures = 0;
void Report(string step, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}

var provider = new QdrantOASIS(E("OASIS_QDRANT_HOST"), O("OASIS_QDRANT_API_KEY"));
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
var holon = new Holon { Id = Guid.NewGuid(), Name = "oasis-harness-" + Guid.NewGuid().ToString("N"), HolonType = HolonType.Holon, CreatedByAvatarId = Guid.NewGuid() };
var saved = await provider.SaveHolonAsync(holon);
Report("SaveHolonAsync", !saved.IsError, saved.Message);
var loaded = await provider.LoadHolonAsync(holon.Id);
Report("LoadHolonAsync", !loaded.IsError && loaded.Result != null && loaded.Result.Id == holon.Id, loaded.Message);
// CQL: one native payload filter on the holon's name, over the authorized catalogue.
var catalogue = CosmicQueryReadAccess.AuthoritativeRecords(holon.CreatedByAvatarId, ProviderType.QdrantOASIS, new[] { holon.Id });
var scoped = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.QdrantOASIS).Result).WithReadAccess(catalogue.Result);
var holonName = holon.Name;
var planned = CosmicQueryPlanner.Plan(scoped.Result.Where(h => h.Name == holonName).Result, ProviderType.QdrantOASIS,
    new[] { new CosmicQueryTarget(ProviderType.QdrantOASIS, provider.QueryCapabilities) });
var queried = planned.IsError ? null : await provider.ExecuteCosmicQueryAsync(planned.Result);
Report("ExecuteCosmicQueryAsync", queried != null && !queried.IsError && queried.Result.Count == 1 && queried.Result[0].Id == holon.Id,
    queried == null ? planned.Message : queried.Message);
var deleted = await provider.DeleteHolonAsync(holon.Id);
Report("DeleteHolonAsync", !deleted.IsError, deleted.Message);
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "QdrantOASIS harness: all steps passed." : $"QdrantOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;
