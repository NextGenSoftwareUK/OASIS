using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.DragonflyOASIS;
using NextGenSoftware.OASIS.API.Providers.KeyDBOASIS;
using NextGenSoftware.OASIS.API.Providers.GarnetOASIS;
using NextGenSoftware.OASIS.API.Providers.RedisOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using StackExchange.Redis;

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"Missing sandbox input {name}.");

if (Required("OASIS_REDIS_FAMILY_SCOPE") != "owned-runner")
    throw new InvalidOperationException("The fixture requires an owned runner.");

var provider = Required("OASIS_REDIS_FAMILY_PROVIDER");
var writerPassword = Required("OASIS_REDIS_FAMILY_WRITER");
var readerPassword = Required("OASIS_REDIS_FAMILY_READER");
if (writerPassword == readerPassword)
    throw new InvalidOperationException("The native reader must have a distinct credential.");

var address = provider switch
{
    "KeyDB" => "keydb:6379",
    "Dragonfly" => "dragonfly:6379",
    "Garnet" => "garnet:6379",
    _ => throw new InvalidOperationException("Select an owned Redis-compatible engine.")
};
byte[] Key() => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("OASIS_REDIS_FAMILY_KEY");
var writerAddress = $"{address},user=default,password={writerPassword},connectTimeout=3500,asyncTimeout=3500";
using RedisOASIS writer = provider switch
{
    "KeyDB" => new KeyDBOASIS(writerAddress, Key),
    "Dragonfly" => new DragonflyOASIS(writerAddress, Key),
    "Garnet" => new GarnetOASIS(writerAddress, Key),
    _ => throw new InvalidOperationException("Select an owned Redis-compatible writer.")
};
var activation = await writer.ActivateProviderAsync();
if (activation.IsError)
    throw new InvalidOperationException("The production Redis-compatible writer did not activate.", activation.Exception);

var actor = Guid.NewGuid();
var ids = new Guid[3];
for (var index = 0; index < ids.Length; index++)
{
    ids[index] = Guid.NewGuid();
    var row = new Holon { Id = ids[index], CreatedByAvatarId = actor, IsNewHolon = true,
        IsPublic = true, Name = $"Owned {provider} record {index + 1}" };
    var saved = await writer.SaveHolonAsync(row, saveChildren: false);
    if (saved.IsError || !saved.IsSaved)
        throw new InvalidOperationException("The production writer rejected an owned teaching record.", saved.Exception);
    var fetched = await writer.LoadHolonAsync(row.Id, loadChildren: false);
    if (fetched.IsError || fetched.Result?.Id != row.Id || !fetched.Result.IsPublic)
        throw new InvalidOperationException("The encrypted native teaching record did not round-trip.");
}

using var readConnection = await ConnectionMultiplexer.ConnectAsync(
    $"{address},user=oasisreader,password={readerPassword},connectTimeout=3500,asyncTimeout=3500,abortConnect=true,connectRetry=0");
var reader = readConnection.GetDatabase();
var sentinel = "oasis/private/v1/" + Guid.NewGuid().ToString("N");
if (!(await reader.StringGetAsync(sentinel)).IsNull)
    throw new InvalidOperationException("The fresh ACL probe key already exists.");
try
{
    await reader.StringSetAsync(sentinel, "sentinel");
    throw new InvalidOperationException("The native reader was allowed to write.");
}
catch (RedisServerException error) when (error.Message.Contains("NOPERM", StringComparison.OrdinalIgnoreCase))
{
    if (!(await reader.StringGetAsync(sentinel)).IsNull)
        throw new InvalidOperationException("The denied write changed the native engine.");
}
Console.WriteLine("OASIS_REDIS_FAMILY_SEED=" + JsonSerializer.Serialize(ids));
