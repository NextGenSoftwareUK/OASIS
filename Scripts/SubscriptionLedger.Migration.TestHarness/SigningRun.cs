using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace SubscriptionLedger.Migration.TestHarness;

/// <summary>Signs a manifest with the real tool and verifies it with the production approval check.</summary>
public static class SigningRun
{
    public static async Task<(int Code, string Error)> RunToolAsync(string? key, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SubscriptionLedger.Migration.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        if (key == null) start.Environment.Remove("SUBSCRIPTION_MIGRATION_APPROVAL_KEY");
        else start.Environment["SUBSCRIPTION_MIGRATION_APPROVAL_KEY"] = key;
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        string error = await process.StandardError.ReadToEndAsync();
        await output;
        await process.WaitForExitAsync();
        return (process.ExitCode, error);
    }

    public static async Task SignAndVerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory("ledger-migration-").FullName;
        try
        {
            const string actor = "operator";
            string key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            string reviewed = Path.Combine(directory, "reviewed.json"), signed = Path.Combine(directory, "signed.json");
            await File.WriteAllTextAsync(reviewed, JsonSerializer.Serialize(new UsageOpeningBalanceManifest
            {
                MigrationId = Guid.NewGuid().ToString("D"), ApprovedBy = actor,
                SourceDigest = new string('a', 64), EvidenceSha256 = new string('b', 64),
                Balances = new() { new UsageOpeningBalance { UserId = "u1", Day = "2026-12-01", Requests = 3, SettledCostUsd = 1.25m } }
            }));

            var (code, error) = await RunToolAsync(key, "sign", reviewed, signed);
            Require(code == 0, "sign: " + error);

            var manifest = JsonSerializer.Deserialize<UsageOpeningBalanceManifest>(await File.ReadAllTextAsync(signed))!;
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["SUBSCRIPTION_MIGRATION_APPROVAL_KEY"] = key }).Build();
            UsageMigrationSignature.RequireApproval(manifest, actor, configuration);

            manifest.Balances[0].SettledCostUsd = 0.01m;
            try
            {
                UsageMigrationSignature.RequireApproval(manifest, actor, configuration);
                throw new InvalidOperationException("an edited balance still verified");
            }
            catch (UnauthorizedAccessException) { }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
