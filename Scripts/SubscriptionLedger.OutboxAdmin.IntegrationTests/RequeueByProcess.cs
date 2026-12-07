using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace SubscriptionLedger.OutboxAdmin.IntegrationTests;

/// <summary>
/// Runs the operator tool as a real process, configured only through its environment, against a disposable MongoDB
/// replica set (SUBSCRIPTION_TEST_MONGODB_URI). The run fails when it is missing; it never skips.
/// </summary>
public static class RequeueByProcess
{
    public sealed record Outcome(int Exit, string State, bool ActorRecorded);

    public static async Task<Outcome> RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must identify a disposable MongoDB replica set.");
        var database = "usage_operator_it_" + Guid.NewGuid().ToString("N");
        var dna = Path.Combine(Path.GetTempPath(), database + ".json");
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var actor = Guid.NewGuid().ToString("D");
        var id = Guid.NewGuid().ToString("D");
        const string issuer = "oasis-operator-integration";
        try
        {
            await File.WriteAllTextAsync(dna, JsonSerializer.Serialize(new { OASIS = new { Security = new { SecretKey = secret, Oidc = new { Issuer = issuer } } } }));
            var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer, issuer,
                new[] { new Claim("sub", actor), new Claim("id", actor), new Claim("oasis.subscription.admin", "true") },
                DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)), SecurityAlgorithms.HmacSha256)));
            var store = new MongoUsageOutboxStore(connection, database);
            await store.InitializeAsync(default);
            var user = Guid.NewGuid().ToString("D");
            if (!await store.TryBeginAsync(new UsageOutboxOperation
                {
                    Id = id, UserId = user, Service = "WEB6", Fingerprint = new string('a', 64), State = "deadletter",
                    Settlement = new UsageSettlementRequest { OperationId = id, UserId = user, ConsumingService = "WEB6", Outcome = "succeeded", ActualCostUsd = 0.25m },
                    ExecutionOwner = Guid.NewGuid().ToString("D"), CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow, LastError = "401"
                }, default))
                throw new InvalidOperationException("The deadletter was not stored.");

            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            foreach (var argument in new[] { Path.Combine(AppContext.BaseDirectory, "SubscriptionLedger.OutboxAdmin.dll"), "requeue", "WEB6", id, Guid.NewGuid().ToString("D"), "credential repaired" })
                start.ArgumentList.Add(argument);
            start.Environment["OASIS_DNA_PATH"] = dna;
            start.Environment["SUBSCRIPTION_ADMIN_BEARER_TOKEN"] = token;
            start.Environment["SUBSCRIPTION_ADMIN_AVATAR_IDS"] = actor;
            start.Environment["SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING"] = connection;
            start.Environment["SUBSCRIPTION_OUTBOX_DATABASE"] = database;
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            var after = await store.GetAsync(id, default);
            return new Outcome(process.ExitCode, after.State, after.AdministrativeActions.Count == 1 && after.AdministrativeActions[0].Actor == actor);
        }
        finally
        {
            File.Delete(dna);
            await new MongoClient(connection).DropDatabaseAsync(database);
        }
    }
}
