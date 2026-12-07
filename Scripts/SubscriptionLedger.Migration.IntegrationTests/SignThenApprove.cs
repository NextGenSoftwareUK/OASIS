using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace SubscriptionLedger.Migration.IntegrationTests;

/// <summary>Runs the real signing tool, then checks its output with the approval check the server uses.</summary>
public static class SignThenApprove
{
    public sealed record Outcome(bool Approved, bool TamperedRejected);

    public static async Task<Outcome> RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-migration-it-");
        try
        {
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var reviewed = Path.Combine(directory.FullName, "reviewed.json");
            var signed = Path.Combine(directory.FullName, "signed.json");
            await File.WriteAllTextAsync(reviewed, JsonSerializer.Serialize(new UsageOpeningBalanceManifest
            {
                MigrationId = Guid.NewGuid().ToString("D"), ApprovedBy = "admin",
                SourceDigest = new string('a', 64), EvidenceSha256 = new string('b', 64),
                Balances = { new UsageOpeningBalance { UserId = "u1", Day = "2026-12-01", Requests = 5, SettledCostUsd = 1.25m } }
            }));
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            foreach (var argument in new[] { Path.Combine(AppContext.BaseDirectory, "SubscriptionLedger.Migration.dll"), "sign", reviewed, signed })
                start.ArgumentList.Add(argument);
            start.Environment["SUBSCRIPTION_MIGRATION_APPROVAL_KEY"] = key;
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new InvalidOperationException($"The tool exited with code {process.ExitCode}.");

            var manifest = JsonSerializer.Deserialize<UsageOpeningBalanceManifest>(await File.ReadAllTextAsync(signed))!;
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["SUBSCRIPTION_MIGRATION_APPROVAL_KEY"] = key }).Build();
            UsageMigrationSignature.RequireApproval(manifest, "admin", configuration);
            manifest.Balances[0].Requests = 6;
            try { UsageMigrationSignature.RequireApproval(manifest, "admin", configuration); }
            catch (UnauthorizedAccessException) { return new Outcome(true, true); }
            return new Outcome(true, false);
        }
        finally { directory.Delete(true); }
    }
}
