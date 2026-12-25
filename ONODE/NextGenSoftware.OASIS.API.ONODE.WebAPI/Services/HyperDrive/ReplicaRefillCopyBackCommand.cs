using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

/// <summary>Trusted shell command: lists, or copies, the records that exist only on this host's SQLite copy back to
/// MongoDB. A dry run first; only confirmed ids are copied. Credentials come only from host DNA. No HTTP or background
/// host is started.</summary>
internal static class ReplicaRefillCopyBackCommand
{
    internal sealed record Request(Guid OperatorId, string SourceStoreIdentity, string TargetStoreIdentity, bool Apply,
        int Limit, int RecordsPerSecond, Guid After, Guid[] ConfirmedIds = null);

    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length != 2) throw new InvalidOperationException("A request file is required.");
            var request = JsonSerializer.Deserialize<Request>(await System.IO.File.ReadAllBytesAsync(Path.GetFullPath(args[1])),
                new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
                ?? throw new InvalidDataException("A copy-back request is required.");
            var dna = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(Environment.GetEnvironmentVariable("OASIS_DNA_JSON")
                ?? throw new InvalidOperationException("Configured DNA required."));
            var report = await ExecuteAsync(dna, request);
            Console.WriteLine(JsonSerializer.Serialize(report));
            return report.Failed.Count == 0 ? 0 : 1;
        }
        catch (Exception)
        {
            // Native exception text can contain configured credentials or payload.
            Console.Error.WriteLine("COSMIC_REPLICA_COPY_BACK_FAILED: rerun from the last printed cursor.");
            return 1;
        }
    }

    internal static async Task<ReplicaBackfillReport> ExecuteAsync(OASISDNA dna, Request request)
    {
        var settings = dna?.OASIS?.StorageProviders ?? throw new InvalidOperationException("Configured providers required.");
        if (ReplicaBaselineRepairCommand.StoreIdentity(settings.MongoDBOASIS.ConnectionString, settings.MongoDBOASIS.DBName)
                != request.SourceStoreIdentity
            || ReplicaBaselineRepairCommand.SqliteStoreIdentity(settings.SQLLiteDBOASIS.ConnectionString) != request.TargetStoreIdentity)
            throw new InvalidOperationException("Configured endpoints differ from the reviewed request.");

        var main = new MongoDBOASIS(settings.MongoDBOASIS.ConnectionString, settings.MongoDBOASIS.DBName);
        var copy = new SQLLiteDBOASIS(new SqliteConnectionStringBuilder(settings.SQLLiteDBOASIS.ConnectionString)
            { Mode = SqliteOpenMode.ReadWrite }.ToString());
        try
        {
            var activated = await main.ActivateProviderAsync();
            var opened = await copy.ActivateProviderAsync();
            if (activated.IsError || activated.IsWarning || opened.IsError || opened.IsWarning)
                throw new InvalidOperationException("Provider activation failed.");
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            return await HolonReplicaRefill.CopyBackAsync(copy, main, request.OperatorId, request.Apply, request.Limit,
                request.RecordsPerSecond, request.After, request.ConfirmedIds, deadline.Token);
        }
        finally
        {
            try { await main.DeActivateProviderAsync(); }
            finally { await copy.DeActivateProviderAsync(); }
        }
    }
}
