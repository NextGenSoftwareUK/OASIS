using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"Missing sandbox input {name}.");

if (Required("OASIS_SCUTTLEBUTT_SEED_SCOPE") != "owned-runner")
    throw new InvalidOperationException("The fixture requires an owned runner.");

var key = PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY");
ScuttlebuttOASIS writer;
try
{
    writer = new ScuttlebuttOASIS("http://scuttlebutt:18904", Required("OASIS_SCUTTLEBUTT_SEED_TOKEN"), key);
}
finally
{
    CryptographicOperations.ZeroMemory(key);
}
if ((await writer.ActivateProviderAsync()).IsError)
    throw new InvalidOperationException("The production Scuttlebutt writer did not authenticate to the real signed feed.");

var actor = Guid.NewGuid();
var ids = new Guid[3];
for (var index = 0; index < ids.Length; index++)
{
    ids[index] = Guid.NewGuid();
    var row = new Holon
    {
        Id = ids[index], CreatedByAvatarId = actor, IsNewHolon = true, IsPublic = true,
        Name = $"Owned Scuttlebutt record {index + 1}"
    };
    var saved = await writer.SaveHolonAsync(row, saveChildren: false);
    if (saved.IsError || !saved.IsSaved)
        throw new InvalidOperationException("The native signed feed did not acknowledge an encrypted teaching record.");
}

foreach (var id in ids)
{
    var fetched = await writer.LoadHolonAsync(id, loadChildren: false);
    if (fetched.IsError || fetched.Result?.Id != id || !fetched.Result.IsPublic)
        throw new InvalidOperationException("The owned encrypted Scuttlebutt record did not round-trip as public.");
}

Console.WriteLine("OASIS_SCUTTLEBUTT_SEED=" + JsonSerializer.Serialize(ids));
