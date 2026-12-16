using System.Text.Json;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

const string isolatedMongo = "mongodb://mongo:27017/?replicaSet=rs0";
if (Environment.GetEnvironmentVariable("TRACK10_DISPOSABLE_FIXTURE") != "true" ||
    args.Length != 2 || !Guid.TryParseExact(args[0], "D", out var userId) || userId == Guid.Empty ||
    args[1] is not ("expire" or "restore" or "openserv-bronze"))
    throw new InvalidOperationException("An owned Track 10 fixture avatar and allowance action are required.");

using var dna = JsonDocument.Parse(Environment.GetEnvironmentVariable("OASIS_DNA_JSON") ?? "");
var storage = dna.RootElement.GetProperty("OASIS").GetProperty("StorageProviders").GetProperty("MongoDBOASIS");
var database = storage.GetProperty("DBName").GetString();
if (storage.GetProperty("ConnectionString").GetString() != isolatedMongo || string.IsNullOrWhiteSpace(database) ||
    Environment.GetEnvironmentVariable("SUBSCRIPTION_MONGODB_DATABASE") != database)
    throw new InvalidOperationException("The fixture requires its own MongoDB and the Development DNA database.");

var repository = new MongoSubscriptionUsageRepository(new MongoClient(isolatedMongo), database, TimeProvider.System);
var current = await repository.GetSubscriptionAsync(userId.ToString("D"));
if (current?.PlanId != "free" || current.StripeSubscriptionId != null)
    throw new InvalidOperationException("The browser fixture must already own a nonpayment free plan.");

var openServ = args[1] == "openserv-bronze";
var duration = args[1] switch
{
    "expire" => TimeSpan.FromSeconds(8),
    "openserv-bronze" => TimeSpan.FromMinutes(10),
    _ => TimeSpan.FromHours(1)
};
var reason = openServ ? "Isolated browser test of the shipped OpenServ npm example"
    : "Isolated browser test of expired free allowance and recovery";
var grant = await repository.GrantPlanAsync(userId.ToString("D"), openServ ? "bronze" : "free",
    "track10-browser-fixture", reason, DateTime.UtcNow + duration);
Console.WriteLine(JsonSerializer.Serialize(new { expiresUtc = grant.CurrentPeriodEnd }));
