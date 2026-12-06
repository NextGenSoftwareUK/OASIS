using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;

if (Environment.GetEnvironmentVariable("OASIS_SURREAL_SEED_SCOPE") != "owned-runner")
    throw new InvalidOperationException("The fixture requires an owned runner.");
var secret = Environment.GetEnvironmentVariable("OASIS_SURREAL_SEED_PASSWORD");
if (string.IsNullOrWhiteSpace(secret))
    throw new InvalidOperationException("The owned writer password is required.");
var writer = new SurrealDBOASIS("ws://surrealdb:8000/rpc", "root", secret, "oasis", "sandbox");
var activation = await writer.ActivateProviderAsync();
if (activation.IsError)
    throw new InvalidOperationException("The packaged SurrealDB writer could not activate.", activation.Exception);
var ids = new Guid[3];
var actor = Guid.NewGuid();
for (var index = 0; index < ids.Length; index++)
{
    ids[index] = Guid.NewGuid();
    var row = new Holon { Id = ids[index], Name = $"Owned SurrealDB record {index + 1}",
        CreatedByAvatarId = actor, IsNewHolon = true, IsPublic = true };
    var saved = await writer.SaveHolonAsync(row, saveChildren: false);
    if (saved.IsError || !saved.IsSaved)
        throw new InvalidOperationException("The production writer rejected an owned teaching record.", saved.Exception);
    var loaded = await writer.LoadHolonAsync(row.Id, loadChildren: false);
    if (loaded.IsError || loaded.Result?.Id != row.Id || !loaded.Result.IsPublic)
        throw new InvalidOperationException("The exact teaching record did not round-trip.", loaded.Exception);
}
Console.WriteLine("OASIS_SURREAL_SEED=" + JsonSerializer.Serialize(ids));
