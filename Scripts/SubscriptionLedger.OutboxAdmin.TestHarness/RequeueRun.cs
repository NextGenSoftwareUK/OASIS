using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace SubscriptionLedger.OutboxAdmin.TestHarness;

/// <summary>Runs the built command as a process against a real disposable MongoDB replica set.</summary>
public static class RequeueRun
{
    public static async Task RunAsync()
    {
        string connection = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must name a disposable local MongoDB replica set.");
        foreach (var server in new MongoUrl(connection).Servers)
            Require(server.Host is "localhost" or "127.0.0.1" or "::1", "only a MongoDB on this machine may be used");

        string database = "usage_operator_it_" + Guid.NewGuid().ToString("N")[..12];
        string actor = Guid.NewGuid().ToString("D"), operationId = Guid.NewGuid().ToString("D"), action = Guid.NewGuid().ToString("D");
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), issuer = "oasis-operator-it";
        string dna = Path.Combine(Path.GetTempPath(), "outbox-dna-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(dna, JsonSerializer.Serialize(new { OASIS = new { Security = new { SecretKey = secret, Oidc = new { Issuer = issuer } } } }));
        try
        {
            var store = new MongoUsageOutboxStore(connection, database);
            await store.InitializeAsync(default);
            var settlement = new UsageSettlementRequest
            { OperationId = operationId, UserId = Guid.NewGuid().ToString("D"), ConsumingService = "WEB6", Outcome = "succeeded", ActualCostUsd = 0.25m };
            Require(await store.TryBeginAsync(new UsageOutboxOperation
            {
                Id = operationId, UserId = settlement.UserId, Service = "WEB6", Fingerprint = new string('a', 64), State = "deadletter",
                Settlement = settlement, ExecutionOwner = Guid.NewGuid().ToString("D"), CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow, LastError = "401 credential rotated"
            }, default), "seed the deadletter");

            var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer, issuer,
                new[] { new Claim("sub", actor), new Claim("id", actor), new Claim("oasis.subscription.admin", "true") },
                DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)), SecurityAlgorithms.HmacSha256)));

            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { Path.Combine(AppContext.BaseDirectory, "SubscriptionLedger.OutboxAdmin.dll"),
                         "requeue", "WEB6", operationId, action, "Credential repaired" })
                start.ArgumentList.Add(argument);
            start.Environment["SUBSCRIPTION_ADMIN_BEARER_TOKEN"] = token;
            start.Environment["SUBSCRIPTION_ADMIN_AVATAR_IDS"] = actor;
            start.Environment["OASIS_DNA_PATH"] = dna;
            start.Environment["SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING"] = connection;
            start.Environment["SUBSCRIPTION_OUTBOX_DATABASE"] = database;
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            string error = await process.StandardError.ReadToEndAsync();
            string result = await output;
            await process.WaitForExitAsync();

            Require(process.ExitCode == 0, "requeue: " + error);
            Require(result.Contains("DEADLETTER_REQUEUED") && !result.Contains(token), "result must acknowledge without the token");
            var after = await store.GetAsync(operationId, default);
            Require(after.State == "pending" && after.AdministrativeActions.Count == 1 && after.AdministrativeActions[0].Actor == actor,
                "the stored operation must be pending with the authenticated actor");
        }
        finally
        {
            File.Delete(dna);
            await new MongoClient(connection).DropDatabaseAsync(database);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
